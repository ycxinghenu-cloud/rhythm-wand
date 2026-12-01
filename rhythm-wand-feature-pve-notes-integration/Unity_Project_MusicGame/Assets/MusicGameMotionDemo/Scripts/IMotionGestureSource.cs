using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>Common motion data consumed by gesture and gameplay systems.</summary>
    public interface IMotionGestureSource
    {
        float Speed { get; }
        bool IsConnected { get; }
        Vector3 CurrentDirection { get; }
        Vector3 VirtualOriginPosition { get; }
        Vector3 VirtualDisplacement { get; }
        Vector3 VirtualVelocity { get; }
        Vector3 LatestLinearAcceleration { get; }
        Vector2 LatestPlanarAcceleration { get; }
        long LatestMotionSequence { get; }
        long LatestCastSequence { get; }
        Vector3 WandTipWorldPosition { get; }
        bool HasLinearAcceleration { get; }
        bool TryGetLatestPacket(out MotionPacket packet);
    }
}
