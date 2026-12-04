using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>Bounded virtual translation from browser IMU; not measured physical distance.</summary>
    public sealed class BrowserPoseMapper
    {
        public Vector3 Offset { get; private set; }
        public Vector3 Velocity { get; private set; }
        public Quaternion Rotation { get; private set; } = Quaternion.identity;
        public bool HasAcceleration { get; private set; }
        public float Strength = 1f;
        public readonly Vector3 Limits = new Vector3(.65f, .65f, .45f);
        private string stream;
        private long sequence = -1;
        private int calibration = -1;
        private double sampleTime = -1;
        private Quaternion origin, previousRotation;
        private Vector3 acceleration, filteredAcceleration, bias, angularDrive;
        private float age = 100f, stationaryTime;
        private bool needsOrigin = true;
        // Match rhythm-wand's original calibrated grip and device-relative controls.
        public static Quaternion NeutralWandRotation => Quaternion.identity;

        public static Quaternion ToUnity(float alpha, float beta, float gamma) =>
            Quaternion.AngleAxis(alpha, Vector3.forward) *
            Quaternion.AngleAxis(-beta, Vector3.right) * Quaternion.AngleAxis(-gamma, Vector3.up);

        public static bool IsValid(MotionPacket p) => p != null &&
            !string.IsNullOrEmpty(p.streamId) && p.seq >= 0 && p.calibrationId >= 0 &&
            float.IsFinite(p.alpha) && float.IsFinite(p.beta) && float.IsFinite(p.gamma) &&
            Mathf.Abs(p.alpha)<=360 && Mathf.Abs(p.beta)<=360 && Mathf.Abs(p.gamma)<=360 &&
            !double.IsNaN(p.sampleTime) && !double.IsInfinity(p.sampleTime) && p.sampleTime>=0 &&
            (p.acceleration == null || !p.acceleration.available ||
             (float.IsFinite(p.acceleration.x) && float.IsFinite(p.acceleration.y) && float.IsFinite(p.acceleration.z) &&
              Mathf.Abs(p.acceleration.x)<=100 && Mathf.Abs(p.acceleration.y)<=100 && Mathf.Abs(p.acceleration.z)<=100));

        public void Reset()
        {
            stream=null; sequence=-1; calibration=-1; sampleTime=-1; needsOrigin=true;
            Rotation=Quaternion.identity; ClearMovement();
        }
        private void ClearMovement()
        {
            Offset=Velocity=acceleration=filteredAcceleration=bias=angularDrive=Vector3.zero;
            stationaryTime=0; age=100; HasAcceleration=false;
        }
        public void Recenter(MotionPacket p)
        {
            Reset();
            if (IsValid(p)) Sample(p);
        }
        private void ClearImpulse()
        {
            // A brief delivery/frame gap must not teleport the hand to its origin.
            Velocity=acceleration=filteredAcceleration=angularDrive=Vector3.zero;
            stationaryTime=0; HasAcceleration=false;
        }

        public void Sample(MotionPacket p)
        {
            if (!IsValid(p)) return;
            if (stream != p.streamId) { Reset(); stream=p.streamId; }
            if (p.seq<=sequence) return;
            var raw=ToUnity(p.alpha,p.beta,p.gamma);
            var interval=(float)(p.sampleTime-sampleTime);
            if (!needsOrigin && calibration==p.calibrationId && interval<=0) return;
            bool continuous=age<.25f && interval>=.004f && interval<.25f && sequence>=0;
            bool recentered=needsOrigin || calibration!=p.calibrationId;
            if (needsOrigin || calibration!=p.calibrationId)
            {
                origin=raw; needsOrigin=false; calibration=p.calibrationId;
                ClearMovement(); continuous=false;
            }
            // Keep the visible offset across short gaps, discarding stale forcing.
            if (!continuous)
            {
                if (recentered || interval>2 || age>2) ClearMovement();
                else ClearImpulse();
            }
            Rotation=Quaternion.Inverse(origin)*raw;
            HasAcceleration=p.acceleration!=null && p.acceleration.available;
            var rotationStep=continuous?Quaternion.Angle(previousRotation,Rotation):0;
            var a=HasAcceleration && continuous
                ? Rotation*new Vector3(p.acceleration.x,p.acceleration.y,-p.acceleration.z)
                : Vector3.zero;
            a=Vector3.ClampMagnitude(a,18);
            // Learn only tiny, persistent sensor bias while still; never learn a swing as zero.
            if (continuous && HasAcceleration && rotationStep<.4f && a.magnitude<.25f)
            {
                stationaryTime+=interval;
                if (stationaryTime>.7f) bias=Vector3.Lerp(bias,a,1-Mathf.Exp(-interval));
            }
            else stationaryTime=0;
            acceleration=a-bias;
            const float deadZone=.18f;
            float magnitude=acceleration.magnitude;
            acceleration=magnitude>deadZone ? acceleration*((magnitude-deadZone)/magnitude) : Vector3.zero;
            angularDrive=Vector3.zero;
            // No tilt-to-position coupling when real gravity-free acceleration is available.
            // On a device with no linear acceleration, keep a modest virtual swing fallback.
            if (continuous && !HasAcceleration && rotationStep<90)
                angularDrive=Vector3.ClampMagnitude((Rotation*Vector3.up-previousRotation*Vector3.up)/interval,5);
            previousRotation=Rotation; sequence=p.seq; sampleTime=p.sampleTime; age=0;
        }

        public void Step(float dt, bool tracking)
        {
            if (!float.IsFinite(dt) || dt<=0) return;
            if (dt>.25f)
            {
                if (dt>2) ClearMovement();
                else { ClearImpulse(); age+=dt; }
                return;
            }
            if (!tracking) { acceleration=angularDrive=Vector3.zero; HasAcceleration=false; }
            int steps=Mathf.CeilToInt(dt*120);
            float h=dt/steps;
            for (int i=0;i<steps;i++)
            {
                age+=h;
                if (age>.12f) acceleration=Vector3.zero;
                filteredAcceleration=Vector3.Lerp(filteredAcceleration,acceleration,1-Mathf.Exp(-30*h));
                angularDrive*=Mathf.Exp(-18*h);
                // Restore the original vertical gain so repeated lifts do not
                // amplify sensor errors; retain the existing bounds and return.
                var force=Mathf.Clamp(Strength,0,2)*(Vector3.Scale(filteredAcceleration,new Vector3(4,5.6f,4))+angularDrive*8);
                // Near-critical damping avoids the reverse bounce of an underdamped spring.
                Velocity+=(force-24*Offset-10*Velocity)*h;
                Offset+=Velocity*h;
                var unit=new Vector3(Offset.x/Limits.x,Offset.y/Limits.y,Offset.z/Limits.z);
                if (unit.sqrMagnitude>1) { Offset=Vector3.Scale(unit.normalized,Limits); Velocity=Vector3.zero; }
            }
        }

    }
}
