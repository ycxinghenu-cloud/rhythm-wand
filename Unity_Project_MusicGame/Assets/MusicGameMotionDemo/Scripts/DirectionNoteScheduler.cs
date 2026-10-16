using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MusicGame.MotionDemo
{
    /// <summary>Owns one player's falling-arrow lane and motion-window judgement.</summary>
    public sealed class DirectionNoteScheduler : MonoBehaviour
    {
        [SerializeField] private float travelSeconds = 2f;
        [SerializeField] private float noteInterval = 0.9f;
        [SerializeField] private float judgementWindow = 0.16f;
        [SerializeField] private float directionDotThreshold = 0.7f;

        private sealed class RuntimeNote
        {
            public Direction8 direction;
            public float hitTime;
            public DirectionNoteView view;
            public DirectionNoteState state;
        }

        private readonly List<RuntimeNote> activeNotes = new List<RuntimeNote>();
        private IMotionGestureSource controller;
        private RectTransform lane;
        private Sprite solidSprite;
        private Font font;
        private MotionGestureDetector gestureDetector;
        private float nextHitTime;
        private Direction8 previousDirection;
        private bool configured;

        public void Configure(IMotionGestureSource source, RectTransform laneRoot, Sprite sprite, Font textFont)
        {
            controller = source;
            lane = laneRoot;
            solidSprite = sprite;
            font = textFont;
            gestureDetector = new MotionGestureDetector();
            nextHitTime = Time.unscaledTime + travelSeconds;
            configured = true;
            CreateJudgeLine();
        }

        private void Update()
        {
            if (!configured || lane == null) return;
            var now = Time.unscaledTime;
            while (nextHitTime - travelSeconds <= now)
            {
                SpawnNote(nextHitTime);
                nextHitTime += Mathf.Max(0.25f, noteInterval);
            }

            var deltaTime = Mathf.Max(Time.unscaledDeltaTime, 0.005f);
            if (gestureDetector.TryRead(controller, now, deltaTime, out var gesture))
                JudgeGesture(gesture, now);

            for (var i = activeNotes.Count - 1; i >= 0; i--)
            {
                var note = activeNotes[i];
                var progress = (now - (note.hitTime - travelSeconds)) / travelSeconds;
                note.view.SetProgress(progress, 0.94f, 0.5f);
                if (note.state == DirectionNoteState.Pending && now > note.hitTime + judgementWindow)
                    SetState(note, DirectionNoteState.Failed);
                if (now > note.hitTime + judgementWindow + 0.3f)
                {
                    Destroy(note.view.gameObject);
                    activeNotes.RemoveAt(i);
                }
            }
        }

        private void SpawnNote(float hitTime)
        {
            var direction = (Direction8)Random.Range(0, 8);
            if (direction == previousDirection) direction = (Direction8)(((int)direction + Random.Range(1, 8)) % 8);
            previousDirection = direction;

            // UI notes must be created with RectTransform from the start. A normal
            // GameObject only has Transform, so DirectionNoteView cannot position it.
            var noteObject = new GameObject($"{name} {direction} Note", typeof(RectTransform));
            noteObject.transform.SetParent(lane, false);
            var view = noteObject.AddComponent<DirectionNoteView>();
            view.Configure(direction, font);
            view.SetProgress(0f, 0.94f, 0.5f);
            activeNotes.Add(new RuntimeNote { direction = direction, hitTime = hitTime, view = view, state = DirectionNoteState.Pending });
        }

        private void JudgeGesture(MotionGesture gesture, float now)
        {
            RuntimeNote candidate = null;
            var closest = float.MaxValue;
            foreach (var note in activeNotes)
            {
                if (note.state != DirectionNoteState.Pending) continue;
                var distance = Mathf.Abs(now - note.hitTime);
                if (distance <= judgementWindow && distance < closest)
                {
                    candidate = note;
                    closest = distance;
                }
            }
            if (candidate == null) return;
            var alignment = Vector2.Dot(gesture.vector.normalized, Direction8Utility.ToVector(candidate.direction));
            SetState(candidate, alignment >= directionDotThreshold ? DirectionNoteState.Success : DirectionNoteState.Failed);
        }

        private static void SetState(RuntimeNote note, DirectionNoteState state)
        {
            note.state = state;
            note.view.SetState(state);
        }

        private void CreateJudgeLine()
        {
            var lineObject = new GameObject("Direction Judge Line", typeof(RectTransform));
            lineObject.transform.SetParent(lane, false);
            var rect = lineObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.08f, 0.495f);
            rect.anchorMax = new Vector2(0.92f, 0.505f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = lineObject.AddComponent<Image>();
            image.sprite = solidSprite;
            image.color = new Color(1f, 1f, 1f, 0.75f);
        }
    }
}
