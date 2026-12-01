using UnityEngine;
using UnityEngine.UI;

namespace PveEnvironment
{
    // Resolution-independent ornament for the seam between the two camera viewports.
    public sealed class PveBattleDividerGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.height <= 0 || rect.width <= 0) return;

            float x = rect.center.x;
            float fade = Mathf.Min(96, rect.height * .2f);
            float[] heights = { rect.yMin, rect.yMin + fade, rect.yMax - fade, rect.yMax };
            float[] opacity = { 0, 1, 1, 0 };
            for (int i = 0; i < heights.Length - 1; i++)
            {
                // Feathered shadow and a restrained warm glow keep the line legible
                // against both bright sky and dark interiors.
                Strip(mesh, x - 3, x, heights[i], heights[i + 1], new Color(.08f, .055f, .025f, .28f), 0, 1, opacity[i], opacity[i + 1]);
                Strip(mesh, x, x + 3, heights[i], heights[i + 1], new Color(.08f, .055f, .025f, .28f), 1, 0, opacity[i], opacity[i + 1]);
                Strip(mesh, x - 5, x, heights[i], heights[i + 1], Tint(.14f), 0, 1, opacity[i], opacity[i + 1]);
                Strip(mesh, x, x + 5, heights[i], heights[i + 1], Tint(.14f), 1, 0, opacity[i], opacity[i + 1]);
                Strip(mesh, x - .65f, x + .65f, heights[i], heights[i + 1], Tint(.72f), 1, 1, opacity[i], opacity[i + 1]);
            }

            float inset = Mathf.Min(42, rect.height * .15f);
            Diamond(mesh, new Vector2(x, rect.yMin + inset));
            Diamond(mesh, new Vector2(x, rect.yMax - inset));
        }

        private Color Tint(float alpha)
        {
            var tint = color;
            tint.a *= alpha;
            return tint;
        }

        private static void Strip(VertexHelper mesh, float left, float right, float bottom, float top,
            Color tint, float leftAlpha, float rightAlpha, float bottomAlpha, float topAlpha)
        {
            int start = mesh.currentVertCount;
            Vertex(mesh, new Vector2(left, bottom), tint, leftAlpha * bottomAlpha);
            Vertex(mesh, new Vector2(left, top), tint, leftAlpha * topAlpha);
            Vertex(mesh, new Vector2(right, top), tint, rightAlpha * topAlpha);
            Vertex(mesh, new Vector2(right, bottom), tint, rightAlpha * bottomAlpha);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }

        private static void Vertex(VertexHelper mesh, Vector2 position, Color tint, float alpha)
        {
            tint.a *= alpha;
            mesh.AddVert(position, tint, Vector2.zero);
        }

        private void Diamond(VertexHelper mesh, Vector2 center)
        {
            Vector2[] points = { center + Vector2.up * 8, center + Vector2.right * 4,
                center + Vector2.down * 8, center + Vector2.left * 4 };
            for (int i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                var direction = (b - a).normalized;
                var normal = new Vector2(-direction.y, direction.x) * .55f;
                int start = mesh.currentVertCount;
                Vertex(mesh, a - normal, Tint(.8f), 1);
                Vertex(mesh, a + normal, Tint(.8f), 1);
                Vertex(mesh, b + normal, Tint(.8f), 1);
                Vertex(mesh, b - normal, Tint(.8f), 1);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start + 2, start + 3, start);
            }
        }
    }
}
