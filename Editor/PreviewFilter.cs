using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using nadena.dev.ndmf.preview;
using UnityEngine;
using Object = UnityEngine.Object;

namespace S0iRu.MMDFaceFix
{
    /// <summary>
    /// Shows the corrected mesh in the Scene view. Moving an MMD blend shape slider on the target renderer then shows
    /// the face as it will look in an MMD world. The mesh is created in memory only.
    /// </summary>
    internal class MMDFaceFixPreviewFilter : IRenderFilter
    {
        private static readonly TogglablePreviewNode EnableNode = TogglablePreviewNode.Create(
            () => "MMD Face Fix",
            qualifiedName: "com.s0iru.mmd-face-fix/MMDFaceFix",
            true
        );

        public IEnumerable<TogglablePreviewNode> GetPreviewControlNodes()
        {
            yield return EnableNode;
        }

        public bool IsEnabled(ComputeContext context)
        {
            return context.Observe(EnableNode.IsEnabled);
        }

        public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context)
        {
            var groups = ImmutableList.CreateBuilder<RenderGroup>();

            foreach (var avatarRoot in context.GetAvatarRoots())
            {
                if (avatarRoot == null) continue;

                var components = context.GetComponentsInChildren<MMDFaceFix>(avatarRoot, true);
                var byRenderer = new List<(SkinnedMeshRenderer renderer, List<MMDFaceFix> list)>();

                foreach (var component in components)
                {
                    if (component == null) continue;

                    var renderer = context.Observe(component, c => c.targetRenderer);
                    if (renderer == null || !renderer.transform.IsChildOf(avatarRoot.transform)) continue;

                    var index = byRenderer.FindIndex(g => g.renderer == renderer);
                    if (index < 0) byRenderer.Add((renderer, new List<MMDFaceFix> { component }));
                    else byRenderer[index].list.Add(component);
                }

                foreach (var (renderer, list) in byRenderer)
                {
                    groups.Add(RenderGroup.For(renderer)
                        .WithData(list.ToImmutableList(), (a, b) => a.SequenceEqual(b)));
                }
            }

            return groups.ToImmutable();
        }

        public Task<IRenderFilterNode> Instantiate(
            RenderGroup group,
            IEnumerable<(Renderer, Renderer)> proxyPairs,
            ComputeContext context
        )
        {
            var components = group.GetData<ImmutableList<MMDFaceFix>>();
            var node = new Node(components);

            try
            {
                node.Build(proxyPairs, context);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[MMD Face Fix] Preview failed: {e.Message}");
                node.Dispose();
                node = new Node(components);
            }

            return Task.FromResult<IRenderFilterNode>(node);
        }

        private sealed class Node : IRenderFilterNode
        {
            private readonly ImmutableList<MMDFaceFix> _components;
            private string _settingsKey;
            private int[] _observedIndices = Array.Empty<int>();
            private float[] _observedWeights = Array.Empty<float>();
            private Renderer _original;
            private Mesh _mesh;

            public RenderAspects WhatChanged { get; private set; } = RenderAspects.Mesh;

            public Node(ImmutableList<MMDFaceFix> components)
            {
                _components = components;
            }

            public void Build(IEnumerable<(Renderer original, Renderer proxy)> proxyPairs, ComputeContext context)
            {
                _settingsKey = ObserveSettings(context);

                var pair = proxyPairs.FirstOrDefault();
                _original = pair.original;
                if (!(pair.original is SkinnedMeshRenderer original) || !(pair.proxy is SkinnedMeshRenderer proxy))
                {
                    return;
                }

                // Start from the proxy's mesh so earlier preview filters are kept.
                var source = proxy.sharedMesh;
                if (source == null) return;

                var plan = ResolvedPlan.Resolve(source, RuleData.From(_components));

                // Rebuild only when the weight of a target blend shape changes; moving the MMD sliders is cheap.
                _observedIndices = plan.TargetIndices.ToArray();
                _observedWeights = ObserveWeights(context, original, _observedIndices);

                var weights = new Dictionary<int, float>();
                for (var i = 0; i < _observedIndices.Length; i++) weights[_observedIndices[i]] = _observedWeights[i];

                _mesh = MeshCorrector.CreateCorrectedMesh(source, plan,
                    index => weights.TryGetValue(index, out var w) ? w : 0f);
            }

            public Task<IRenderFilterNode> Refresh(
                IEnumerable<(Renderer, Renderer)> proxyPairs,
                ComputeContext context,
                RenderAspects updatedAspects
            )
            {
                if ((updatedAspects & RenderAspects.Mesh) != 0) return Task.FromResult<IRenderFilterNode>(null);
                if (ObserveSettings(context) != _settingsKey) return Task.FromResult<IRenderFilterNode>(null);

                if (_original is SkinnedMeshRenderer original &&
                    !ObserveWeights(context, original, _observedIndices).SequenceEqual(_observedWeights))
                {
                    return Task.FromResult<IRenderFilterNode>(null);
                }

                WhatChanged = 0;
                return Task.FromResult<IRenderFilterNode>(this);
            }

            private string ObserveSettings(ComputeContext context)
            {
                var rules = new List<RuleData>();
                foreach (var component in _components)
                {
                    if (component == null) continue;
                    rules.AddRange(context.Observe(component,
                        c => (c.rules ?? new List<FaceFixRule>()).Where(r => r != null).Select(RuleData.From).ToList(),
                        (a, b) => RuleData.Key(a) == RuleData.Key(b)));
                }

                return RuleData.Key(rules);
            }

            private static float[] ObserveWeights(ComputeContext context, SkinnedMeshRenderer renderer, int[] indices)
            {
                return context.Observe(renderer,
                    r =>
                    {
                        var count = r.sharedMesh != null ? r.sharedMesh.blendShapeCount : 0;
                        return indices.Select(i => i < count ? r.GetBlendShapeWeight(i) : 0f).ToArray();
                    },
                    (a, b) => a.SequenceEqual(b));
            }

            public void OnFrame(Renderer original, Renderer proxy)
            {
                if (_mesh == null) return;
                if (proxy is SkinnedMeshRenderer smr) smr.sharedMesh = _mesh;
            }

            public void Dispose()
            {
                if (_mesh != null) Object.DestroyImmediate(_mesh);
                _mesh = null;
            }
        }
    }
}
