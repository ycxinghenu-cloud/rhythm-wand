using System;
using System.Collections.Generic;

namespace MusicGame.MotionDemo
{
    [Serializable]
    public sealed class RotationRate
    {
        public float alpha;
        public float beta;
        public float gamma;
    }

    [Serializable]
    public sealed class Acceleration
    {
        public float x;
        public float y;
        public float z;
        public bool available;
    }

    [Serializable]
    public sealed class PosePosition
    {
        public float x;
        public float y;
        public float z;
    }

    [Serializable]
    public sealed class PoseRotation
    {
        public float x;
        public float y;
        public float z;
        public float w = 1f;
    }

    [Serializable]
    public sealed class MotionPacket
    {
        public string type;
        public string roomId;
        public string playerId;
        public long seq;
        public long clientTimestamp;
        public long serverTimestamp;
        public string streamId;
        public int calibrationId;
        public double sampleTime;
        public int trackingRevision;
        public string notTrackingReason;
        public PosePosition rawCameraPosition;
        public PoseRotation rawCameraRotation;
        public PosePosition cameraDisplacement;
        public float phoneFps;
        public float cameraFps;
        public float sendFps;
        public long eventId;
        public bool connected;
        public string reason;
        public float alpha;
        public float beta;
        public float gamma;
        public float screenAngle;
        public RotationRate rotationRate;
        public Acceleration acceleration;
        public Acceleration accelerationIncludingGravity;
        // ARCore/AR Foundation relative pose. Position is metres in the
        // calibration frame; rotation is a relative quaternion.
        public PosePosition posePosition;
        public PoseRotation poseRotation;
        public string trackingState;
    }

    public sealed class PlayerMotionSample
    {
        public MotionPacket Packet;
        public bool Connected;
        public float LastReceivedRealtime;
        public long LastSequence;
        public int CalibrationRevision;
        public int CalibrationId = -1;
        public string StreamId;
        public int ReceivedInWindow;
        public float RateWindowStart;
        public float ReceiveHz;
        public readonly Queue<MotionPacket> CastEvents = new Queue<MotionPacket>();
    }
}
