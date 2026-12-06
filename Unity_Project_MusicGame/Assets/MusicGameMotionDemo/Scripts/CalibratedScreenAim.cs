using System;
using UnityEngine;

namespace MusicGame.MotionDemo
{
    [Serializable]
    public sealed class ScreenAimProfile
    {
        public Vector3 rightAxis = Vector3.back;
        public Vector3 upAxis = Vector3.left;
        public float leftDegrees = 50, rightDegrees = 50, upDegrees = 40, downDegrees = 40;
        public float horizontalSensitivity = .6f, verticalSensitivity = .6f;
        public bool calibrated;

        public bool IsValid => CalibratedScreenAim.Finite(rightAxis) && CalibratedScreenAim.Finite(upAxis) &&
            Mathf.Abs(rightAxis.magnitude - 1) < .01f && Mathf.Abs(upAxis.magnitude - 1) < .01f &&
            Mathf.Abs(Vector3.Dot(rightAxis, upAxis)) < .75f &&
            ValidRange(leftDegrees) && ValidRange(rightDegrees) && ValidRange(upDegrees) && ValidRange(downDegrees) &&
            float.IsFinite(horizontalSensitivity) && horizontalSensitivity >= .5f && horizontalSensitivity <= 1.6f &&
            float.IsFinite(verticalSensitivity) && verticalSensitivity >= .5f && verticalSensitivity <= 1.6f;
        private static bool ValidRange(float x) => float.IsFinite(x) && x >= 20 && x <= 110;
    }

    /// <summary>
    /// Absolute, calibrated orientation controls a bounded screen target. No IMU
    /// position integration and no normalization of the camera-facing wand's XY
    /// projection. Display tilt is independent of the aiming point.
    /// </summary>
    public static class CalibratedScreenAim
    {
        public static readonly Vector2 Center = new Vector2(.5f, .5f);
        public static readonly Vector2 Reach = new Vector2(.36f, .28f);
        public static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        // AI辅助：队友以模型的中立锚点为起点，按锚点两侧各自剩余的视口范围映射校准偏移。
        public static Vector2 MapAroundAnchor(Vector2 normalizedOffset, Vector2 anchor)
        {
            return new Vector2(
                MapAxis(normalizedOffset.x, anchor.x),
                MapAxis(normalizedOffset.y, anchor.y));
        }

        private static float MapAxis(float offset, float anchor)
        {
            offset = Mathf.Clamp(offset, -1f, 1f);
            anchor = Mathf.Clamp01(anchor);
            return offset < 0f
                ? anchor * (1f + offset)
                : anchor + (1f - anchor) * offset;
        }

        public static bool TryRotationVector(Quaternion q, out Vector3 degrees)
        {
            degrees = Vector3.zero;
            if (!float.IsFinite(q.x) || !float.IsFinite(q.y) || !float.IsFinite(q.z) || !float.IsFinite(q.w)) return false;
            float norm = Mathf.Sqrt(q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w);
            if (norm < .0001f) return false;
            q = new Quaternion(q.x/norm, q.y/norm, q.z/norm, q.w/norm);
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var v = new Vector3(q.x, q.y, q.z);
            float s = v.magnitude;
            if (s < .00001f) return true;
            float angle = 2*Mathf.Atan2(s, q.w)*Mathf.Rad2Deg;
            // Outside the comfortable hemisphere, retain the previous target.
            // This avoids the +/-180-degree log branch; return is smoothed by the host.
            if (angle > 135) return false;
            degrees = v*(angle/s);
            return true;
        }

        private static Vector2 Components(Vector3 v, Vector3 horizontal, Vector3 vertical)
        {
            float c = Vector3.Dot(horizontal, vertical), d = 1-c*c;
            float x = Vector3.Dot(v, horizontal), y = Vector3.Dot(v, vertical);
            return new Vector2((x-c*y)/d, (y-c*x)/d);
        }

        public static bool TryCalibrate(Quaternion left, Quaternion right, Quaternion up, Quaternion down,
            out ScreenAimProfile profile, out string error)
        {
            profile = null;
            error = "动作幅度过大，请保持自然握姿重新校准。";
            if (!TryRotationVector(left, out var l) || !TryRotationVector(right, out var r) ||
                !TryRotationVector(up, out var u) || !TryRotationVector(down, out var d)) return false;
            var h = (r-l).normalized; var v = (u-d).normalized;
            error = "左右与上下动作太接近，请分别做左右挥动和上抬、下压。";
            if (h.sqrMagnitude < .9f || v.sqrMagnitude < .9f || Mathf.Abs(Vector3.Dot(h,v)) >= .75f) return false;
            var p = new ScreenAimProfile {rightAxis=h, upAxis=v, calibrated=true,
                leftDegrees=-Components(l,h,v).x, rightDegrees=Components(r,h,v).x,
                upDegrees=Components(u,h,v).y, downDegrees=-Components(d,h,v).y};
            error = "每个方向请从中立位置挥动约 20～100°，停稳；上下、左右应在中立姿态的两侧。";
            if (!p.IsValid) return false;
            profile=p;error="";return true;
        }

        private static float Response(float value, float negativeRange, float positiveRange, float sensitivity)
        {
            // A small dead zone and gentle central curve prevent small movements
            // from using the entire screen. Sensitivity is independent per axis.
            float a = Mathf.Max(0, Mathf.Abs(value)-2);
            float range = (value < 0 ? negativeRange : positiveRange)-2;
            return Mathf.Sign(value)*Mathf.Pow(Mathf.Clamp01(a*sensitivity/range), 1.15f);
        }

        public static bool TryEvaluate(Quaternion relative, ScreenAimProfile profile,
            out Vector2 point, out Quaternion displayRotation)
        {
            point=Center;displayRotation=Quaternion.identity;
            if (profile == null || !profile.IsValid || !TryRotationVector(relative,out var v)) return false;
            var angles=Components(v,profile.rightAxis,profile.upAxis);
            float h=Response(angles.x,profile.leftDegrees,profile.rightDegrees,profile.horizontalSensitivity);
            float u=Response(angles.y,profile.downDegrees,profile.upDegrees,profile.verticalSensitivity);
            point=Center+Vector2.Scale(new Vector2(h,u),Reach);
            // Small outward tilt is a visual cue only. The visible tip is anchored
            // to point at a fixed depth by GripForTip, so it cannot lose height.
            var residual=v-profile.rightAxis*angles.x-profile.upAxis*angles.y;
            float twist=Mathf.Clamp(Vector3.Dot(residual,Vector3.Cross(profile.rightAxis,profile.upAxis).normalized),-25,25);
            displayRotation=Quaternion.AngleAxis(-u*12,Vector3.right)*
                Quaternion.AngleAxis(-h*38,Vector3.forward)*Quaternion.AngleAxis(twist,Vector3.up);
            return true;
        }

        public static Vector3 GripForTip(Camera camera, Vector2 point, float depth, Quaternion worldRotation, float length)
        {
            return GripForTip(camera, point, depth, worldRotation, Vector3.up * length);
        }

        public static Vector3 GripForTip(Camera camera, Vector2 point, float depth, Quaternion worldRotation,
            Vector3 localTipOffset)
        {
            return camera.ViewportToWorldPoint(new Vector3(point.x,point.y,depth)) - worldRotation*localTipOffset;
        }
    }
}
