using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    /// <summary>Headless regression checks. Does not save or overwrite the demo scene.</summary>
    public static class MotionDemoFirstPersonChecks
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void Run()
        {
            GameObject demo = null;
            try
            {
                demo = new GameObject("First Person Regression Check");
                var bootstrap = demo.AddComponent<MotionDemoBootstrap>();
                Invoke(bootstrap, "Start");
                var controllers = demo.GetComponentsInChildren<CylinderMotionController>();
                var cameras = demo.GetComponentsInChildren<Camera>();
                Require(controllers.Length == 2 && cameras.Length == 2, "Two independent players and cameras");
                Require(cameras[0].rect == new Rect(0f, 0f, 0.5f, 1f), "P1 left viewport");
                Require(cameras[1].rect == new Rect(0.5f, 0f, 0.5f, 1f), "P2 right viewport");
                for (var i = 0; i < 2; i++)
                {
                    Require(cameras[i].transform.localPosition == Vector3.zero, "Camera is the hemisphere origin");
                    Require((cameras[i].cullingMask & (1 << controllers[i].gameObject.layer)) != 0, "Own cylinder visible");
                    Require((cameras[i].cullingMask & (1 << controllers[1 - i].gameObject.layer)) == 0, "Other cylinder isolated");
                    var neutral = controllers[i].VirtualOriginPosition;
                    Require(neutral.y < 0f && neutral.z > 0f, "Neutral hand position below and ahead of eye");
                    foreach (var guide in controllers[i].transform.parent.GetComponents<SphereGuide>())
                    {
                        Invoke(guide, "Start");
                        foreach (var line in guide.GetComponentsInChildren<LineRenderer>())
                            Require((cameras[i].cullingMask & (1 << line.gameObject.layer)) != 0, "Guide layer inherited");
                    }
                }

                var moving = controllers[0];
                var radius = moving.VirtualOriginPosition.magnitude;
                var neutralPosition = moving.VirtualOriginPosition;
                var otherPosition = controllers[1].VirtualOriginPosition;
                var packet = new MotionPacket { type = "motion", roomId = "CHECK", playerId = "P1", acceleration = new Acceleration { available = true } };
                long sequence = 0;
                for (var frame = 0; frame < 60; frame++)
                    Step(moving, packet, ++sequence, new Vector3(3f, 0f, 0f));
                var horizontalTravel = Vector3.Distance(moving.VirtualOriginPosition, neutralPosition);
                Require(horizontalTravel > 0.5f, "Lateral swing has a visible travel range");
                Require(controllers[1].VirtualOriginPosition == otherPosition, "P1 movement does not move P2");
                for (var frame = 0; frame < 600; frame++)
                {
                    Step(moving, packet, ++sequence, new Vector3(Mathf.Sin(frame * 0.1f) * 18f, Mathf.Cos(frame * 0.15f) * 14f, 8f));
                    var position = moving.VirtualOriginPosition;
                    Require(Mathf.Abs(position.magnitude - radius) < 0.001f, "Origin stays on eye-centered sphere");
                    Require(position.z >= radius * 0.45f - 0.001f, "Origin remains safely in front of eye");
                }
                var positionAfterSwing = moving.VirtualOriginPosition;
                for (var frame = 0; frame < 1200; frame++)
                    Step(moving, packet, ++sequence, Vector3.zero);
                Require(Vector3.Distance(moving.VirtualOriginPosition, positionAfterSwing) < 0.08f, "Rest keeps its last position without auto-recentering");
                var receiver = demo.GetComponent<UdpReceiver>();
                Invoke(receiver, "Apply", packet);
                moving.Calibrate();
                Require(moving.VirtualVelocity == Vector3.zero && moving.VirtualDisplacement.magnitude < 0.001f, "Calibration resets position and velocity");
                Require(Quaternion.Angle(moving.transform.localRotation, Quaternion.identity) < 0.001f, "Calibration resets tilt");
                Debug.Log($"FIRST_PERSON_CHECKS_PASS: split-screen, isolated guides, view-safe sphere, translation direction, damping without recenter; lateral travel {horizontalTravel:F2}");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (demo != null) UnityEngine.Object.DestroyImmediate(demo);
            }
        }

        private static void Step(CylinderMotionController controller, MotionPacket packet, long sequence, Vector3 acceleration)
        {
            packet.seq = sequence;
            packet.clientTimestamp = 1000 + sequence * 16;
            packet.acceleration.x = acceleration.x;
            packet.acceleration.y = acceleration.y;
            packet.acceleration.z = -acceleration.z;
            Invoke(controller, "UpdateVirtualPosition", packet, Quaternion.identity, 0.016f);
        }

        private static void Invoke(object instance, string name, params object[] arguments)
        {
            var method = instance.GetType().GetMethod(name, PrivateInstance);
            if (method == null) throw new MissingMethodException(instance.GetType().FullName, name);
            method.Invoke(instance, arguments);
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException("First person check failed: " + description);
        }
    }
}
