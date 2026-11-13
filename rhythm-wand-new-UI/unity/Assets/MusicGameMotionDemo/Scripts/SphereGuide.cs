using UnityEngine;

namespace MusicGame.MotionDemo
{
    public sealed class SphereGuide : MonoBehaviour
    {
        private float radius = 1.5f;
        private Color color = Color.cyan;

        private void Start()
        {
            CreateHorizonRing();
            CreateFrontHemisphereArc("Meridian XZ", Vector3.up);
            CreateFrontHemisphereArc("Meridian YZ", Vector3.right);
            // Rings ahead of the eye remain visible from inside the hemisphere and
            // provide depth cues that the old equator (on the camera plane) could not.
            CreateLatitudeRing("Near depth ring", 0.45f);
            CreateLatitudeRing("Middle depth ring", 0.7f);
            CreateLatitudeRing("Far depth ring", 0.9f);
        }

        public void Configure(float newRadius, Color newColor)
        {
            radius = newRadius;
            color = newColor;
        }

        private LineRenderer CreateLine(string lineName, int pointCount)
        {
            var lineObject = new GameObject(lineName);
            lineObject.transform.SetParent(transform, false);
            lineObject.layer = gameObject.layer;
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = pointCount;
            line.widthMultiplier = 0.012f;
            line.material = new Material(Shader.Find("Sprites/Default"));
            line.startColor = new Color(color.r, color.g, color.b, 0.42f);
            line.endColor = line.startColor;
            return line;
        }

        private void CreateHorizonRing()
        {
            var line = CreateLine("Hemisphere Horizon", 65);
            line.loop = true;
            for (var i = 0; i < line.positionCount; i++)
            {
                var radians = i / 64f * Mathf.PI * 2f;
                line.SetPosition(i, radius * new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f));
            }
        }

        private void CreateFrontHemisphereArc(string arcName, Vector3 planeNormal)
        {
            var line = CreateLine(arcName, 33);
            var horizontal = Vector3.Cross(planeNormal, Vector3.forward).normalized;
            for (var i = 0; i < line.positionCount; i++)
            {
                var radians = i / 32f * Mathf.PI;
                line.SetPosition(i, radius * (Mathf.Cos(radians) * horizontal + Mathf.Sin(radians) * Vector3.forward));
            }
        }

        private void CreateLatitudeRing(string ringName, float depthRatio)
        {
            var line = CreateLine(ringName, 65);
            var depth = radius * depthRatio;
            var ringRadius = Mathf.Sqrt(radius * radius - depth * depth);
            for (var i = 0; i < line.positionCount; i++)
            {
                var radians = i / 64f * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(ringRadius * Mathf.Cos(radians), ringRadius * Mathf.Sin(radians), depth));
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = color;
            Gizmos.DrawWireSphere(transform.position, radius);
        }
    }
}
