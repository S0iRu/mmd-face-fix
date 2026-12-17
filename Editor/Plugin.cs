using System.Collections.Generic;
using System.Linq;
using nadena.dev.ndmf;
using S0iRu.MMDFaceFix;
using UnityEngine;

[assembly: ExportsPlugin(typeof(MMDFaceFixPlugin))]

namespace S0iRu.MMDFaceFix
{
    public class MMDFaceFixPlugin : Plugin<MMDFaceFixPlugin>
    {
        public override string QualifiedName => "com.s0iru.mmd-face-fix";
        public override string DisplayName => "MMD Face Fix";

        protected override void Configure()
        {
            // Run before Modular Avatar and Avatar Optimizer so that they see the corrected mesh.
            InPhase(BuildPhase.Transforming)
                .BeforePlugin("nadena.dev.modular-avatar")
                .BeforePlugin("com.anatawa12.avatar-optimizer")
                .Run("Apply MMD Face Fix", Apply)
                .PreviewingWith(new MMDFaceFixPreviewFilter());
        }

        private static void Apply(BuildContext ctx)
        {
            // A copy made while an MMD blend shape is being tried in the inspector carries the tried value.
            TryWeights.RestoreOnCopy(ctx.AvatarRootObject);

            var components = ctx.AvatarRootObject.GetComponentsInChildren<MMDFaceFix>(true);
            if (components.Length == 0) return;

            foreach (var group in GroupByRenderer(components))
            {
                var renderer = group.Key;
                var source = renderer.sharedMesh;
                if (source == null) continue;

                var plan = ResolvedPlan.Resolve(source, RuleData.From(group.Value));
                foreach (var warning in plan.Warnings)
                {
                    Debug.LogWarning($"[MMD Face Fix] {renderer.name}: {warning}", renderer);
                }

                var mesh = MeshCorrector.CreateCorrectedMesh(source, plan, renderer.GetBlendShapeWeight);
                if (mesh == null) continue;

                ctx.AssetSaver.SaveAsset(mesh);
                renderer.sharedMesh = mesh;
            }

            foreach (var component in components)
            {
                Object.DestroyImmediate(component);
            }
        }

        /// <summary>Components grouped by target renderer, in hierarchy order.</summary>
        internal static List<KeyValuePair<SkinnedMeshRenderer, List<MMDFaceFix>>> GroupByRenderer(
            IEnumerable<MMDFaceFix> components)
        {
            var groups = new List<KeyValuePair<SkinnedMeshRenderer, List<MMDFaceFix>>>();
            foreach (var component in components)
            {
                if (component == null || component.targetRenderer == null) continue;

                var index = groups.FindIndex(g => g.Key == component.targetRenderer);
                if (index < 0)
                {
                    groups.Add(new KeyValuePair<SkinnedMeshRenderer, List<MMDFaceFix>>(
                        component.targetRenderer, new List<MMDFaceFix> { component }));
                }
                else
                {
                    groups[index].Value.Add(component);
                }
            }

            return groups.Where(g => g.Value.Count > 0).ToList();
        }
    }
}
