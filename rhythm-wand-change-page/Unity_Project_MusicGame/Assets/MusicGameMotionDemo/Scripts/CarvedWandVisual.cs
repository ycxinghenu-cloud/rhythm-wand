using System;
using System.Collections.Generic;
using UnityEngine;

namespace MusicGame.MotionDemo
{
    /// <summary>Hand-carved wood geometry only; never changes input, pivot or tip mapping.</summary>
    public sealed class CarvedWandVisual : MonoBehaviour
    {
        private readonly List<Mesh> meshes = new List<Mesh>();
        private Material wood;
        private float length, radius;
        private int renderLayer;

        public static CarvedWandVisual Create(Transform parent, string label, float length, float radius, int layer)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            var model = go.AddComponent<CarvedWandVisual>();
            model.length = length; model.radius = radius; model.renderLayer = layer;
            model.Build();
            return model;
        }

        private void Build()
        {
            var shader = Resources.Load<Shader>("RhythmWandCarvedWood");
            if (shader == null) throw new InvalidOperationException("Missing RhythmWandCarvedWood shader.");
            wood = new Material(shader) { name = "Carved walnut wood" };
            var grip = new Color(.37f, .18f, .075f);
            var shaft = new Color(.53f, .30f, .13f);
            var ridge = new Color(.45f, .245f, .10f);

            // Rounded heel, irregular grip and a small wooden shoulder, without a sword guard.
            Surface("Knotted wooden grip", 40, 32,
                t => new Vector3(.002f * Mathf.Sin(t * Mathf.PI), length * .245f * t, 0),
                (t, a) => radius * GripRadius(t) * (1 + .035f * Mathf.Sin(a * 5 + t * 12)),
                t => Color.Lerp(grip * .82f, grip, Mathf.Sin(t * Mathf.PI)));
            Surface("Tapered wooden shaft", 64, 32,
                t => ShaftCenter(t),
                (t, a) => radius * Mathf.Lerp(.46f, .075f, Mathf.Pow(t, .8f)) * (1 + .025f * Mathf.Sin(a * 5 + t * 19)),
                t => Color.Lerp(shaft, shaft * .84f, t));
            Surface("Carved shoulder", 12, 32,
                t => Vector3.up * length * (.215f + .055f * t),
                (t, a) => radius * (.46f + .20f * Mathf.Sin(t * Mathf.PI)), t => ridge);
            Collar("Grip end bead", .213f, .012f, .67f, grip * .75f);
            Collar("Upper carved bead", .264f, .007f, .48f, ridge);

            // Two low, organic root carvings wrap around the grip as real 3D relief.
            for (int strand = 0; strand < 2; strand++)
            {
                int index = strand;
                Curve("Root relief " + index, 96, 8, t =>
                {
                    float h = .03f + t * .17f, u = h / .245f;
                    float a = t * Mathf.PI * 5 + index * Mathf.PI + .2f * Mathf.Sin(t * 13);
                    float r = radius * (GripRadius(u) + .012f);
                    return new Vector3(.002f * Mathf.Sin(u * Mathf.PI) + Mathf.Cos(a) * r, length * h, Mathf.Sin(a) * r);
                }, t => radius * (.018f + .04f * Mathf.Sin(Mathf.PI * t)), index == 0 ? ridge : grip * .82f);
            }
        }

        private Vector3 ShaftCenter(float t) => new Vector3(
            .0025f * Mathf.Sin(t * Mathf.PI), length * (.235f + .765f * t),
            .0015f * Mathf.Sin(t * Mathf.PI * 2));

        private static float GripRadius(float t)
        {
            if (t < .07f) return Mathf.Lerp(.44f, .77f, Mathf.Sin(t / .07f * Mathf.PI * .5f));
            return .56f + .34f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * Mathf.PI)), .8f)
                + .035f * Mathf.Sin(t * 24) * Mathf.Sin(t * Mathf.PI);
        }

        private void Collar(string label, float y, float height, float r, Color color)
        {
            Surface(label, 8, 32, t => Vector3.up * length * (y + height * t),
                (t, a) => radius * (r + .04f * Mathf.Sin(t * Mathf.PI)), t => color);
        }

        private void Surface(string label, int rows, int sides, Func<float, Vector3> center,
            Func<float, float, float> width, Func<float, Color> color)
        {
            var vertices = new List<Vector3>(); var uv = new List<Vector2>();
            var colors = new List<Color>(); var triangles = new List<int>();
            for (int i = 0; i <= rows; i++)
            {
                float t = i / (float)rows;
                for (int j = 0; j <= sides; j++)
                {
                    float u = j / (float)sides, a = u * Mathf.PI * 2;
                    vertices.Add(center(t) + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * width(t, a));
                    uv.Add(new Vector2(u, center(t).y / length)); colors.Add(color(t));
                }
            }
            Stitch(triangles, rows, sides);
            Cap(vertices, uv, colors, triangles, 0, sides, center(0), color(0), false);
            Cap(vertices, uv, colors, triangles, rows * (sides + 1), sides, center(1), color(1), true);
            AddMesh(label, vertices, uv, colors, triangles);
        }

        private void Curve(string label, int rows, int sides, Func<float, Vector3> point,
            Func<float, float> width, Color color)
        {
            var vertices = new List<Vector3>(); var uv = new List<Vector2>();
            var colors = new List<Color>(); var triangles = new List<int>();
            for (int i = 0; i <= rows; i++)
            {
                float t = i / (float)rows;
                var p = point(t);
                var tangent = (point(Mathf.Min(1, t + .001f)) - point(Mathf.Max(0, t - .001f))).normalized;
                var normal = Vector3.Cross(tangent, Vector3.forward).normalized;
                var across = Vector3.Cross(normal, tangent).normalized;
                for (int j = 0; j <= sides; j++)
                {
                    float u = j / (float)sides, a = u * Mathf.PI * 2;
                    vertices.Add(p + (normal * Mathf.Cos(a) + across * Mathf.Sin(a)) * width(t));
                    uv.Add(new Vector2(u, p.y / length)); colors.Add(color);
                }
            }
            Stitch(triangles, rows, sides);
            AddMesh(label, vertices, uv, colors, triangles);
        }

        private static void Stitch(List<int> triangles, int rows, int sides)
        {
            for (int i = 0; i < rows; i++) for (int j = 0; j < sides; j++)
            {
                int a = i * (sides + 1) + j, b = a + sides + 1;
                triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
            }
        }
        private static void Cap(List<Vector3> vertices, List<Vector2> uv, List<Color> colors, List<int> triangles,
            int edge, int sides, Vector3 center, Color color, bool top)
        {
            int index = vertices.Count; vertices.Add(center); uv.Add(new Vector2(.5f, 0)); colors.Add(color);
            for (int j = 0; j < sides; j++)
            {
                triangles.Add(index); triangles.Add(edge + j + (top ? 1 : 0)); triangles.Add(edge + j + (top ? 0 : 1));
            }
        }
        private void AddMesh(string label, List<Vector3> vertices, List<Vector2> uv, List<Color> colors, List<int> triangles)
        {
            var mesh = new Mesh { name = label };
            // Colors above are authored in sRGB; this project renders in linear space.
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                for (int i = 0; i < colors.Count; i++) colors[i] = colors[i].linear;
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); meshes.Add(mesh);
            var part = new GameObject(label); part.layer = renderLayer; part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = wood;
        }
        private void OnDestroy()
        {
            foreach (var mesh in meshes) Release(mesh);
            if (wood != null) Release(wood);
        }
        private static void Release(UnityEngine.Object asset)
        { if (Application.isPlaying) Destroy(asset); else DestroyImmediate(asset); }
    }
}
