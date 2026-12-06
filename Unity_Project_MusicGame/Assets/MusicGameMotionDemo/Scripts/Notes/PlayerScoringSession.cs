using System;
using System.Collections.Generic;
using System.Globalization;
using RhythmWand.GameplayVFX;

namespace MusicGame.MotionDemo.Notes
{
    public enum SubmissionStatus { Applied, Buffered, Duplicate, Rejected }

    public interface IPlayerScoringSession
    {
        void BeginRound(string roundId, string playerId, NoteChart chartSnapshot);
        SubmissionStatus Submit(string roundId, NoteJudgement judgement);
        PlayerScoreSnapshot Snapshot { get; }
        event Action<PlayerScoreSnapshot> ScoreChanged;
        event Action<SpellResolution> SpellResolved;
        RoundScoreResult EndRound(bool completed);
    }

    // Copies returned to callers cannot mutate the session's accounting state.
    public sealed class PlayerScoreSnapshot
    {
        public string RoundId { get; internal set; }
        public string PlayerId { get; internal set; }
        public decimal TotalScore => RawScore + BonusScore;
        public decimal RawScore { get; internal set; }
        public decimal BonusScore { get; internal set; }
        public decimal TheoreticalMaxScore { get; internal set; }
        public decimal ScoreRatio => TheoreticalMaxScore == 0 ? 0 : TotalScore / TheoreticalMaxScore;
        public int Combo { get; internal set; }
        public int MaxCombo { get; internal set; }
        public int Perfect { get; internal set; }
        public int Great { get; internal set; }
        public int Good { get; internal set; }
        public int Miss { get; internal set; }
        public int Hits => Perfect + Great + Good;
        public int JudgedCount => Hits + Miss;
        public int TotalNotes { get; internal set; }
        public bool Completed { get; internal set; }
        public string Rank { get; internal set; }
        internal PlayerScoreSnapshot Copy() => (PlayerScoreSnapshot)MemberwiseClone();
    }

    public sealed class RoundScoreResult
    {
        public PlayerScoreSnapshot Snapshot { get; }
        public bool Completed => Snapshot.Completed;
        internal RoundScoreResult(PlayerScoreSnapshot snapshot) { Snapshot = snapshot; }
    }

    public sealed class SpellResolution
    {
        public string RoundId { get; internal set; }
        public string PlayerId { get; internal set; }
        public string ResolutionId { get; internal set; }
        public string PhraseId { get; internal set; }
        public string TriggerNoteId { get; internal set; }
        public string Phase { get; internal set; }
        public SpellVfxId Spell { get; internal set; }
        public bool Success { get; internal set; }
        public BurstDamageTier? BeamTier { get; internal set; }
        public decimal? QualityRatio { get; internal set; }
        public decimal? QualityTheoreticalRaw { get; internal set; }
        public decimal RawSubtotal { get; internal set; }
        public decimal Multiplier { get; internal set; }
        public decimal BonusDelta { get; internal set; }
        public decimal FinalSubtotal => RawSubtotal + BonusDelta;
        public double TargetTime { get; internal set; }
        public double ResolvedAt { get; internal set; }
    }

    /// <summary>Deterministic per-player ledger. No Unity lifecycle, input, or VFX dependencies.</summary>
    public sealed class PlayerScoringSession : IPlayerScoringSession
    {
        private sealed class PlannedNote
        {
            internal NoteDefinition Note;
            internal bool Climax, RawOnly;
            internal int Section, GroupStart, GroupEnd;
        }
        private PlannedNote[] plan = Array.Empty<PlannedNote>();
        private Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);
        private NoteJudgement?[] received = Array.Empty<NoteJudgement?>();
        private PlayerScoreSnapshot state = new PlayerScoreSnapshot();
        private int cursor;
        private decimal groupRaw, groupTheory;
        private double receivedAt;
        private bool ended = true, notifying;
        public PlayerScoreSnapshot Snapshot => state.Copy();
        public decimal TotalScore => state.TotalScore;
        public NoteScoreTotals Totals => new NoteScoreTotals(state.TotalScore, state.TheoreticalMaxScore);
        public int Combo => state.Combo;
        public int Hits => state.Hits;
        public event Action<PlayerScoreSnapshot> ScoreChanged;
        public event Action<SpellResolution> SpellResolved;

        public static decimal ComboMultiplier(int combo) => 1m + Math.Min(combo / 10, 5) * .1m;
        public static decimal RawPoints(NoteGrade grade, int combo) =>
            10m * (grade == NoteGrade.Perfect ? 2m : grade == NoteGrade.Great ? 1.5m : grade == NoteGrade.Good ? 1m : 0m) * ComboMultiplier(combo);
        public static string FormatScore(decimal score) =>
            Math.Round(score, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);
        public static BurstDamageTier? BeamQuality(decimal actual, decimal theoretical)
        {
            if (theoretical <= 0 || actual < 0 || actual > theoretical) throw new ArgumentOutOfRangeException(nameof(actual));
            if (actual == 0) return null;
            if (actual == theoretical) return BurstDamageTier.DarkPurple;
            if (actual * 100 >= theoretical * 85) return BurstDamageTier.Magenta;
            if (actual * 100 >= theoretical * 70) return BurstDamageTier.BrightYellow;
            return BurstDamageTier.White;
        }
        public static decimal BeamMultiplier(BurstDamageTier? tier) =>
            tier == BurstDamageTier.DarkPurple ? 2m : tier == BurstDamageTier.Magenta ? 1.5m :
            tier == BurstDamageTier.BrightYellow ? 1.25m : tier == BurstDamageTier.White ? 1m : 0m;
        // AI辅助：在队友的计分逻辑上协助调整结算评级，按个人得分占该曲理论满分的比例分档。
        public static string RankFor(decimal score, decimal maximum)
        {
            if (maximum <= 0 || score < 0 || score > maximum) throw new ArgumentOutOfRangeException(nameof(score));
            if (score == maximum) return "φ";
            if (score >= maximum * .80m) return "S";
            if (score >= maximum * .60m) return "A";
            if (score >= maximum * .40m) return "B";
            if (score >= maximum * .20m) return "C";
            return "D";
        }

        public void BeginRound(string roundId, string playerId, NoteChart chartSnapshot) =>
            BeginRound(roundId, playerId, chartSnapshot, true);

        // The game also accepts older practice charts without authored scoring phrases.
        public void BeginGameplayRound(string roundId, string playerId, NoteChart chart) =>
            BeginRound(roundId, playerId, chart, false);

        private void BeginRound(string roundId, string playerId, NoteChart chartSnapshot, bool strict)
        {
            if (notifying) throw new InvalidOperationException("Cannot replace a round from a score notification.");
            if (string.IsNullOrWhiteSpace(roundId) || (playerId != "P1" && playerId != "P2"))
                throw new ArgumentException("A round ID and P1/P2 player ID are required.");
            if (state.RoundId == roundId) throw new ArgumentException("A restarted round requires a new round ID.");
            if (chartSnapshot == null) throw new ArgumentNullException(nameof(chartSnapshot));
            // beamTier is retired: even malformed legacy values cannot affect new scoring.
            var notes = Array.ConvertAll(chartSnapshot.notes ?? Array.Empty<NoteDefinition>(), n => {
                var copy = n?.Copy(); if (copy != null) copy.beamTier = null; return copy;
            });
            var chart = new NoteChart { notes = notes, rules = chartSnapshot.rules, style = chartSnapshot.style,
                musicResource = chartSnapshot.musicResource, spellSections = chartSnapshot.spellSections };
            chart.Validate();
            Array.Sort(notes, (a, b) => { int c = a.hitTime.CompareTo(b.hitTime); return c != 0 ? c : string.CompareOrdinal(a.id, b.id); });
            var next = new PlannedNote[notes.Length];
            var nextIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            var sections = chart.spellSections ?? Array.Empty<SpellSection>();
            int section = -1;
            for (int i = 0; i < notes.Length; i++)
            {
                var note = notes[i];
                bool supported = note.action == NoteAction.PhaseDefault &&
                    (note.SpellEffect == SpellVfxId.RuneBeam || note.SpellEffect == SpellVfxId.FireZone);
                if (strict && !supported)
                    throw new ArgumentException("Current scoring does not support action/spell on Note " + note.id);
                if (strict && string.IsNullOrWhiteSpace(note.phraseId)) throw new ArgumentException("Missing phraseId on Note " + note.id);
                while (section + 1 < sections.Length && sections[section + 1].startTime <= note.hitTime) section++;
                next[i] = new PlannedNote { Note = note, Section = section, RawOnly = !supported,
                    Climax = section >= 0 && sections[section].phase == "climax", GroupStart = i, GroupEnd = i };
                nextIndex.Add(note.id, i);
            }
            var calmGroups = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < next.Length; i++)
            {
                if (next[i].Climax) continue;
                int first = i;
                string phrase = next[i].Note.phraseId;
                bool unnamed = string.IsNullOrWhiteSpace(phrase);
                if (strict && !calmGroups.Add(phrase)) throw new ArgumentException("Non-contiguous calm phrase: " + phrase);
                while (i + 1 < next.Length && next[i + 1].Section == next[first].Section &&
                    (unnamed ? string.IsNullOrWhiteSpace(next[i + 1].Note.phraseId) && next[i].Note.kind != NoteKind.Cast :
                    next[i + 1].Note.phraseId == phrase)) i++;
                bool valid = next[i].Note.kind == NoteKind.Cast;
                for (int j = first; j <= i; j++)
                {
                    if (next[j].RawOnly || (j < i && next[j].Note.kind == NoteKind.Cast)) valid = false;
                }
                if (strict && !valid) throw new ArgumentException("Calm phrase must end in exactly one Cast: " + phrase);
                for (int j = first; j <= i; j++)
                {
                    next[j].RawOnly = !valid;
                    next[j].GroupStart = first;
                    next[j].GroupEnd = i;
                }
                if (!strict) continue;
                foreach (var other in next)
                    if (other.Note.phraseId == phrase && (other.Climax || other.Section != next[first].Section))
                        throw new ArgumentException("Calm phrase crosses a phase boundary: " + phrase);
            }
            decimal maximum = 0;
            for (int i = 0; i < next.Length; i++)
            {
                var spell = next[next[i].Climax ? i : next[i].GroupEnd].Note.SpellEffect;
                maximum += RawPoints(NoteGrade.Perfect, i + 1) * (next[i].RawOnly ? 1m : spell == SpellVfxId.FireZone ? 1.75m : 2m);
            }
            // Only replace the old session after the entire proposed chart validates.
            plan = next; index = nextIndex; received = new NoteJudgement?[plan.Length];
            cursor = 0; groupRaw = groupTheory = 0; receivedAt = 0; ended = false;
            state = new PlayerScoreSnapshot { RoundId = roundId, PlayerId = playerId,
                TotalNotes = plan.Length, TheoreticalMaxScore = maximum };
        }

        // ScheduleNote can extend an active practice chart. Rebuild off to the side:
        // replaying into an unsubscribed session never repeats audiovisual feedback.
        public PlayerScoringSession WithChart(NoteChart replacement)
        {
            if (ended || notifying) throw new InvalidOperationException("Only an active round can be extended.");
            var revised = new PlayerScoringSession();
            revised.BeginGameplayRound(state.RoundId, state.PlayerId, replacement);
            for (int i = 0; i < plan.Length; i++)
            {
                string id = plan[i].Note.id;
                if (!revised.index.ContainsKey(id))
                    throw new ArgumentException("The extended chart is missing Note " + id);
                if (received[i].HasValue && revised.Submit(state.RoundId, received[i].Value, receivedAt) == SubmissionStatus.Rejected)
                    throw new ArgumentException("Cannot change a judged Note: " + id);
            }
            // A late insertion cannot revoke points or leave an already settled
            // result buffered behind the new note and then emit its spell again.
            if (revised.cursor != cursor || revised.state.RawScore != state.RawScore ||
                revised.state.BonusScore != state.BonusScore || revised.Combo != Combo)
                throw new ArgumentException("新增 Note 不能改变已结算的音符顺序或得分。");
            return revised;
        }

        public SubmissionStatus Submit(string roundId, NoteJudgement judgement) => Submit(roundId, judgement, judgement.JudgedAt);

        // Unity supplies its current song clock so delayed/swept judgements retain real settlement time.
        public SubmissionStatus Submit(string roundId, NoteJudgement judgement, double observedAt)
        {
            if (ended || roundId != state.RoundId || judgement.PlayerId != state.PlayerId ||
                judgement.Grade < NoteGrade.Perfect || judgement.Grade > NoteGrade.Miss ||
                judgement.NoteId == null || !index.TryGetValue(judgement.NoteId, out int position)) return SubmissionStatus.Rejected;
            var item = plan[position];
            if (judgement.Kind != item.Note.kind || judgement.TargetTime != (double)item.Note.hitTime ||
                double.IsNaN(judgement.JudgedAt) || double.IsInfinity(judgement.JudgedAt) || judgement.JudgedAt < 0 ||
                double.IsNaN(observedAt) || double.IsInfinity(observedAt) || observedAt < judgement.JudgedAt)
                return SubmissionStatus.Rejected;
            if (received[position].HasValue) return SubmissionStatus.Duplicate;
            // Observers may inspect/resubmit, but cannot inject a new result mid-notification.
            if (notifying) return SubmissionStatus.Rejected;
            received[position] = judgement;
            receivedAt = Math.Max(receivedAt, observedAt);
            var resolutions = new List<SpellResolution>();
            while (cursor < plan.Length && received[cursor].HasValue)
            {
                Commit(plan[cursor], received[cursor].Value, resolutions);
                cursor++;
            }
            if (state.TotalScore > state.TheoreticalMaxScore) throw new InvalidOperationException("Score exceeds chart maximum.");
            var status = position < cursor ? SubmissionStatus.Applied : SubmissionStatus.Buffered;
            Notify(resolutions);
            return status;
        }

        private void Commit(PlannedNote item, NoteJudgement result, List<SpellResolution> resolutions)
        {
            if (!item.RawOnly && !item.Climax && item.GroupStart == cursor)
            {
                groupRaw = groupTheory = 0;
                for (int j = item.GroupStart; j <= item.GroupEnd; j++)
                    groupTheory += RawPoints(NoteGrade.Perfect, state.Combo + j - item.GroupStart + 1);
            }
            if (result.Grade == NoteGrade.Miss) { state.Miss++; state.Combo = 0; }
            else
            {
                state.Combo++; state.MaxCombo = Math.Max(state.MaxCombo, state.Combo);
                if (result.Grade == NoteGrade.Perfect) state.Perfect++;
                else if (result.Grade == NoteGrade.Great) state.Great++; else state.Good++;
            }
            decimal raw = RawPoints(result.Grade, state.Combo);
            state.RawScore += raw;
            if (item.RawOnly) return;
            if (!item.Climax) groupRaw += raw;
            if (!item.Climax && cursor != item.GroupEnd) return;
            bool success = result.Grade != NoteGrade.Miss;
            bool beam = item.Note.SpellEffect == SpellVfxId.RuneBeam;
            BurstDamageTier? tier = null;
            if (success && beam) tier = item.Climax
                ? (result.Grade == NoteGrade.Perfect ? BurstDamageTier.DarkPurple : result.Grade == NoteGrade.Great ? BurstDamageTier.Magenta : BurstDamageTier.BrightYellow)
                : BeamQuality(groupRaw, groupTheory);
            decimal subtotal = item.Climax ? raw : groupRaw;
            decimal multiplier = !success ? 0 : beam ? BeamMultiplier(tier) : 1.75m;
            decimal bonus = success ? subtotal * (multiplier - 1) : 0;
            state.BonusScore += bonus;
            resolutions.Add(new SpellResolution {
                RoundId = state.RoundId, PlayerId = state.PlayerId, ResolutionId = cursor.ToString(CultureInfo.InvariantCulture),
                PhraseId = item.Note.phraseId, TriggerNoteId = item.Note.id, Phase = item.Climax ? "climax" : "calm",
                Spell = item.Note.SpellEffect, Success = success, BeamTier = tier,
                QualityRatio = beam && !item.Climax ? groupRaw / groupTheory : (decimal?)null,
                QualityTheoreticalRaw = beam && !item.Climax ? groupTheory : (decimal?)null,
                RawSubtotal = subtotal, Multiplier = multiplier, BonusDelta = bonus,
                TargetTime = item.Note.hitTime, ResolvedAt = receivedAt });
        }

        private void Notify(List<SpellResolution> resolutions)
        {
            notifying = true;
            Exception failure = null;
            try
            {
                // One faulty observer must not suppress other committed notifications.
                foreach (var resolution in resolutions)
                    foreach (Action<SpellResolution> handler in SpellResolved?.GetInvocationList() ?? Array.Empty<Delegate>())
                        try { handler(resolution); } catch (Exception e) { failure = failure ?? e; }
                foreach (Action<PlayerScoreSnapshot> handler in ScoreChanged?.GetInvocationList() ?? Array.Empty<Delegate>())
                    try { handler(Snapshot); } catch (Exception e) { failure = failure ?? e; }
            }
            finally { notifying = false; }
            if (failure != null) throw new InvalidOperationException("Score committed, but an observer failed.", failure);
        }

        public RoundScoreResult EndRound(bool completed)
        {
            if (notifying) throw new InvalidOperationException("Cannot end a round from a score notification.");
            if (state.RoundId == null) throw new InvalidOperationException("BeginRound first.");
            if (ended) return new RoundScoreResult(Snapshot);
            if (completed && cursor != plan.Length) throw new InvalidOperationException("Cannot complete a round with pending notes.");
            ended = true; state.Completed = completed;
            state.Rank = completed ? RankFor(state.TotalScore, state.TheoreticalMaxScore) : null;
            Notify(new List<SpellResolution>());
            return new RoundScoreResult(Snapshot);
        }
    }
}
