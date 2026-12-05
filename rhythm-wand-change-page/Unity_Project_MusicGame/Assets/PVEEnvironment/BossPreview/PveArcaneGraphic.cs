using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment
{
    /// <summary>Resolution-independent, clipped-corner gold frame or circular magic seal.</summary>
    public sealed class PveArcaneGraphic : MaskableGraphic
    {
        public bool seal;
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r = rectTransform.rect;
            if (seal)
            {
                var center = r.center;
                var radius = Mathf.Min(r.width, r.height) * .46f;
                Ring(mesh, center, radius, 64);
                Ring(mesh, center, radius * .83f, 64);
                Ring(mesh, center, radius * .68f, 4);
                for (var i = 0; i < 12; i++)
                {
                    var a = i * Mathf.PI / 6;
                    var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    Line(mesh, center + d * radius * .89f, center + d * radius, 2f);
                }
                return;
            }
            Frame(mesh, r, 1.1f);
            r.xMin += 6; r.xMax -= 6; r.yMin += 6; r.yMax -= 6;
            Frame(mesh, r, .45f);
        }
        private void Frame(VertexHelper mesh, Rect r, float width)
        {
            var cut = Mathf.Min(16, r.height * .2f);
            var p = new[] { new Vector2(r.xMin, r.yMin + cut), new Vector2(r.xMin + cut, r.yMin),
                new Vector2(r.xMax, r.yMin), new Vector2(r.xMax, r.yMax - cut),
                new Vector2(r.xMax - cut, r.yMax), new Vector2(r.xMin, r.yMax) };
            for (var i = 0; i < p.Length; i++) Line(mesh, p[i], p[(i + 1) % p.Length], width);
        }
        private void Ring(VertexHelper mesh, Vector2 center, float radius, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var a = 2 * Mathf.PI * i / count;
                var b = 2 * Mathf.PI * (i + 1) / count;
                Line(mesh, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                    center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius, 1.6f);
            }
        }
        private void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width)
        {
            var direction = (b - a).normalized;
            var n = new Vector2(-direction.y, direction.x) * width * .5f;
            var start = mesh.currentVertCount;
            mesh.AddVert(a - n, color, Vector2.zero); mesh.AddVert(a + n, color, Vector2.zero);
            mesh.AddVert(b + n, color, Vector2.zero); mesh.AddVert(b - n, color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
