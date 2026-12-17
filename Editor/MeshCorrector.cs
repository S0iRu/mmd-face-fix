using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace S0iRu.MMDFaceFix
{
    /// <summary>
    /// A copy of the settings of one <see cref="FaceFixRule"/>, independent of the component.
    /// </summary>
    internal sealed class RuleData
    {
        public string[] MmdShapes;
        public string[] TargetNames;
        public float[] TargetValues;

        public static RuleData From(FaceFixRule rule)
        {
            var targets = rule.targets ?? new List<ShapeTarget>();
            return new RuleData
            {
                MmdShapes = (rule.mmdShapes ?? new List<string>()).Select(s => s ?? "").ToArray(),
                TargetNames = targets.Select(t => t?.name ?? "").ToArray(),
                TargetValues = targets.Select(t => t?.value ?? 0f).ToArray()
            };
        }

        public static List<RuleData> From(IEnumerable<MMDFaceFix> components)
        {
            return components
                .Where(c => c != null && c.rules != null)
                .SelectMany(c => c.rules)
                .Where(r => r != null)
                .Select(From)
                .ToList();
        }

        /// <summary>A string that changes whenever anything that affects the mesh changes.</summary>
        public static string Key(IEnumerable<RuleData> rules)
        {
            var builder = new StringBuilder();
            foreach (var rule in rules)
            {
                builder.Append('[');
                foreach (var shape in rule.MmdShapes) builder.Append(shape).Append('\u001f');
                builder.Append('|');
                for (var i = 0; i < rule.TargetNames.Length; i++)
                {
                    builder.Append(rule.TargetNames[i]).Append('=')
                        .Append(rule.TargetValues[i].ToString("R", CultureInfo.InvariantCulture))
                        .Append('\u001f');
                }
                builder.Append(']');
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// The rules resolved against one mesh: for each MMD blend shape index, the target blend shape indices and values.
    /// </summary>
    internal sealed class ResolvedPlan
    {
        public readonly Dictionary<int, List<(int index, float value)>> Corrections =
            new Dictionary<int, List<(int, float)>>();

        public readonly List<string> Warnings = new List<string>();

        public IEnumerable<int> TargetIndices =>
            Corrections.Values.SelectMany(list => list.Select(t => t.index)).Distinct().OrderBy(i => i);

        public bool IsEmpty => Corrections.Count == 0;

        /// <summary>
        /// Rules are taken in order. An MMD blend shape that is already used by an earlier rule is skipped, as is a
        /// target that is missing from the mesh, repeated in the same rule, or the MMD blend shape itself.
        /// </summary>
        public static ResolvedPlan Resolve(Mesh mesh, IEnumerable<RuleData> rules)
        {
            var plan = new ResolvedPlan();
            if (mesh == null) return plan;

            foreach (var rule in rules)
            {
                foreach (var mmdName in rule.MmdShapes)
                {
                    if (string.IsNullOrEmpty(mmdName)) continue;

                    var mmdIndex = mesh.GetBlendShapeIndex(mmdName);
                    if (mmdIndex < 0)
                    {
                        plan.Warnings.Add($"MMD シェイプキー「{mmdName}」がメッシュ {mesh.name} にありません。");
                        continue;
                    }

                    if (plan.Corrections.ContainsKey(mmdIndex))
                    {
                        plan.Warnings.Add($"MMD シェイプキー「{mmdName}」が複数のルールにあります。先のルールだけを使います。");
                        continue;
                    }

                    var targets = new List<(int, float)>();
                    var seen = new HashSet<int>();
                    for (var i = 0; i < rule.TargetNames.Length; i++)
                    {
                        var targetName = rule.TargetNames[i];
                        if (string.IsNullOrEmpty(targetName)) continue;

                        var targetIndex = mesh.GetBlendShapeIndex(targetName);
                        if (targetIndex < 0 || targetIndex == mmdIndex) continue;
                        if (!seen.Add(targetIndex)) continue;

                        targets.Add((targetIndex, rule.TargetValues[i]));
                    }

                    if (targets.Count > 0) plan.Corrections[mmdIndex] = targets;
                }
            }

            return plan;
        }
    }

    internal static class MeshCorrector
    {
        /// <summary>
        /// Returns a copy of <paramref name="source"/> whose MMD blend shapes carry the correction, or null when
        /// nothing changes. <paramref name="currentWeight"/> gives the current weight of a blend shape by index.
        /// </summary>
        public static Mesh CreateCorrectedMesh(Mesh source, ResolvedPlan plan, Func<int, float> currentWeight)
        {
            if (source == null || plan == null || plan.IsEmpty) return null;

            var vertexCount = source.vertexCount;
            var deltas = new Dictionary<int, Delta>();
            var frameCache = new Dictionary<int, FrameData[]>();

            foreach (var entry in plan.Corrections)
            {
                var delta = new Delta(vertexCount);

                foreach (var (index, value) in entry.Value)
                {
                    var frames = GetFrames(source, index, frameCache);
                    var weights = frames.Select(f => f.Weight).ToArray();
                    var to = Coefficients(weights, value);
                    var from = Coefficients(weights, currentWeight(index));

                    for (var f = 0; f < frames.Length; f++)
                    {
                        var c = to[f] - from[f];
                        if (c != 0f) delta.Add(frames[f], c);
                    }
                }

                if (delta.IsUsed) deltas[entry.Key] = delta;
            }

            if (deltas.Count == 0) return null;

            var mesh = Object.Instantiate(source);
            mesh.name = source.name + " (MMD Face Fix)";
            mesh.ClearBlendShapes();

            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var tangents = new Vector3[vertexCount];

            for (var shape = 0; shape < source.blendShapeCount; shape++)
            {
                var name = source.GetBlendShapeName(shape);
                deltas.TryGetValue(shape, out var delta);

                for (var frame = 0; frame < source.GetBlendShapeFrameCount(shape); frame++)
                {
                    var weight = source.GetBlendShapeFrameWeight(shape, frame);
                    source.GetBlendShapeFrameVertices(shape, frame, vertices, normals, tangents);

                    // A linear correction scaled by weight / 100 at every frame stays linear between frames, so the
                    // whole correction applies at an MMD weight of 100 and proportionally below it.
                    if (delta != null) delta.AddTo(vertices, normals, tangents, weight / 100f);

                    mesh.AddBlendShapeFrame(name, weight, vertices, normals, tangents);
                }
            }

            return mesh;
        }

        /// <summary>
        /// How much of each frame a blend shape shows at <paramref name="weight"/>, following Unity's piecewise
        /// linear interpolation between frames (starting from no change at weight 0), extended linearly past the
        /// first and last frame.
        /// </summary>
        internal static float[] Coefficients(float[] frameWeights, float weight)
        {
            var result = new float[frameWeights.Length];
            if (frameWeights.Length == 0) return result;

            // Points of the curve: (weight, frame index), with -1 for "no change".
            var points = new List<(float weight, int frame)>();
            if (frameWeights[0] > 0f) points.Add((0f, -1));
            for (var i = 0; i < frameWeights.Length; i++) points.Add((frameWeights[i], i));

            if (points.Count == 1)
            {
                if (points[0].frame >= 0) result[points[0].frame] = 1f;
                return result;
            }

            var segment = points.Count - 2;
            for (var i = 0; i < points.Count - 1; i++)
            {
                if (weight <= points[i + 1].weight)
                {
                    segment = i;
                    break;
                }
            }

            var a = points[segment];
            var b = points[segment + 1];
            var span = b.weight - a.weight;
            var t = span != 0f ? (weight - a.weight) / span : 1f;

            if (a.frame >= 0) result[a.frame] += 1f - t;
            if (b.frame >= 0) result[b.frame] += t;
            return result;
        }

        private static FrameData[] GetFrames(Mesh mesh, int shape, Dictionary<int, FrameData[]> cache)
        {
            if (cache.TryGetValue(shape, out var cached)) return cached;

            var count = mesh.GetBlendShapeFrameCount(shape);
            var frames = new FrameData[count];
            for (var f = 0; f < count; f++)
            {
                var data = new FrameData
                {
                    Weight = mesh.GetBlendShapeFrameWeight(shape, f),
                    Vertices = new Vector3[mesh.vertexCount],
                    Normals = new Vector3[mesh.vertexCount],
                    Tangents = new Vector3[mesh.vertexCount]
                };
                mesh.GetBlendShapeFrameVertices(shape, f, data.Vertices, data.Normals, data.Tangents);
                frames[f] = data;
            }

            cache[shape] = frames;
            return frames;
        }

        private sealed class FrameData
        {
            public float Weight;
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector3[] Tangents;
        }

        private sealed class Delta
        {
            private readonly Vector3[] _vertices;
            private readonly Vector3[] _normals;
            private readonly Vector3[] _tangents;

            public bool IsUsed { get; private set; }

            public Delta(int vertexCount)
            {
                _vertices = new Vector3[vertexCount];
                _normals = new Vector3[vertexCount];
                _tangents = new Vector3[vertexCount];
            }

            public void Add(FrameData frame, float scale)
            {
                for (var i = 0; i < _vertices.Length; i++)
                {
                    _vertices[i] += frame.Vertices[i] * scale;
                    _normals[i] += frame.Normals[i] * scale;
                    _tangents[i] += frame.Tangents[i] * scale;
                }
                IsUsed = true;
            }

            public void AddTo(Vector3[] vertices, Vector3[] normals, Vector3[] tangents, float scale)
            {
                if (scale == 0f) return;
                for (var i = 0; i < _vertices.Length; i++)
                {
                    vertices[i] += _vertices[i] * scale;
                    normals[i] += _normals[i] * scale;
                    tangents[i] += _tangents[i] * scale;
                }
            }
        }
    }
}
