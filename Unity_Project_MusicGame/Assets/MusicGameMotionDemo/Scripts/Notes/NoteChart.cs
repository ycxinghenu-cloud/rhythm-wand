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
        // AI辅助：协助把谱面指定的魔咒名称映射到已有特效，未指定时沿用光束。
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
        public Color castColor = new Color(.95f, .55f, .91f, 1);
        public float approachScale = 1.55f;
        public float radiusScale = 1f;
        public float positionSpread = 1f;
        public NoteLayout Layout => new NoteLayout(radiusScale, positionSpread);
        public float lineWidth = 1.1f;
        public float feedbackSeconds = .35f;
        public bool showRunes = true;
    }

    public readonly struct NoteLayout
    {
        public const float MinSizeScale = .5f, MaxSizeScale = 1.5f;
        public readonly float RadiusScale, PositionSpread;

        public NoteLayout(float radiusScale, float positionSpread)
        {
            // JsonUtility may zero-initialise fields omitted from older charts.
            RadiusScale = radiusScale == 0 ? 1 : radiusScale;
            PositionSpread = positionSpread == 0 ? 1 : positionSpread;
        }

        public static bool IsValidSizeScale(float scale) => scale >= MinSizeScale && scale <= MaxSizeScale;

        public NoteLayout WithSizeScale(float scale)
        {
            if (!IsValidSizeScale(scale))
                throw new ArgumentOutOfRangeException(nameof(scale), "光圈大小必须在 50%～150% 之间。");
            return new NoteLayout(RadiusScale * scale, PositionSpread);
        }

        public Vector2 Center(NoteDefinition note)
        {
            if (PositionSpread == 1 && RadiusScale == 1) return note.Position;
            Vector2 midpoint = new Vector2(.5f, .5f);
            Vector2 point = midpoint + (note.Position - midpoint) * PositionSpread;
            // Short-side radius is a conservative margin for both solo and split-screen.
            // The toolbar occupies the bottom 15.5% of the viewport.
            float padding = Mathf.Min(note.radius * RadiusScale, .42f);
            return new Vector2(Mathf.Clamp(point.x, padding, 1 - padding),
                Mathf.Clamp(point.y, .155f + padding, 1 - padding));
        }

        public NoteDefinition CopyForPlay(NoteDefinition source)
        {
            var note = source.Copy();
            Vector2 point = Center(source);
            note.x = point.x;
            note.y = point.y;
            note.radius *= RadiusScale;
            return note;
        }
    }

    [Serializable]
    public sealed class NoteRules
    {
        public const float DefaultApproachSeconds = .6f;
        // Both note kinds use these cutoffs after the beat. Older charts also use them before it.
        public float normalPerfectSeconds = .30f;
        public float normalGreatSeconds = .60f;
        public float normalWindowSeconds = 1f;
        public bool normalUseEarlyWindows;
        public bool normalAllEarlyPerfect;
        public float normalEarlyPerfectSeconds = .30f;
        public float normalEarlyGreatSeconds = .60f;
        // Retained for older serialized charts and authoring tools. Runtime timing is shared.
        [HideInInspector] public float castPerfectSeconds = .08f;
        [HideInInspector] public float castGreatSeconds = .14f;
        [HideInInspector] public float castWindowSeconds = .22f;
        // Ordinary notes accept contact and Cast notes accept a press from the same opening time.
        public bool normalHitFromAppearance;
        // Earlier charts can still restrict early contacts and order overlapping targets.
        public bool orderedHits;
        public float earlyHitLimitSeconds;
        public float WindowSeconds(NoteKind kind) => normalWindowSeconds;
        public NoteRules Copy() => (NoteRules)MemberwiseClone();
    }

    [Serializable]
    public sealed class NoteBossRules
    {
        // Fraction of this player's full-song theoretical score. Zero disables the milestone.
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
                throw new ArgumentException("boss.damagedScoreRatio 须在 0～1 之间，0 表示关闭自动战损切换。");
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
                rules.normalPerfectSeconds < 0 || rules.normalPerfectSeconds >= rules.normalGreatSeconds ||
                rules.normalGreatSeconds >= rules.normalWindowSeconds ||
                !Finite(rules.earlyHitLimitSeconds) || rules.earlyHitLimitSeconds < 0 || rules.earlyHitLimitSeconds > 2)
                throw new ArgumentException("判定档位必须从严到宽递增。");
            if (rules.normalUseEarlyWindows && !rules.normalAllEarlyPerfect &&
                (!Finite(rules.normalEarlyPerfectSeconds) || !Finite(rules.normalEarlyGreatSeconds) ||
                 rules.normalEarlyPerfectSeconds < 0 || rules.normalEarlyPerfectSeconds >= rules.normalEarlyGreatSeconds))
                throw new ArgumentException("提前 Perfect、Great 上限须为非负数且依次增大。");
            if (!Finite(style.radiusScale) || style.radiusScale < 0 || style.radiusScale > 2 ||
                !Finite(style.positionSpread) || style.positionSpread < 0 || style.positionSpread > 2 ||
                !Finite(style.approachScale) || style.approachScale < 1.1f || style.approachScale > 5 ||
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

    /// <summary>Legacy score counter retained for older callers.</summary>
    [Obsolete("Use PlayerScoringSession for round scoring.")]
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
