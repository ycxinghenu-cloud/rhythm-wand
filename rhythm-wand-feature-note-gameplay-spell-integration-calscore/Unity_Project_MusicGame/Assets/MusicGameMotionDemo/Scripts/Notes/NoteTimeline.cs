using System;
using System.Collections.Generic;
using UnityEngine;
using RhythmWand.GameplayVFX;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Pure judgement logic. Feed one PC song clock to BOTH players.</summary>
    public sealed class NoteTimeline
    {
        public sealed class Entry
        {
            public NoteDefinition Note { get; internal set; }
            public NoteGrade Grade { get; internal set; } = NoteGrade.Pending;
            internal int SpellSectionIndex;
            internal bool InClimax;
            internal NoteJudgement Result;
            public double JudgedAt { get; internal set; }
            public float ApproachSeconds { get; internal set; }
            public float LateWindowSeconds { get; internal set; }
            public float ApproachProgress(double songTime) =>
                Mathf.Clamp01(ApproachTravel(songTime));
            // Keep the moving ring travelling through the target instead of freezing at 100%.
            // This is visual only: the fixed target and the late judgement window remain active.
            public float ApproachTravel(double songTime) =>
                Mathf.Max(0,1+(float)((songTime-Note.hitTime)/ApproachSeconds));
            public float ApproachOpacity(double songTime) =>
                1-Mathf.SmoothStep(0,1,(float)((songTime-Note.hitTime)/.18));
            public float LateProgress(double songTime) =>
                Mathf.Clamp01((float)((songTime-Note.hitTime)/LateWindowSeconds));
            public float TargetOpacity(double songTime) => 1-LateProgress(songTime);
        }
        private readonly List<Entry> entries = new List<Entry>();
        private readonly HashSet<string> ids = new HashSet<string>();
        private NoteRules rules;
        private string player;
        private double lastTime = -1;
        private Vector2 previousPosition;
        private Vector2 previousViewport;
        private bool hasPrevious;
        private float? approachOverride;
        private const double TimeTolerance = .000001; // float chart times / boundary arithmetic
        public IReadOnlyList<Entry> Entries => entries;
        public event Action<NoteJudgement> Judged;
        public event Action<NoteJudgement, SpellVfxId> SpellCast;
        // Explicit compatibility mode for old action charts. The scoring game leaves this disabled.
        public bool EnableLegacySpells { get; set; }
        private SpellSection[] spellSections;
        private readonly List<Entry> waitingCasts = new List<Entry>();
        public int JudgedCount { get; private set; }
        public bool Completed => entries.Count > 0 && JudgedCount == entries.Count;

        public void LoadChart(NoteChart chart, string playerId, float? approachSeconds = null)
        {
            chart.Validate();
            if (approachSeconds.HasValue) ValidateApproach(approachSeconds.Value);
            entries.Clear(); ids.Clear(); waitingCasts.Clear(); player = playerId;
            // Snapshot phase/rule values just like the individual notes: editor
            // changes after loading must not alter an in-progress round.
            spellSections = Array.ConvertAll(chart.spellSections ?? Array.Empty<SpellSection>(),
                section => new SpellSection { startTime = section.startTime, phase = section.phase });
            rules = chart.rules.Copy();
            approachOverride = approachSeconds;
            lastTime = -1; JudgedCount = 0; hasPrevious = false;
            foreach (var note in chart.notes) QueueNote(note);
        }

        /// <summary>Append a future note. Never respawn a judged id or backdate a hit.</summary>
        public void QueueNote(NoteDefinition note)
        {
            NoteChart.ValidateNote(note);
            if (rules == null) throw new InvalidOperationException("LoadChart before QueueNote.");
            if (note.appearTime < lastTime || !ids.Add(note.id)) throw new ArgumentException("Note id 已存在或出现时间已经过去。");
            var entry = new Entry { Note = note.Copy(), ApproachSeconds = note.ApproachSeconds,
                LateWindowSeconds = rules.WindowSeconds(note.kind) };
            int section = spellSections.Length - 1;
            while (section >= 0 && spellSections[section].startTime > note.hitTime) section--;
            entry.SpellSectionIndex = section;
            entry.InClimax = section >= 0 && spellSections[section].phase == "climax";
            // Queued near-term notes retain their authored timing if an override would backdate their appearance.
            if (approachOverride.HasValue && PreviewStart(note, approachOverride.Value) >= lastTime)
                ApplyApproach(entry, approachOverride.Value);
            entries.Add(entry);
            entries.Sort((a,b) => { int c = a.Note.hitTime.CompareTo(b.Note.hitTime); return c != 0 ? c : string.CompareOrdinal(a.Note.id,b.Note.id); });
        }

        public void BreakInputHistory() { hasPrevious = false; }

        /// <summary>Retune future circles without moving their beats or jumping any visible circle.</summary>
        public void SetApproachSeconds(float seconds, double songTime)
        {
            ValidateApproach(seconds);
            if (double.IsNaN(songTime) || double.IsInfinity(songTime) || songTime < 0 || songTime < lastTime)
                throw new ArgumentException("缩圈设置需要当前有效音乐时间。");
            if (rules == null) throw new InvalidOperationException("LoadChart before changing approach duration.");
            approachOverride = seconds;
            foreach (var entry in entries)
                if (entry.Grade == NoteGrade.Pending && songTime < entry.Note.appearTime &&
                    songTime < PreviewStart(entry.Note, seconds)) ApplyApproach(entry, seconds);
        }

        private static void ValidateApproach(float seconds)
        {
            if (!NoteChart.Finite(seconds) || seconds < .1f || seconds > 30)
                throw new ArgumentException("缩圈时长应在 0.1～30 秒之间。");
        }
        // A faster shrink must not remove the early Good window: show the target first,
        // then start its outer ring at hitTime - seconds. After the beat it remains hittable.
        private float PreviewStart(NoteDefinition note, float seconds) =>
            Mathf.Max(0, note.hitTime - Mathf.Max(seconds, rules.WindowSeconds(note.kind)));
        private void ApplyApproach(Entry entry, float seconds)
        {
            entry.ApproachSeconds = Mathf.Min(seconds, entry.Note.hitTime);
            entry.Note.appearTime = PreviewStart(entry.Note, seconds);
        }

        public void Advance(double songTime, NoteInput input, Vector2 viewportSize)
        {
            if (double.IsNaN(songTime) || double.IsInfinity(songTime) || songTime < 0 || songTime < lastTime)
                throw new ArgumentException("节拍时间必须有效且单调递增；重开应 LoadChart。");
            if (!NoteChart.Finite(viewportSize.x) || !NoteChart.Finite(viewportSize.y) || viewportSize.x <= 0 || viewportSize.y <= 0)
                throw new ArgumentException("视口尺寸无效。");
            // No input is not a Miss. The session owner must freeze its clock on disconnect.
            if (!input.Available || !NoteChart.Finite(input.Position.x) || !NoteChart.Finite(input.Position.y))
            { hasPrevious = false; return; }
            bool castUsed = false;
            bool orderedBlocked = false;
            // Do not turn a pause, resize, or a stale pose jump into a swept hit.
            bool continuous = hasPrevious && songTime > lastTime && songTime - lastTime <= .25 && previousViewport == viewportSize;
            var results = new List<NoteJudgement>();
            for(int index=0;index<entries.Count;index++)
            {
                var entry=entries[index];
                if (entry.Grade != NoteGrade.Pending) continue;
                var n = entry.Note;
                var point = input.Position;
                bool mayHit=!rules.orderedHits || !orderedBlocked;
                if(rules.orderedHits) orderedBlocked=true;
                double deadline=n.hitTime+rules.WindowSeconds(n.kind);
                // One missed linked target must not block the remaining stream.
                if(rules.orderedHits && index+1<entries.Count)
                    deadline=Math.Min(deadline,Math.Max(n.hitTime,entries[index+1].Note.hitTime-.001));
                if (n.kind == NoteKind.Normal)
                {
                    double opensAt = Math.Max(n.appearTime, n.hitTime - rules.normalWindowSeconds);
                    if(rules.earlyHitLimitSeconds>0)
                        opensAt=Math.Max(opensAt,n.hitTime-rules.earlyHitLimitSeconds);
                    // A target may appear around an already-held tip, or input history may
                    // have been broken by calibration/resume. Confirm contact over two
                    // consecutive samples instead of requiring another exit and re-entry.
                    // An early hold is consumed when the window opens (Good), never
                    // silently upgraded to Perfect by waiting for the beat.
                    if (continuous && mayHit)
                    {
                        bool held = ErrorRatio(n, previousPosition, viewportSize) <= 1;
                        double fraction = 0;
                        if (held || TryArrival(n, previousPosition, point, viewportSize, out fraction))
                        {
                            double contactedAt = Math.Max(lastTime + (songTime - lastTime) * fraction, opensAt);
                            double offset = Math.Abs(contactedAt - n.hitTime);
                            var contactPoint = Vector2.Lerp(previousPosition, point,
                                (float)((contactedAt - lastTime) / (songTime - lastTime)));
                            float error = ErrorRatio(n, contactPoint, viewportSize);
                            // Check where the tip was when eligibility began. A sweep that
                            // left the circle before the window opened must not score.
                            if (contactedAt <= songTime + TimeTolerance &&
                                contactedAt <= deadline + TimeTolerance &&
                                offset <= rules.normalWindowSeconds + TimeTolerance && error <= 1.00001f)
                                Finish(entry, TimeGrade(offset, rules.normalPerfectSeconds, rules.normalGreatSeconds),
                                    contactedAt, error, results);
                        }
                    }
                    // Test the swept entry before expiring: a frame may straddle the late boundary.
                    if (entry.Grade == NoteGrade.Pending && songTime > deadline + TimeTolerance)
                        Finish(entry, NoteGrade.Miss, songTime, ErrorRatio(n, point, viewportSize), results);
                }
                else
                {
                    double offset = songTime - n.hitTime;
                    float error = ErrorRatio(n, point, viewportSize);
                    if (!castUsed && input.CastPressed && songTime >= n.appearTime && songTime<=deadline+TimeTolerance && Math.Abs(offset) <= rules.castWindowSeconds + TimeTolerance && error <= 1)
                    {
                        Finish(entry, TimeGrade(Math.Abs(offset), rules.castPerfectSeconds, rules.castGreatSeconds), songTime, error, results);
                        castUsed = true; // One press cannot consume overlapping special notes.
                    }
                    else if (songTime > deadline + TimeTolerance) Finish(entry, NoteGrade.Miss, songTime, error, results);
                }
            }
            previousPosition = input.Position; previousViewport = viewportSize; hasPrevious = true; lastTime = songTime;
            // Commit state before invoking observers (score/Boss/VFX); no double judgement.
            foreach (var result in results) Judged?.Invoke(result);
            if (EnableLegacySpells && results.Count > 0) ResolveSpells();
        }

        private enum PhraseStatus { Waiting, Failed, Complete }

        private void ResolveSpells()
        {
            for (int i = 0; i < waitingCasts.Count;)
            {
                var cast = waitingCasts[i];
                var prerequisite = cast.Note.kind != NoteKind.Cast || cast.InClimax
                    ? PhraseStatus.Complete : CheckPhrase(cast);
                if (prerequisite == PhraseStatus.Waiting) { i++; continue; }
                waitingCasts.RemoveAt(i);
                if (prerequisite == PhraseStatus.Complete)
                    SpellCast?.Invoke(cast.Result, cast.Note.SpellEffect);
            }
        }

        // Use chart order, since overlapping windows can resolve in a different order.
        private PhraseStatus CheckPhrase(Entry cast)
        {
            bool pending = false;
            if(!string.IsNullOrEmpty(cast.Note.phraseId))
            {
                foreach(var prior in entries) {
                    if(prior==cast || prior.Note.hitTime>cast.Note.hitTime || prior.SpellSectionIndex!=cast.SpellSectionIndex ||
                        prior.Note.phraseId!=cast.Note.phraseId || prior.Note.kind==NoteKind.Cast) continue;
                    if(prior.Grade==NoteGrade.Pending) pending=true;
                }
                return pending?PhraseStatus.Waiting:PhraseStatus.Complete;
            }
            for (int i = entries.IndexOf(cast) - 1; i >= 0; i--)
            {
                var prior = entries[i];
                if (prior.SpellSectionIndex != cast.SpellSectionIndex || prior.Note.kind == NoteKind.Cast) break;
                if (prior.Grade == NoteGrade.Pending) pending = true;
            }
            return pending ? PhraseStatus.Waiting : PhraseStatus.Complete;
        }

        private void Finish(Entry entry, NoteGrade grade, double at, float error, List<NoteJudgement> results)
        {
            entry.Grade = grade; entry.JudgedAt = at; JudgedCount++;
            entry.Result = new NoteJudgement(player, entry.Note, grade, at, error);
            results.Add(entry.Result);
            // Defense/trace hits still score and request local hit feedback. Only
            // successful Casts, explicit attacks and legacy climax hits emit spells.
            if (EnableLegacySpells && grade != NoteGrade.Miss && NoteSongCatalog.EmitsSpell(entry.Note, entry.InClimax))
                waitingCasts.Add(entry);
        }
        private static NoteGrade TimeGrade(double error, float perfect, float great) =>
            error <= perfect + TimeTolerance ? NoteGrade.Perfect : error <= great + TimeTolerance ? NoteGrade.Great : NoteGrade.Good;

        /// <summary>First intersection with the visible inner circle, using per-player pixel coordinates.
        /// A fast sweep can enter and leave between two frames; interpolate its entry time.</summary>
        private static bool TryArrival(NoteDefinition note, Vector2 from, Vector2 to, Vector2 size, out double fraction)
        {
            fraction = 0;
            double radius = note.radius * Math.Min(size.x, size.y);
            double x = (from.x - note.x) * (double)size.x, y = (from.y - note.y) * (double)size.y;
            double dx = (to.x - from.x) * (double)size.x, dy = (to.y - from.y) * (double)size.y;
            double c = x * x + y * y - radius * radius;
            double a = dx * dx + dy * dy;
            if (c <= 0 || a <= .00000001) return false; // Already inside, or not moving.
            double b = x * dx + y * dy;
            double discriminant = b * b - a * c;
            if (discriminant <= 0) return false; // A tangent does not enter the circle.
            fraction = (-b - Math.Sqrt(discriminant)) / a;
            return fraction >= 0 && fraction <= 1;
        }
        public static float ErrorRatio(NoteDefinition note, Vector2 point, Vector2 size) =>
            Vector2.Scale(point - note.Position, size).magnitude / (note.radius * Mathf.Min(size.x, size.y));
        public static float ApproachProgress(NoteDefinition note, double songTime) =>
            Mathf.Clamp01((float)((songTime - note.appearTime) / note.ApproachSeconds));
    }

    /// <summary>MusicManager can provide an adapter that pauses audio AND this song clock.</summary>
    public interface INoteClock
    {
        double SongTime { get; }
        void Reset();
        void SetPaused(bool paused);
    }

    public sealed class PracticeNoteClock : INoteClock
    {
        private double elapsed, anchor;
        private bool paused = true;
        public double SongTime => elapsed + (paused ? 0 : AudioSettings.dspTime - anchor);
        public void Reset() { elapsed = 0; anchor = AudioSettings.dspTime; paused = true; }
        public void SetPaused(bool value)
        {
            if (value == paused) return;
            elapsed = SongTime; anchor = AudioSettings.dspTime; paused = value;
        }
    }
}
