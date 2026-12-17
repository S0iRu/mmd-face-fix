using System.Collections.Generic;
using UnityEngine;

namespace S0iRu.MMDFaceFix
{
    internal enum Side
    {
        None,
        Left,
        Right,
        Both
    }

    /// <summary>
    /// Finds which side of the model a blend shape moves, from the mesh itself. The name of a blend shape is not
    /// reliable for this: models disagree on whether "ウィンク右" closes the right eye or the eye on the viewer's right.
    /// </summary>
    internal static class ShapeSide
    {
        private const float Threshold = 0.6f;

        private static readonly Dictionary<(Mesh, Renderer, Transform, int), Side> Cache =
            new Dictionary<(Mesh, Renderer, Transform, int), Side>();

        private static readonly Dictionary<Mesh, Vector3[]> Vertices = new Dictionary<Mesh, Vector3[]>();

        public static Side Get(SkinnedMeshRenderer renderer, Transform avatarRoot, int shape)
        {
            var mesh = renderer != null ? renderer.sharedMesh : null;
            if (mesh == null || avatarRoot == null || shape < 0 || shape >= mesh.blendShapeCount) return Side.None;

            var key = (mesh, (Renderer)renderer, avatarRoot, shape);
            if (Cache.TryGetValue(key, out var cached)) return cached;

            var side = Compute(renderer, mesh, avatarRoot, shape);
            Cache[key] = side;
            return side;
        }

        public static string Label(Side side)
        {
            switch (side)
            {
                case Side.Left: return "（モデルの左側）";
                case Side.Right: return "（モデルの右側）";
                case Side.Both: return "（左右）";
                default: return "";
            }
        }

        private static Side Compute(SkinnedMeshRenderer renderer, Mesh mesh, Transform avatarRoot, int shape)
        {
            var frameCount = mesh.GetBlendShapeFrameCount(shape);
            if (frameCount == 0) return Side.None;

            var count = mesh.vertexCount;
            var deltas = new Vector3[count];
            mesh.GetBlendShapeFrameVertices(shape, frameCount - 1, deltas, null, null);

            if (!Vertices.TryGetValue(mesh, out var vertices) || vertices.Length != count)
            {
                vertices = mesh.vertices;
                Vertices[mesh] = vertices;
            }

            // A model faces +Z of its avatar root, so the root's right is the model's right.
            var toWorld = renderer.transform.localToWorldMatrix;
            var origin = avatarRoot.position;
            var right = avatarRoot.right;

            double total = 0, signed = 0;
            for (var i = 0; i < count; i++)
            {
                var amount = deltas[i].magnitude;
                if (amount <= 1e-7f) continue;

                var position = toWorld.MultiplyPoint3x4(vertices[i]);
                var x = Vector3.Dot(position - origin, right);
                total += amount;
                if (x > 0f) signed += amount;
                else if (x < 0f) signed -= amount;
            }

            if (total <= 0) return Side.None;

            var ratio = signed / total;
            if (ratio > Threshold) return Side.Right;
            if (ratio < -Threshold) return Side.Left;
            return Side.Both;
        }
    }
}
