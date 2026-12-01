using UnityEngine;

namespace MusicGame.MotionDemo
{
    public struct MotionGesture
    {
        public Direction8 direction;
        public Vector2 vector;
        public float strength;
        public float timestamp;
    }

    /// <summary>Detects one deliberate planar motion impulse without integrating position.</summary>
    public sealed class MotionGestureDetector
    {
        private readonly float minimumFilteredStrength;
        private readonly float minimumImpulse;
        private readonly float releaseStrength;
        private readonly float filterSharpness;
        private readonly float impulseDecay;
        private long lastSequence = -1;
        private Vector2 filteredMotion;
        private Vector2 impulse;
        private bool armed = true;
        private float lastEventTime = -100f;

        public MotionGestureDetector(float minimumFilteredStrength = 0.75f, float minimumImpulse = 0.08f, float releaseStrength = 0.22f)
        {
            this.minimumFilteredStrength = minimumFilteredStrength;
            this.minimumImpulse = minimumImpulse;
            this.releaseStrength = releaseStrength;
            filterSharpness = 24f;
            impulseDecay = 8f;
        }

        public bool TryRead(IMotionGestureSource controller, float now, float deltaTime, out MotionGesture gesture)
        {
            gesture = default;
            if (controller == null || controller.LatestMotionSequence == lastSequence) return false;
            lastSequence = controller.LatestMotionSequence;
            deltaTime = Mathf.Clamp(deltaTime, 0.005f, 0.08f);

            var sample = controller.LatestPlanarAcceleration;
            var filterBlend = 1f - Mathf.Exp(-filterSharpness * deltaTime);
            filteredMotion = Vector2.Lerp(filteredMotion, sample, filterBlend);
            impulse *= Mathf.Exp(-impulseDecay * deltaTime);
            if (sample.sqrMagnitude > 0.0001f) impulse += sample * deltaTime;

            if (filteredMotion.magnitude <= releaseStrength && impulse.magnitude <= minimumImpulse * 0.25f)
                armed = true;
            if (!armed || now - lastEventTime < 0.12f) return false;
            if (filteredMotion.magnitude < minimumFilteredStrength || impulse.magnitude < minimumImpulse) return false;

            var directionVector = filteredMotion.sqrMagnitude >= impulse.sqrMagnitude
                ? filteredMotion
                : impulse;
            gesture = new MotionGesture
            {
                direction = Direction8Utility.Quantize(directionVector),
                vector = directionVector,
                strength = Mathf.Max(filteredMotion.magnitude, impulse.magnitude * 6f),
                timestamp = now
            };
            lastEventTime = now;
            armed = false;
            impulse = Vector2.zero;
            return true;
        }
    }
}
