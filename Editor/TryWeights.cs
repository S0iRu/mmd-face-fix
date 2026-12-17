using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase.Editor.BuildPipeline;

namespace S0iRu.MMDFaceFix
{
    /// <summary>
    /// The preview mode of the inspector. While it is on, MMD blend shape weights can be changed temporarily to try
    /// them. The original values are kept here and put back when the preview ends: from the button, when the inspector
    /// is left, before Play mode, script reload, quitting and builds. A scene save writes the original values and the
    /// preview continues afterwards.
    /// </summary>
    [InitializeOnLoad]
    internal static class TryWeights
    {
        private sealed class Entry
        {
            public SkinnedMeshRenderer Renderer;
            public int Index;
            public float Original;
            public float Tried;
            public string AvatarName;
            public string Path;
        }

        private static readonly List<Entry> Entries = new List<Entry>();
        private static MMDFaceFix _previewing;
        private static bool _savingScene;

        static TryWeights()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) End();
            };
            EditorApplication.wantsToQuit += () =>
            {
                End();
                return true;
            };
            AssemblyReloadEvents.beforeAssemblyReload += End;

            // Save the original values, then show the tried ones again so the preview goes on.
            EditorSceneManager.sceneSaving += (scene, path) =>
            {
                if (Entries.Count == 0) return;
                _savingScene = true;
                foreach (var entry in Entries)
                {
                    if (entry.Renderer != null) entry.Renderer.SetBlendShapeWeight(entry.Index, entry.Original);
                }
            };
            EditorSceneManager.sceneSaved += scene =>
            {
                if (!_savingScene) return;
                _savingScene = false;
                foreach (var entry in Entries)
                {
                    if (entry.Renderer != null) entry.Renderer.SetBlendShapeWeight(entry.Index, entry.Tried);
                }
                SceneView.RepaintAll();
            };
        }

        public static bool IsPreviewing(MMDFaceFix component)
        {
            return component != null && _previewing == component;
        }

        public static void Begin(MMDFaceFix component)
        {
            if (_previewing != component) End();
            _previewing = component;
        }

        public static void End()
        {
            _previewing = null;
            if (Entries.Count == 0) return;

            foreach (var entry in Entries)
            {
                if (entry.Renderer != null) entry.Renderer.SetBlendShapeWeight(entry.Index, entry.Original);
            }

            Entries.Clear();
            SceneView.RepaintAll();
        }

        public static void Set(SkinnedMeshRenderer renderer, int index, float value)
        {
            if (renderer == null) return;

            var entry = Entries.Find(e => e.Renderer == renderer && e.Index == index);
            if (entry == null)
            {
                var descriptor = renderer.GetComponentInParent<VRCAvatarDescriptor>(true);
                entry = new Entry
                {
                    Renderer = renderer,
                    Index = index,
                    Original = renderer.GetBlendShapeWeight(index),
                    AvatarName = descriptor != null ? descriptor.gameObject.name : null,
                    Path = descriptor != null
                        ? AnimationUtility.CalculateTransformPath(renderer.transform, descriptor.transform)
                        : null
                };
                Entries.Add(entry);
            }

            entry.Tried = value;
            renderer.SetBlendShapeWeight(index, value);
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

    /// <summary>Ends the preview before the VRChat SDK copies the avatar for a build.</summary>
    internal sealed class TryWeightsBuildRequested : IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder => -10000;

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            TryWeights.End();
            return true;
        }
    }
}
