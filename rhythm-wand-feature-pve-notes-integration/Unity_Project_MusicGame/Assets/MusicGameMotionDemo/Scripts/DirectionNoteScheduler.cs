using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MusicGame.MotionDemo
{
    /// <summary>Radial eight-direction notes plus a central cast note.</summary>
    public sealed class DirectionNoteScheduler : MonoBehaviour
    {
        [SerializeField] private float travelSeconds = 2f;
        [SerializeField] private float noteInterval = 0.72f;
        [SerializeField] private float judgementWindow = 0.18f;
        [Header("Screen-space lane travel")]
        [SerializeField, Range(0.01f, 0.25f)] private float spawnRadius = 0.04f;
        // 0.30 places the line centre at 0.80/0.20 viewport coordinates,
        // leaving a 20% margin to each screen edge.
        [SerializeField, Range(0.20f, 0.49f)] private float judgeRadius = 0.30f;
        [SerializeField, Range(0.02f, 0.25f)] private float judgeLineLength = 0.14f;
        [SerializeField, Range(0.08f, 0.25f)] private float directionJudgeTolerance = 0.17f;
        [SerializeField, Range(0.08f, 0.22f)] private float centralJudgeTolerance = 0.14f;
        [SerializeField] private int centralNoteEvery = 8;

        private sealed class RuntimeNote
        {
            public Direction8 direction;
            public float hitTime;
            public bool central;
            public DirectionNoteView view;
            public DirectionNoteState state;
        }

        private readonly List<RuntimeNote> activeNotes = new List<RuntimeNote>();
        private readonly List<RectTransform> laneLines = new List<RectTransform>();
        private IMotionGestureSource controller;
        private RectTransform lane;
        private Camera playerCamera;
        private Sprite solidSprite;
        private Font font;
        private RectTransform wandCursor;
        private float nextHitTime;
        private int noteCount;
        private Direction8 previousDirection;
        private long lastCastSequence = -1;
        private bool configured;

        public void Configure(IMotionGestureSource source, RectTransform laneRoot, Sprite sprite, Font textFont, Camera camera)
        {
            controller = source;
            lane = laneRoot;
            solidSprite = sprite;
            font = textFont;
            playerCamera = camera;
            nextHitTime = Time.unscaledTime + travelSeconds;
            configured = true;
            CreateJudgeRing();
            CreateWandCursor();
        }

        private void Update()
        {
            if (!configured || lane == null || playerCamera == null) return;
            var now = Time.unscaledTime;
            while (nextHitTime - travelSeconds <= now)
            {
                SpawnNote(nextHitTime, ++noteCount % Mathf.Max(1, centralNoteEvery) == 0);
                nextHitTime += Mathf.Max(0.25f, noteInterval);
            }

            if (controller.LatestCastSequence != lastCastSequence)
            {
                lastCastSequence = controller.LatestCastSequence;
                if (lastCastSequence >= 0) JudgeCast(now);
            }

            var panelSize = lane.rect.size;
            UpdateJudgeVisuals(panelSize);
            UpdateWandCursor(panelSize);
            for (var i = activeNotes.Count - 1; i >= 0; i--)
            {
                var note = activeNotes[i];
                var progress = (now - (note.hitTime - travelSeconds)) / travelSeconds;
                if (note.central) note.view.SetCentralProgress(progress, 0.30f, 0f, panelSize);
                else note.view.SetRadialProgress(note.direction, progress, spawnRadius, judgeRadius, panelSize);
                if (note.state == DirectionNoteState.Pending && !note.central && Mathf.Abs(now - note.hitTime) <= judgementWindow && IsWandNearDirection(note.direction))
                    SetState(note, DirectionNoteState.Success);
                if (note.state == DirectionNoteState.Pending && now > note.hitTime + judgementWindow)
                    SetState(note, DirectionNoteState.Failed);
                if (now > note.hitTime + judgementWindow + 0.32f)
                {
                    Destroy(note.view.gameObject);
                    activeNotes.RemoveAt(i);
                }
            }
        }

        private void SpawnNote(float hitTime, bool central)
        {
            var direction = (Direction8)Random.Range(0, 8);
            if (direction == previousDirection) direction = (Direction8)(((int)direction + Random.Range(1, 8)) % 8);
            previousDirection = direction;
            var noteObject = new GameObject($"{name} {(central ? "Central Cast" : direction.ToString())} Note", typeof(RectTransform));
            noteObject.transform.SetParent(lane, false);
            var view = noteObject.AddComponent<DirectionNoteView>();
            view.Configure(direction, font, central, playerCamera);
            activeNotes.Add(new RuntimeNote { direction = direction, hitTime = hitTime, central = central, view = view, state = DirectionNoteState.Pending });
        }

        private void JudgeCast(float now)
        {
            RuntimeNote candidate = null;
            var closest = float.MaxValue;
            foreach (var note in activeNotes)
            {
                if (!note.central || note.state != DirectionNoteState.Pending) continue;
                var distance = Mathf.Abs(now - note.hitTime);
                if (distance <= judgementWindow && distance < closest)
                {
                    candidate = note;
                    closest = distance;
                }
            }
            if (candidate == null) return;
            SetState(candidate, IsWandNearCenter() ? DirectionNoteState.Success : DirectionNoteState.Failed);
        }

        private bool IsWandNearCenter()
        {
            var point = playerCamera.WorldToViewportPoint(controller.WandTipWorldPosition);
            return point.z > 0f && Vector2.Distance(new Vector2(point.x, point.y), new Vector2(0.5f, 0.5f)) <= centralJudgeTolerance;
        }

        private bool IsWandNearDirection(Direction8 direction)
        {
            var point = playerCamera.WorldToViewportPoint(controller.WandTipWorldPosition);
            if (point.z <= 0f) return false;
            var edge = Direction8Utility.ToEdgeVector(direction);
            var target = new Vector2(0.5f, 0.5f) + edge * judgeRadius;
            var delta = new Vector2(point.x, point.y) - target;
            return delta.magnitude <= directionJudgeTolerance;
        }

        private static void SetState(RuntimeNote note, DirectionNoteState state)
        {
            note.state = state;
            note.view.SetState(state);
        }

        private void CreateJudgeRing()
        {
            for (var i = 0; i < 8; i++)
            {
                var lineObject = new GameObject($"Direction Lane {i}", typeof(RectTransform));
                lineObject.transform.SetParent(lane, false);
                var line = lineObject.GetComponent<RectTransform>();
                line.anchorMin = new Vector2(0.5f, 0.5f);
                line.anchorMax = new Vector2(0.5f, 0.5f);
                var lineImage = lineObject.AddComponent<Image>();
                lineImage.sprite = solidSprite;
                lineImage.color = new Color(0.65f, 0.78f, 1f, 0.18f);
                laneLines.Add(line);
            }
            var ringObject = new GameObject("Central Cast Judge Ring", typeof(RectTransform));
            ringObject.transform.SetParent(lane, false);
            var ring = ringObject.GetComponent<RectTransform>();
            ring.anchorMin = new Vector2(0.5f - 0.095f, 0.5f - 0.095f);
            ring.anchorMax = new Vector2(0.5f + 0.095f, 0.5f + 0.095f);
            ring.offsetMin = Vector2.zero;
            ring.offsetMax = Vector2.zero;
            var image = ringObject.AddComponent<Image>();
            image.sprite = solidSprite;
            image.color = new Color(0.65f, 0.78f, 1f, 0.12f);
        }

        private void UpdateJudgeVisuals(Vector2 panelSize)
        {
            var lineLength = Mathf.Min(panelSize.x, panelSize.y) * judgeLineLength;
            for (var i = 0; i < laneLines.Count; i++)
            {
                var line = laneLines[i];
                var direction = Direction8Utility.ToEdgeVector((Direction8)i);
                line.sizeDelta = new Vector2(lineLength, 4f);
                line.anchoredPosition = new Vector2(direction.x * panelSize.x * judgeRadius, direction.y * panelSize.y * judgeRadius);
                // The lane is perpendicular to the note's radial approach.
                line.localRotation = Quaternion.Euler(0f, 0f, i * 45f + 90f);
            }
        }

        private void CreateWandCursor()
        {
            var cursorObject = new GameObject("Projected Wand Tip", typeof(RectTransform));
            cursorObject.transform.SetParent(lane, false);
            wandCursor = cursorObject.GetComponent<RectTransform>();
            wandCursor.anchorMin = new Vector2(0.5f, 0.5f);
            wandCursor.anchorMax = new Vector2(0.5f, 0.5f);
            wandCursor.sizeDelta = new Vector2(18f, 18f);
            var image = cursorObject.AddComponent<Image>();
            image.sprite = solidSprite;
            image.color = new Color(1f, 0.9f, 0.35f, 0.95f);
            cursorObject.transform.SetAsLastSibling();
        }

        private void UpdateWandCursor(Vector2 panelSize)
        {
            if (wandCursor == null) return;
            var point = playerCamera.WorldToViewportPoint(controller.WandTipWorldPosition);
            var visible = point.z > 0f && point.x >= -0.1f && point.x <= 1.1f && point.y >= -0.1f && point.y <= 1.1f;
            wandCursor.gameObject.SetActive(visible);
            if (!visible) return;
            wandCursor.anchoredPosition = new Vector2((point.x - 0.5f) * panelSize.x, (point.y - 0.5f) * panelSize.y);
        }
    }
}
