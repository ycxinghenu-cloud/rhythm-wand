using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>Bounded jitter smoothing of browser orientation; no gyro integration or automatic origin changes.</summary>
    public sealed class StableBrowserRotation
    {
        public const float MaximumLagDegrees=.75f;
        private string stream;
        private int calibration=-1;
        private long sequence=-1;
        private double sampleTime=-1;
        private Quaternion origin=Quaternion.identity;
        public Quaternion Rotation { get; private set; }=Quaternion.identity;
        public bool Tracking { get; private set; }

        public void Reset()
        {
            stream=null;calibration=-1;sequence=-1;sampleTime=-1;
            Rotation=origin=Quaternion.identity;Tracking=false;
        }
        public void Recenter(MotionPacket p,bool enabled) {Reset();Sample(p,enabled);}
        public void Sample(MotionPacket p,bool enabled)
        {
            if(!BrowserPoseMapper.IsValid(p))return;
            bool newOrigin=stream!=p.streamId||calibration!=p.calibrationId||sequence<0;
            if(!newOrigin&&(p.seq<=sequence||p.sampleTime<=sampleTime))return;
            var raw=BrowserPoseMapper.ToUnity(p.alpha,p.beta,p.gamma);
            if(newOrigin)origin=raw;
            var relative=(Quaternion.Inverse(origin)*raw).normalized;
            float dt=(float)(p.sampleTime-sampleTime);
            if(!enabled||newOrigin||dt>.12f)Rotation=relative;
            else {
                var smoothed=Quaternion.Slerp(Rotation,relative,1-Mathf.Exp(-40*dt));
                float lag=Quaternion.Angle(smoothed,relative);
                Rotation=lag>MaximumLagDegrees
                    ?Quaternion.Slerp(relative,smoothed,MaximumLagDegrees/lag):smoothed;
            }
            // Ignore old phone pages' independently integrated orientation.
            Tracking=enabled;stream=p.streamId;calibration=p.calibrationId;
            sequence=p.seq;sampleTime=p.sampleTime;
        }
    }
}
