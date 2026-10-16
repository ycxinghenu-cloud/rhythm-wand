using System;
using UnityEngine;

// A bounded virtual hand, not an estimate of the phone's real-world position.
// Input drives a damped spring; no persistent acceleration/position integration.
[Serializable]
public class WandMotion
{
    [Range(0, 2)] public float sensitivity = 1;
    [Min(0)] public float accelerationGain = 4;
    public Vector3 axisGain = new Vector3(1, 2, 1);
    [Min(0)] public float rotationGain = 12;
    [Min(0)] public float accelerationDeadZone = .10f;
    public Vector3 limits = new Vector3(.75f, .75f, .65f);
    [Min(1)] public float spring = 24;
    [Min(1)] public float damping = 10;
    public Vector3 Offset { get; private set; }
    public Vector3 Velocity { get; private set; }
    public bool IsSwinging => gestureAge < .12f;
    Vector3 acceleration, angularDrive, filteredAcceleration;
    Quaternion previousRotation;
    bool hasPrevious;
    bool useAcceleration;
    float sampleAge = 100, gestureAge = 100;

    public void Reset()
    {
        Offset = Velocity = acceleration = angularDrive = filteredAcceleration = Vector3.zero;
        hasPrevious = false;
        useAcceleration = false;
        sampleAge = gestureAge = 100;
    }

    // Device axes: X screen right, Y phone top, Z toward the user.
    // Same Z reflection and calibrated frame as PhoneGyroDemo.ToUnity.
    public static Vector3 ToGameAcceleration(Quaternion relative, Vector3 deviceAcceleration) =>
        relative * new Vector3(deviceAcceleration.x, deviceAcceleration.y, -deviceAcceleration.z);

    public void Sample(Quaternion relative, Vector3 deviceAcceleration, bool hasAcceleration, float dt)
    {
        bool continuous = hasPrevious && sampleAge < .25f && dt >= .004f && dt < .25f;
        useAcceleration = hasAcceleration;
        // Ignore the first sample after calibration/resume. A resting pose must not be a slash.
        acceleration = continuous && hasAcceleration
            ? Vector3.ClampMagnitude(ToGameAcceleration(relative, deviceAcceleration), 18) : Vector3.zero;
        float magnitude = acceleration.magnitude;
        acceleration = magnitude > accelerationDeadZone
            ? acceleration * ((magnitude - accelerationDeadZone) / magnitude) : Vector3.zero;
        angularDrive = Vector3.zero;
        if (continuous && Quaternion.Angle(previousRotation, relative) < 100) {
            // Moving the blade direction adds a small virtual arm swing. Twisting around
            // the blade's long axis changes orientation without jerking the handle sideways.
            angularDrive = Vector3.ClampMagnitude((relative * Vector3.up - previousRotation * Vector3.up) / dt, 8);
            if (angularDrive.magnitude < .25f) angularDrive = Vector3.zero;
        }
        if (continuous && (acceleration.magnitude > .9f || angularDrive.magnitude > .3f)) gestureAge = 0;
        previousRotation = relative;
        hasPrevious = true;
        sampleAge = 0;
    }

    public Vector3 Step(float dt, bool tracking)
    {
        if (!float.IsFinite(dt) || dt <= 0) return Offset;
        if (dt > .25f) { Reset(); return Offset; }
        if (!tracking) {
            acceleration = angularDrive = Vector3.zero;
            gestureAge = 100;
            hasPrevious = false;
        }
        int steps = Mathf.CeilToInt(dt * 120);
        float h = dt / steps;
        for (int i = 0; i < steps; i++) {
            sampleAge += h;
            gestureAge += h;
            if (sampleAge > .12f) acceleration = Vector3.zero;
            filteredAcceleration = Vector3.Lerp(filteredAcceleration, acceleration, 1 - Mathf.Exp(-25 * h));
            angularDrive *= Mathf.Exp(-18 * h);
            // With motion data, let translation lead. Large orientation-driven offsets
            // otherwise pull the handle down whenever the user merely tilts the phone.
            float rotationWeight = useAcceleration ? .12f : 1;
            var force = sensitivity * (Vector3.Scale(filteredAcceleration,axisGain) * accelerationGain + angularDrive * rotationGain * rotationWeight);
            Velocity += (force - spring * Offset - damping * Velocity) * h;
            Offset += Velocity * h;
            var extent = new Vector3(Mathf.Max(.01f, limits.x), Mathf.Max(.01f, limits.y), Mathf.Max(.01f, limits.z));
            var unit = new Vector3(Offset.x / extent.x, Offset.y / extent.y, Offset.z / extent.z);
            if (unit.sqrMagnitude > 1) {
                Offset = Vector3.Scale(unit.normalized, extent);
                Velocity = Vector3.zero;
            }
        }
        return Offset;
    }
}
