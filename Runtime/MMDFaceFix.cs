using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDKBase;

namespace S0iRu.MMDFaceFix
{
    /// <summary>
    /// For each rule, makes the listed MMD blend shapes also move other blend shapes of
    /// <see cref="targetRenderer"/> to the given values when the MMD blend shape is at 100.
    /// The correction is baked into a copy of the mesh at build time.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("S0iRu/MMD Face Fix (S0iRu)")]
    public class MMDFaceFix : MonoBehaviour, IEditorOnly
    {
        public SkinnedMeshRenderer targetRenderer;
        public List<FaceFixRule> rules = new List<FaceFixRule>();
    }

    [Serializable]
    public class FaceFixRule
    {
        /// <summary>Label shown in the inspector only.</summary>
        public string name = "";

        /// <summary>MMD blend shapes this rule is applied to.</summary>
        public List<string> mmdShapes = new List<string>();

        /// <summary>Blend shapes and the values they should look like when an MMD blend shape is at 100.</summary>
        public List<ShapeTarget> targets = new List<ShapeTarget>();

        /// <summary>The last clip chosen for import. Editor convenience only; not used by the build.</summary>
        public AnimationClip importClip;

        public bool foldout = true;
    }

    [Serializable]
    public class ShapeTarget
    {
        public string name = "";
        public float value;
    }
}
