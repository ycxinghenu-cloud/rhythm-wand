using System;
using System.Collections.Generic;
using UnityEngine;
using RhythmWand.GameplayVFX;

namespace MusicGame.MotionDemo.Notes
{
    public enum NoteKind { Normal, Cast }
    // Keep PhaseDefault at zero: JsonUtility defaults omitted enum fields to zero.
    // Existing charts retain calm/climax rules; newly authored charts can opt in
    // to Trace=1, Attack=2 or Defense=3 without changing the spell catalogue.
    public enum NoteAction { PhaseDefault, Trace, Attack, Defense }
    public enum NoteGrade { Pending = -1, Perfect, Great, Good, Miss }

    [Serializable]
    public sealed class SpellSection
    {
        public float startTime;
        public string phase;
    }

    [Serializable]
    public sealed class NoteDefinition
    {
        public string id;
        public float appearTime;
        public float hitTime;
        public float x = .5f;
        public float y = .5f;
        // Radius uses the SHORTER side of one player's viewport, not screen width.
        public float radius = .026f;
        public NoteKind kind;
        public NoteAction action;
        // Exact chart spelling matches the VFX catalogue. An omitted value casts a beam.
        public string spell;
        public string phraseId;
        // Optional difficulty ceiling. Empty retains the legacy grade-based colors.
        public string beamTier;
        public BurstDamageTier? AuthoredBeamTier
        {
            get {
                if(string.IsNullOrEmpty(beamTier)) return null;
                if(Enum.TryParse(beamTier,out BurstDamageTier value) && Enum.GetName(typeof(BurstDamageTier),value)==beamTier)
                    return value;
                throw new ArgumentException($"Note {id} 的 beamTier 无效：{beamTier}");
            }
        }
        public SpellVfxId SpellEffect
        {
            get
            {
                if (string.IsNullOrEmpty(spell)) return SpellVfxId.RuneBeam;
                if (Enum.TryParse(spell, out SpellVfxId value) && Enum.GetName(typeof(SpellVfxId), value) == spell)
                    return value;
                throw new ArgumentException($"Note {id} 的 spell 无效：{spell}");
            }
        }
        public Vector2 Position => new Vector2(x, y);
        public float ApproachSeconds => hitTime - appearTime;
        public NoteDefinition Copy() => (NoteDefinition)MemberwiseClone();
    }

    [Serializable]
    public sealed class NoteStyle
    {
        public Color targetColor = new Color(.95f, .77f, .38f, 1);
        public Color approachColor = new Color(.67f, .49f, 1, 1);
        public Color hitColor = new Color(.29f, .91f, 1, 1);
        public Color missColor = new Color(.78f, .32f, .43f, 1);
        public Color castColor = new Color(1, .85f, .12f, 1);
        public float approachScale = 1.55f;
        public float lineWidth = 1.1f;
        public float feedbackSeconds = .35f;
        public bool showRunes = true;
    }

    [Serializable]
    public sealed class NoteRules
    {
        // Symmetric windows around the beat. Distance only determines target contact.
        public float normalPerfectSeconds = .30f;
        public float normalGreatSeconds = .60f;
        public float normalWindowSeconds = 1f;
        public float castPerfectSeconds = .08f;
        public float castGreatSeconds = .14f;
        public float castWindowSeconds = .22f;
        // Opt in for overlapping trajectories. Old charts retain their original rules.
        public bool orderedHits;
        public float earlyHitLimitSeconds;
        public float WindowSeconds(NoteKind kind) => kind == NoteKind.Cast ? castWindowSeconds : normalWindowSeconds;
        public NoteRules Copy() => (NoteRules)MemberwiseClone();
    }

    [Serializable]
    public sealed class NoteBossRules
    {
        // Fraction of the full-song theoretical score, not judgement accuracy
        // or playback progress. Zero/omitted disables automatic form switching.
        public float damagedScoreRatio;
    }

    [Serializable]
    public sealed class NoteChart
    {
        public string title = "星辉练习";
        // Optional local AudioClip below Resources; no extension. Empty keeps silent custom charts valid.
        public string musicResource = "";
        public NoteStyle style = new NoteStyle();
        public NoteRules rules = new NoteRules();
        public SpellSection[] spellSections;
        public NoteBossRules boss;
        public NoteDefinition[] notes = Array.Empty<NoteDefinition>();

        public void Validate()
        {
            if (notes == null || notes.Length == 0 || notes.Length > 10000)
                throw new ArgumentException("谱面需包含 1～10000 个 Note。");
            if (style == null || rules == null) throw new ArgumentException("谱面缺少 style 或 rules。");
            if (boss != null && (!Finite(boss.damagedScoreRatio) || boss.damagedScoreRatio < 0 || boss.damagedScoreRatio > 1))
                throw new ArgumentException("boss.damagedScoreRatio 应在 0～1 之间；0 表示关闭自动战损切换。");
            if (!string.IsNullOrEmpty(musicResource) &&
                (musicResource.Contains("..") || musicResource.Contains(":") || musicResource.Contains("\\") || musicResource.StartsWith("/")))
                throw new ArgumentException("音乐路径应相对于 Resources，且不含扩展名。");
            float previous = -1;
            foreach (var section in spellSections ?? Array.Empty<SpellSection>())
            {
                if (section == null || !Finite(section.startTime) || section.startTime < 0 ||
                    section.startTime <= previous || (section.phase != "calm" && section.phase != "climax"))
                    throw new ArgumentException("spellSections 需按非负起始秒数严格递增，phase 取 calm 或 climax。");
                previous = section.startTime;
            }
            var ids = new HashSet<string>();
            foreach (var note in notes)
            {
                ValidateNote(note);
                if (!ids.Add(note.id)) throw new ArgumentException("重复的 Note id：" + note.id);
            }
            if (!Finite(rules.normalPerfectSeconds) || !Finite(rules.normalGreatSeconds) || !Finite(rules.normalWindowSeconds) ||
                rules.normalPerfectSeconds <= 0 || rules.normalPerfectSeconds >= rules.normalGreatSeconds ||
                rules.normalGreatSeconds >= rules.normalWindowSeconds ||
                !Finite(rules.castPerfectSeconds) || !Finite(rules.castGreatSeconds) || !Finite(rules.castWindowSeconds) ||
                rules.castPerfectSeconds <= 0 || rules.castPerfectSeconds >= rules.castGreatSeconds ||
                rules.castGreatSeconds >= rules.castWindowSeconds ||
                !Finite(rules.earlyHitLimitSeconds) || rules.earlyHitLimitSeconds < 0 || rules.earlyHitLimitSeconds > 2)
                throw new ArgumentException("判定档位必须从严到宽递增。");
            if (!Finite(style.approachScale) || style.approachScale < 1.1f || style.approachScale > 5 ||
                !Finite(style.lineWidth) || style.lineWidth < .5f || style.lineWidth > 8 ||
                !Finite(style.feedbackSeconds) || style.feedbackSeconds < .1f || style.feedbackSeconds > 3 ||
                !ValidColor(style.targetColor) || !ValidColor(style.approachColor) || !ValidColor(style.hitColor) ||
                !ValidColor(style.missColor) || !ValidColor(style.castColor))
                throw new ArgumentException("光圈样式数值超出有效范围。");
        }

        public static void ValidateNote(NoteDefinition note)
        {
            if (note == null || string.IsNullOrWhiteSpace(note.id) || !Finite(note.appearTime) || note.appearTime < 0 ||
                !Finite(note.hitTime) || note.hitTime < 0 ||
                !Finite(note.x) || !Finite(note.y) || note.x < 0 || note.x > 1 || note.y < 0 || note.y > 1 ||
                !Finite(note.radius) || note.radius < .02f || note.radius > .25f ||
                note.ApproachSeconds < .1f || note.ApproachSeconds > 30 ||
                (note.kind != NoteKind.Normal && note.kind != NoteKind.Cast) ||
                (int)note.action < 0 || (int)note.action > (int)NoteAction.Defense ||
                (note.kind == NoteKind.Cast && (note.action == NoteAction.Attack || note.action == NoteAction.Defense)))
                throw new ArgumentException("Note 的 id、时间、坐标、半径或类型无效。");
            _ = note.SpellEffect;
            _ = note.AuthoredBeamTier;
        }
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool ValidColor(Color c) => Finite(c.r) && Finite(c.g) && Finite(c.b) && Finite(c.a) &&
            c.r >= 0 && c.r <= 1 && c.g >= 0 && c.g <= 1 && c.b >= 0 && c.b <= 1 && c.a >= 0 && c.a <= 1;
    }

    public readonly struct NoteInput
    {
        public readonly Vector2 Position;
        public readonly bool Available;
        public readonly bool CastPressed;
        public NoteInput(Vector2 position, bool available, bool castPressed = false)
        { Position = position; Available = available; CastPressed = castPressed; }
    }

    /// <summary>Independent per-player round score. Each note contributes at most once.</summary>
    public sealed class NoteScore
    {
        private readonly HashSet<string> counted = new HashSet<string>();
        public int Points { get; private set; }
        public int Hits { get; private set; }
        public int Combo { get; private set; }
        public static int PointsFor(NoteGrade grade) => grade == NoteGrade.Perfect ? 300 :
            grade == NoteGrade.Great ? 200 : grade == NoteGrade.Good ? 100 : 0;

        public bool Add(NoteJudgement result)
        {
            if (result.Grade < NoteGrade.Perfect || result.Grade > NoteGrade.Miss ||
                string.IsNullOrEmpty(result.NoteId) || !counted.Add(result.NoteId)) return false;
            if (result.Grade == NoteGrade.Miss) Combo = 0;
            else { Hits++; Combo++; Points += PointsFor(result.Grade); }
            return true;
        }

        public void Reset() { counted.Clear(); Points = Hits = Combo = 0; }
    }

    public readonly struct NoteJudgement
    {
        public readonly string PlayerId, NoteId;
        public readonly NoteKind Kind;
        public readonly NoteGrade Grade;
        public readonly double TargetTime, JudgedAt;
        // Negative means early, positive means late; Miss is the expiration time.
        public double TimingErrorSeconds => JudgedAt - TargetTime;
        // Diagnostic only, never used to choose a successful hit's grade.
        public readonly float PositionErrorRatio;
        public NoteJudgement(string player, NoteDefinition note, NoteGrade grade, double at, float error)
        { PlayerId = player; NoteId = note.id; Kind = note.kind; Grade = grade; TargetTime = note.hitTime; JudgedAt = at; PositionErrorRatio = error; }
    }
}
