using UnityEngine;

namespace MusicGame.MotionDemo
{
    public enum Direction8
    {
        Right,
        UpRight,
        Up,
        UpLeft,
        Left,
        DownLeft,
        Down,
        DownRight
    }

    public static class Direction8Utility
    {
        public static Vector2 ToVector(Direction8 direction)
        {
            var angle = ((int)direction) * 45f * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>
        /// Returns a direction vector whose largest component is one. This is
        /// useful for placing the eight lanes against a rectangular screen:
        /// diagonal lanes then reach the same inset from both screen edges.
        /// </summary>
        public static Vector2 ToEdgeVector(Direction8 direction)
        {
            var vector = ToVector(direction);
            var component = Mathf.Max(Mathf.Abs(vector.x), Mathf.Abs(vector.y));
            return component > 0.0001f ? vector / component : Vector2.right;
        }

        public static string ToGlyph(Direction8 direction)
        {
            switch (direction)
            {
                case Direction8.Right: return "→";
                case Direction8.UpRight: return "↗";
                case Direction8.Up: return "↑";
                case Direction8.UpLeft: return "↖";
                case Direction8.Left: return "←";
                case Direction8.DownLeft: return "↙";
                case Direction8.Down: return "↓";
                default: return "↘";
            }
        }

        public static Direction8 Quantize(Vector2 vector)
        {
            if (vector.sqrMagnitude < 0.0001f) return Direction8.Right;
            var degrees = Mathf.Atan2(vector.y, vector.x) * Mathf.Rad2Deg;
            var sector = Mathf.RoundToInt(degrees / 45f);
            sector = (sector % 8 + 8) % 8;
            return (Direction8)sector;
        }
    }
}
