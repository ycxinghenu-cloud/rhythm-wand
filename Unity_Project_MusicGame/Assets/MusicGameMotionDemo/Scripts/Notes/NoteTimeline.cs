using System;
using System.Collections.Generic;
using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    /// <summary>Pure judgement logic. Feed one PC song clock to BOTH players.</summary>
    public sealed class NoteTimeline
    {
        public sealed class Entry
        {
            public NoteDefinition Note { get; internal set; }
            public NoteGrade Grade { get; internal set; } = NoteGrade.Pending;
            public double JudgedAt { get; internal set; }
        }
        private readonly List<Entry> entries = new List<Entry>();
        private readonly HashSet<string> ids = new HashSet<string>();
        private NoteRules rules;
        private string player;
        private double lastTime = -1;
        private Vector2 previousPosition;
        private bool hasPrevious;
        public IReadOnlyList<Entry> Entries => entries;
        public event Action<NoteJudgement> Judged;
        public int JudgedCount { get; private set; }
        public bool Completed => entries.Count > 0 && JudgedCount == entries.Count;

        public void LoadChart(NoteChart chart, string playerId)
        {
            chart.Validate();
            entries.Clear(); ids.Clear(); player = playerId;
            rules = JsonUtility.FromJson<NoteRules>(JsonUtility.ToJson(chart.rules));
            lastTime = -1; JudgedCount = 0; hasPrevious = false;
            foreach (var note in chart.notes) QueueNote(note);
        }

        /// <summary>Append a future note. Never respawn a judged id or backdate a hit.</summary>
        public void QueueNote(NoteDefinition note)
        {
            NoteChart.ValidateNote(note);
            if (rules == null) throw new InvalidOperationException("LoadChart before QueueNote.");
            if (note.appearTime < lastTime || !ids.Add(note.id)) throw new ArgumentException("Note id 已存在或出现时间已经过去。");
            entries.Add(new Entry { Note = note.Copy() });
            entries.Sort((a,b) => { int c = a.Note.hitTime.CompareTo(b.Note.hitTime); return c != 0 ? c : string.CompareOrdinal(a.Note.id,b.Note.id); });
        }

        public void BreakInputHistory() { hasPrevious = false; }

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
            var results = new List<NoteJudgement>();
            foreach (var entry in entries)
            {
                if (entry.Grade != NoteGrade.Pending) continue;
                var n = entry.Note;
                var point = input.Position;
                if (n.kind == NoteKind.Normal)
                {
                    if (songTime < n.hitTime) continue;
                    // Estimate the target-beat pose between adjacent rendering frames.
                    if (hasPrevious && lastTime < n.hitTime && songTime > lastTime && songTime - lastTime <= .25)
                        point = Vector2.Lerp(previousPosition, point, (float)((n.hitTime - lastTime) / (songTime - lastTime)));
                    float error = ErrorRatio(n, point, viewportSize);
                    Finish(entry, PositionGrade(error), n.hitTime, error, results);
                }
                else
                {
                    double offset = songTime - n.hitTime;
                    float error = ErrorRatio(n, point, viewportSize);
                    if (!castUsed && input.CastPressed && Math.Abs(offset) <= rules.castWindowSeconds && error <= 1)
                    {
                        var timeGrade = Math.Abs(offset) <= rules.castPerfectSeconds ? NoteGrade.Perfect :
                            Math.Abs(offset) <= rules.castGreatSeconds ? NoteGrade.Great : NoteGrade.Good;
                        Finish(entry, (NoteGrade)Math.Max((int)timeGrade, (int)PositionGrade(error)), songTime, error, results);
                        castUsed = true; // One press cannot consume overlapping special notes.
                    }
                    else if (offset > rules.castWindowSeconds) Finish(entry, NoteGrade.Miss, songTime, error, results);
                }
            }
            previousPosition = input.Position; hasPrevious = true; lastTime = songTime;
            // Commit state before invoking observers (score/Boss/VFX); no double judgement.
            foreach (var result in results) Judged?.Invoke(result);
        }

        private void Finish(Entry entry, NoteGrade grade, double at, float error, List<NoteJudgement> results)
        {
            entry.Grade = grade; entry.JudgedAt = at; JudgedCount++;
            results.Add(new NoteJudgement(player,entry.Note,grade,at,error));
        }
        private NoteGrade PositionGrade(float error) => error <= rules.perfectRadiusRatio ? NoteGrade.Perfect :
            error <= rules.greatRadiusRatio ? NoteGrade.Great : error <= 1 ? NoteGrade.Good : NoteGrade.Miss;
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
