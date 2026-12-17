using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase.Editor.BuildPipeline;

namespace S0iRu.MMDFaceFix
{
    /// <summary>
    /// Blend shape weights changed temporarily from the inspector to try an MMD blend shape. The original values are
    /// kept here and put back before anything could keep the tried values: leaving the inspector, entering Play mode,
    /// saving the scene, reloading scripts and building the avatar.
    /// </summary>
    [InitializeOnLoad]
    internal static class TryWeights
    {
        private sealed class Entry
        {
            public SkinnedMeshRenderer Renderer;
            public int Index;
            public float Original;
            public string AvatarName;
            public string Path;
        }

        private static readonly List<Entry> Entries = new List<Entry>();

        static TryWeights()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) RestoreAll();
            };
            EditorSceneManager.sceneSaving += (scene, path) => RestoreAll();
            AssemblyReloadEvents.beforeAssemblyReload += RestoreAll;
        }

        public static bool IsActive => Entries.Count > 0;

        public static void Set(SkinnedMeshRenderer renderer, int index, float value)
        {
            if (renderer == null) return;

            if (Entries.Find(e => e.Renderer == renderer && e.Index == index) == null)
            {
                var descriptor = renderer.GetComponentInParent<VRCAvatarDescriptor>(true);
                Entries.Add(new Entry
                {
                    Renderer = renderer,
                    Index = index,
                    Original = renderer.GetBlendShapeWeight(index),
                    AvatarName = descriptor != null ? descriptor.gameObject.name : null,
                    Path = descriptor != null
                        ? AnimationUtility.CalculateTransformPath(renderer.transform, descriptor.transform)
                        : null
                });
            }

            renderer.SetBlendShapeWeight(index, value);
            SceneView.RepaintAll();
        }

        public static void RestoreAll()
        {
            if (Entries.Count == 0) return;

            foreach (var entry in Entries)
            {
                if (entry.Renderer != null) entry.Renderer.SetBlendShapeWeight(entry.Index, entry.Original);
            }

            Entries.Clear();
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Puts the original values back on a copy of the avatar being built (a manual bake or an upload copies the
        /// avatar with the tried values). The copy is matched by the avatar name (ignoring "(Clone)") and the path.
        /// </summary>
        public static void RestoreOnCopy(GameObject avatarRoot)
        {
            if (Entries.Count == 0 || avatarRoot == null) return;

            var name = avatarRoot.name.Replace("(Clone)", "").Trim();
            foreach (var entry in Entries)
            {
                if (entry.Path == null || entry.AvatarName == null) continue;
                if (entry.AvatarName.Replace("(Clone)", "").Trim() != name) continue;

                var transform = avatarRoot.transform.Find(entry.Path);
                var renderer = transform != null ? transform.GetComponent<SkinnedMeshRenderer>() : null;
                if (renderer == null || renderer == entry.Renderer) continue;

                if (renderer.sharedMesh != null && entry.Index < renderer.sharedMesh.blendShapeCount)
                {
                    renderer.SetBlendShapeWeight(entry.Index, entry.Original);
                }
            }
        }

    }

    /// <summary>Restores the tried values before the VRChat SDK copies the avatar for a build.</summary>
    internal sealed class TryWeightsBuildRequested : IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder => -10000;

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            TryWeights.RestoreAll();
            return true;
        }
    }
}
