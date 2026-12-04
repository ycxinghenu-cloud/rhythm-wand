using System;
using System.Collections.Generic;

namespace MusicGame.MotionDemo
{
    [Serializable]
    public sealed class StabilizedOrientation
    {
        public float x, y, z, w;
        public int epoch;
        public bool tracking;
    }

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
    public sealed class MotionPacket
    {
        public string type;
        public int ackPort;
        public string roomId;
        public string playerId;
        public long seq;
        public long clientTimestamp;
        public long serverTimestamp;
        public string streamId;
        public int calibrationId;
        public double sampleTime;
        public long eventId;
        public float castAgeMs;
        public bool connected;
        public string reason;
        public float alpha;
        public float beta;
        public float gamma;
        public float screenAngle;
        public StabilizedOrientation stabilizedOrientation;
        public RotationRate rotationRate;
        public Acceleration acceleration;
        public Acceleration accelerationIncludingGravity;

    }

    public sealed class PlayerMotionSample
    {
        public MotionPacket Packet;
        public bool Connected;
        public float LastReceivedRealtime;
        public long LastSequence;
        public long LastCastId;
        public int CalibrationRevision;
        public int CalibrationId = -1;
        public string StreamId;
        public int ReceivedInWindow;
        public float RateWindowStart;
        public float ReceiveHz;
        public readonly Queue<MotionPacket> CastEvents = new Queue<MotionPacket>();
    }
}
