using UnityEngine;
using UnityEngine.UI;

namespace RhythmWand.GameplayVFX
{
    /// <summary>A single translucent cross mesh with no overlapping faces.</summary>
    public sealed class HealCrossGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var center = rect.center;
            // Preserve the original 9x34 vertical and 30x9 horizontal silhouette
            // inside its 38x38 rect. The side arms meet, but never cover, the stem.
            float stem = rect.width * (4.5f / 38f);
            float arm = rect.width * (15f / 38f);
            float halfHeight = rect.height * (17f / 38f);
            float armHeight = rect.height * (4.5f / 38f);
            Quad(mesh, center, -stem, stem, -halfHeight, halfHeight);
            Quad(mesh, center, -arm, -stem, -armHeight, armHeight);
            Quad(mesh, center, stem, arm, -armHeight, armHeight);
        }

        private void Quad(VertexHelper mesh, Vector2 center, float left, float right, float bottom, float top)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center + new Vector2(left, bottom), color, Vector2.zero);
            mesh.AddVert(center + new Vector2(left, top), color, Vector2.zero);
            mesh.AddVert(center + new Vector2(right, top), color, Vector2.zero);
            mesh.AddVert(center + new Vector2(right, bottom), color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
