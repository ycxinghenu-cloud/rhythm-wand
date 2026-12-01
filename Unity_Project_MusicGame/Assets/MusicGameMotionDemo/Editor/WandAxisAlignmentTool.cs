using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MusicGame.MotionDemo.Editor
{
    public static class WandAxisAlignmentTool
    {
        private const float TargetWandLength = 0.64f;

        [MenuItem("Tools/Rhythm Wand/Roll Hand Around Wand Axis +90 Degrees")]
        private static void RollHandPositive()
        {
            RollSelectedHand(90f);
        }

        [MenuItem("Tools/Rhythm Wand/Roll Hand Around Wand Axis -90 Degrees")]
        private static void RollHandNegative()
        {
            RollSelectedHand(-90f);
        }

        private static void RollSelectedHand(float degrees)
        {
            var meshTransform = Selection.activeTransform;
            if (meshTransform == null || meshTransform.GetComponent<MeshFilter>() == null ||
                meshTransform.parent == null) return;

            var group = meshTransform.parent;
            Undo.RecordObject(group, "Roll Hand Around Wand Axis");
            group.localRotation = Quaternion.AngleAxis(degrees, Vector3.up) * group.localRotation;
            EditorUtility.SetDirty(group);
            if (group.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
        }

        [MenuItem("Tools/Rhythm Wand/Roll Hand Around Wand Axis +90 Degrees", true)]
        private static bool CanRollHandPositive()
        {
            return HasSelectedWandMesh();
        }

        [MenuItem("Tools/Rhythm Wand/Roll Hand Around Wand Axis -90 Degrees", true)]
        private static bool CanRollHandNegative()
        {
            return HasSelectedWandMesh();
        }

        private static bool HasSelectedWandMesh()
        {
            var meshTransform = Selection.activeTransform;
            return meshTransform != null && meshTransform.GetComponent<MeshFilter>() != null &&
                meshTransform.parent != null;
        }

        [MenuItem("Tools/Rhythm Wand/Place Wand Tip Marker At Mesh Tip")]
        private static void PlaceWandTipMarker()
        {
            var meshTransform = Selection.activeTransform;
            var meshFilter = meshTransform != null ? meshTransform.GetComponent<MeshFilter>() : null;
            var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            var group = meshTransform != null ? meshTransform.parent : null;
            if (mesh == null || mesh.vertexCount < 2 || group == null)
            {
                EditorUtility.DisplayDialog(
                    "Wand tip marker",
                    "Select the wand mesh child that has a MeshFilter.",
                    "OK");
                return;
            }

            var marker = FindChildByName(group, "WandAxisTip");
            if (marker == null || marker.parent == null)
            {
                EditorUtility.DisplayDialog(
                    "Wand tip marker",
                    "A child named WandAxisTip is required under the shared hand-and-wand root.",
                    "OK");
                return;
            }

            var vertices = mesh.vertices;
            var axis = FindPrincipalAxis(vertices);
            if (axis.sqrMagnitude < 0.99f)
            {
                EditorUtility.DisplayDialog("Wand tip marker", "Could not determine the mesh's long axis.", "OK");
                return;
            }

            var directionInGroup = meshTransform.localRotation * Vector3.Scale(meshTransform.localScale, axis);
            var directionInParent = group.localRotation * directionInGroup;
            if (directionInParent.sqrMagnitude < 1e-12f || Mathf.Abs(directionInParent.normalized.y) < 0.8f)
            {
                EditorUtility.DisplayDialog(
                    "Wand tip marker",
                    "The wand's long axis is not aligned closely enough with the parent's Y axis. Align it first.",
                    "OK");
                return;
            }

            if (directionInParent.y < 0f) directionInGroup = -directionInGroup;
            directionInGroup.Normalize();

            var positions = new Vector3[vertices.Length];
            var mean = Vector3.zero;
            for (var i = 0; i < vertices.Length; i++)
            {
                positions[i] = meshTransform.localPosition +
                    meshTransform.localRotation * Vector3.Scale(meshTransform.localScale, vertices[i]);
                mean += positions[i];
            }
            mean /= positions.Length;

            var maximumProjection = float.NegativeInfinity;
            foreach (var position in positions)
                maximumProjection = Mathf.Max(maximumProjection, Vector3.Dot(position - mean, directionInGroup));

            var tolerance = Mathf.Max(maximumProjection * 0.001f, 0.0001f);
            var tipInGroup = Vector3.zero;
            var tipVertexCount = 0;
            foreach (var position in positions)
            {
                if (Vector3.Dot(position - mean, directionInGroup) < maximumProjection - tolerance) continue;
                tipInGroup += position;
                tipVertexCount++;
            }
            if (tipVertexCount == 0) return;
            tipInGroup /= tipVertexCount;

            Undo.RecordObject(marker, "Place Wand Tip Marker");
            marker.localPosition = marker.parent.InverseTransformPoint(group.TransformPoint(tipInGroup));
            EditorUtility.SetDirty(marker);
            if (marker.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(marker.gameObject.scene);

            EditorUtility.DisplayDialog(
                "Wand tip marker",
                "WandAxisTip was moved to the center of the mesh's far (+Y) end. Check that the marker sits on the visible tip.",
                "OK");
        }

        [MenuItem("Tools/Rhythm Wand/Measure Selected Wand Length")]
        private static void MeasureSelectedWandLength()
        {
            var meshTransform = Selection.activeTransform;
            var meshFilter = meshTransform != null ? meshTransform.GetComponent<MeshFilter>() : null;
            var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            if (mesh == null || mesh.vertexCount < 2 || meshTransform.parent == null)
            {
                EditorUtility.DisplayDialog(
                    "Wand length",
                    "Select the wand mesh child that has a MeshFilter and a shared parent.",
                    "OK");
                return;
            }

            var axis = FindPrincipalAxis(mesh.vertices);
            if (axis.sqrMagnitude < 0.99f)
            {
                EditorUtility.DisplayDialog("Wand length", "Could not determine the mesh's long axis.", "OK");
                return;
            }

            var direction = meshTransform.localRotation * Vector3.Scale(meshTransform.localScale, axis);
            if (direction.sqrMagnitude < 1e-12f)
            {
                EditorUtility.DisplayDialog("Wand length", "The mesh has an invalid transform scale.", "OK");
                return;
            }
            direction.Normalize();

            var vertices = mesh.vertices;
            var minimum = float.PositiveInfinity;
            var maximum = float.NegativeInfinity;
            foreach (var vertex in vertices)
            {
                var point = meshTransform.localPosition +
                    meshTransform.localRotation * Vector3.Scale(meshTransform.localScale, vertex);
                var projection = Vector3.Dot(point, direction);
                minimum = Mathf.Min(minimum, projection);
                maximum = Mathf.Max(maximum, projection);
            }

            var length = maximum - minimum;
            if (length <= 1e-6f)
            {
                EditorUtility.DisplayDialog("Wand length", "The measured wand length is too small to use.", "OK");
                return;
            }

            var group = meshTransform.parent;
            var factor = TargetWandLength / length;
            var targetScale = group.localScale * factor;
            EditorUtility.DisplayDialog(
                "Wand length",
                $"Measured length in the shared parent's local units: {length:F4}\n" +
                $"Target length: {TargetWandLength:F2}\n" +
                $"Suggested shared-root Scale: X {targetScale.x:F6}, Y {targetScale.y:F6}, Z {targetScale.z:F6}\n\n" +
                "This is a read-only measurement. Apply the suggested uniform scale to the shared hand-and-wand root only if the size looks appropriate.",
                "OK");
        }

        [MenuItem("Tools/Rhythm Wand/Align Selected Wand Long Axis To +Y")]
        private static void AlignSelectedWand()
        {
            var meshTransform = Selection.activeTransform;
            var meshFilter = meshTransform != null ? meshTransform.GetComponent<MeshFilter>() : null;
            var mesh = meshFilter != null ? meshFilter.sharedMesh : null;
            if (mesh == null || mesh.vertexCount < 2)
            {
                EditorUtility.DisplayDialog(
                    "Wand axis alignment",
                    "Select the GameObject that contains the wand MeshFilter.",
                    "OK");
                return;
            }

            var axis = FindPrincipalAxis(mesh.vertices);
            if (axis.sqrMagnitude < 0.99f)
            {
                EditorUtility.DisplayDialog(
                    "Wand axis alignment",
                    "Could not determine a reliable long axis from this mesh.",
                    "OK");
                return;
            }

            var group = meshTransform.parent;
            if (group == null)
            {
                EditorUtility.DisplayDialog(
                    "Wand axis alignment",
                    "The wand mesh must be a child of a shared root that also contains the hand.",
                    "OK");
                return;
            }

            var directionInGroup = meshTransform.localRotation * Vector3.Scale(meshTransform.localScale, axis);
            var directionInParent = group.localRotation * directionInGroup;
            var correction = Quaternion.FromToRotation(directionInParent, Vector3.up);

            Undo.RecordObject(group, "Align Wand And Hand To +Y");
            group.localRotation = correction * group.localRotation;
            EditorUtility.SetDirty(group);
            if (group.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(group.gameObject.scene);

            EditorUtility.DisplayDialog(
                "Wand axis aligned",
                "The wand and hand group has been rotated together. Check the Scene view: if the tip points toward -Y, select the wand mesh and use Tools > Rhythm Wand > Flip Selected Wand Direction 180 Degrees.",
                "OK");
        }

        [MenuItem("Tools/Rhythm Wand/Flip Selected Wand Direction 180 Degrees")]
        private static void FlipSelectedWandDirection()
        {
            var meshTransform = Selection.activeTransform;
            if (meshTransform == null || meshTransform.GetComponent<MeshFilter>() == null || meshTransform.parent == null) return;

            var group = meshTransform.parent;
            Undo.RecordObject(group, "Flip Wand And Hand Direction");
            group.localRotation = Quaternion.AngleAxis(180f, Vector3.right) * group.localRotation;
            EditorUtility.SetDirty(group);
            if (group.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
        }

        [MenuItem("Tools/Rhythm Wand/Flip Selected Wand Direction 180 Degrees", true)]
        private static bool CanFlipSelectedWandDirection()
        {
            var meshTransform = Selection.activeTransform;
            return meshTransform != null && meshTransform.GetComponent<MeshFilter>() != null &&
                meshTransform.parent != null;
        }

        [MenuItem("Tools/Rhythm Wand/Measure Selected Wand Length", true)]
        private static bool CanMeasureSelectedWandLength()
        {
            var meshTransform = Selection.activeTransform;
            return meshTransform != null && meshTransform.GetComponent<MeshFilter>() != null &&
                meshTransform.parent != null;
        }

        [MenuItem("Tools/Rhythm Wand/Place Wand Tip Marker At Mesh Tip", true)]
        private static bool CanPlaceWandTipMarker()
        {
            var meshTransform = Selection.activeTransform;
            return meshTransform != null && meshTransform.GetComponent<MeshFilter>() != null &&
                meshTransform.parent != null;
        }

        [MenuItem("Tools/Rhythm Wand/Align Selected Wand Long Axis To +Y", true)]
        private static bool CanAlignSelectedWand()
        {
            var selected = Selection.activeTransform;
            return selected != null && selected.GetComponent<MeshFilter>() != null;
        }

        private static Vector3 FindPrincipalAxis(Vector3[] vertices)
        {
            if (vertices == null || vertices.Length < 2) return Vector3.zero;

            var mean = Vector3.zero;
            foreach (var vertex in vertices) mean += vertex;
            mean /= vertices.Length;

            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var vertex in vertices)
            {
                var d = vertex - mean;
                xx += d.x * d.x;
                xy += d.x * d.y;
                xz += d.x * d.z;
                yy += d.y * d.y;
                yz += d.y * d.z;
                zz += d.z * d.z;
            }

            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var vertex in vertices) bounds.Encapsulate(vertex);
            var size = bounds.size;
            var axis = size.x >= size.y && size.x >= size.z ? Vector3.right :
                size.y >= size.z ? Vector3.up : Vector3.forward;

            for (var i = 0; i < 64; i++)
            {
                var next = new Vector3(
                    (float)(xx * axis.x + xy * axis.y + xz * axis.z),
                    (float)(xy * axis.x + yy * axis.y + yz * axis.z),
                    (float)(xz * axis.x + yz * axis.y + zz * axis.z));
                if (next.sqrMagnitude < 1e-12f) return Vector3.zero;
                axis = next.normalized;
            }

            return axis;
        }

        private static Transform FindChildByName(Transform root, string childName)
        {
            foreach (Transform child in root)
            {
                if (child.name == childName) return child;
                var nested = FindChildByName(child, childName);
                if (nested != null) return nested;
            }
            return null;
        }
    }
}
