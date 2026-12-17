using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace S0iRu.MMDFaceFix
{
    [CustomEditor(typeof(MMDFaceFix))]
    internal class MMDFaceFixEditor : Editor
    {
        private const string BlendShapePrefix = "blendShape.";
        private const float SmallButtonWidth = 22f;
        private const float ValueWidth = 40f;

        private SerializedProperty _renderer;
        private SerializedProperty _rules;

        private static GUIStyle _warningStyle;

        private static GUIStyle WarningStyle
        {
            get
            {
                if (_warningStyle != null) return _warningStyle;
                _warningStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    normal = { textColor = EditorGUIUtility.isProSkin ? new Color(1f, 0.8f, 0.3f) : new Color(0.6f, 0.4f, 0f) },
                    wordWrap = true
                };
                return _warningStyle;
            }
        }

        private void OnEnable()
        {
            _renderer = serializedObject.FindProperty(nameof(MMDFaceFix.targetRenderer));
            _rules = serializedObject.FindProperty(nameof(MMDFaceFix.rules));
        }

        private void OnDisable()
        {
            // Leaving the inspector (selecting something else) ends the preview.
            TryWeights.End();
        }

        private bool _isPreviewing;

        private static GUIStyle _previewTitleStyle;

        private static GUIStyle PreviewTitleStyle
        {
            get
            {
                if (_previewTitleStyle != null) return _previewTitleStyle;
                _previewTitleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
                _previewTitleStyle.normal.textColor = EditorGUIUtility.isProSkin
                    ? new Color(1f, 0.7f, 0.25f)
                    : new Color(0.75f, 0.35f, 0f);
                return _previewTitleStyle;
            }
        }

        private void DrawPreviewControls(SkinnedMeshRenderer renderer, Mesh mesh)
        {
            var component = (MMDFaceFix)target;
            EditorGUILayout.Space(4);

            if (!_isPreviewing)
            {
                using (new EditorGUI.DisabledScope(renderer == null || mesh == null))
                {
                    if (GUILayout.Button("▶ プレビュー（MMD キーを動かして試す）", GUILayout.Height(28f)))
                    {
                        TryWeights.Begin(component);
                        _isPreviewing = true;
                    }
                }
                return;
            }

            var background = GUI.backgroundColor;
            GUI.backgroundColor = EditorGUIUtility.isProSkin ? new Color(1f, 0.6f, 0.2f) : new Color(1f, 0.8f, 0.5f);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUI.backgroundColor = background;

                GUILayout.Label("● プレビュー中", PreviewTitleStyle);
                var rendererName = renderer != null ? renderer.name : "対象のレンダラー";
                GUILayout.Label(
                    $"{rendererName} の MMD シェイプキーを、下の「試す」スライダーで一時的に変えられます。NDMF プレビューが有効なら、シーンビューに補正込みの見た目が出ます。\n" +
                    "終了するか、別のオブジェクトを選ぶと元の値に戻ります（試した値は保存されません）。",
                    EditorStyles.wordWrappedLabel);

                if (GUILayout.Button("■ 終了して元に戻す", GUILayout.Height(28f)))
                {
                    TryWeights.End();
                    _isPreviewing = false;
                }
            }
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            EditorGUILayout.PropertyField(_renderer, new GUIContent("対象のレンダラー", "MMD シェイプキーを持つ顔のメッシュ（通常は Body）"));

            var renderer = _renderer.objectReferenceValue as SkinnedMeshRenderer;
            var mesh = renderer != null ? renderer.sharedMesh : null;

            if (renderer == null)
            {
                EditorGUILayout.HelpBox("対象のレンダラーを指定してください。", MessageType.Info);
                if (!serializedObject.isEditingMultipleObjects && GUILayout.Button("顔のレンダラーを自動で設定"))
                {
                    var found = FindFaceRenderer((MMDFaceFix)target);
                    if (found != null) _renderer.objectReferenceValue = found;
                    else EditorUtility.DisplayDialog("MMD Face Fix", "顔のレンダラーが見つかりませんでした。手で指定してください。", "OK");
                }
            }
            else if (mesh == null)
            {
                EditorGUILayout.HelpBox("対象のレンダラーにメッシュがありません。", MessageType.Warning);
            }

            if (serializedObject.isEditingMultipleObjects)
            {
                EditorGUILayout.HelpBox("ルールの編集は 1 つずつ選択して行ってください。", MessageType.Info);
                serializedObject.ApplyModifiedProperties();
                return;
            }

            _isPreviewing = TryWeights.IsPreviewing((MMDFaceFix)target);
            DrawPreviewControls(renderer, mesh);

            var shapeNames = mesh != null
                ? Enumerable.Range(0, mesh.blendShapeCount).Select(mesh.GetBlendShapeName).ToArray()
                : Array.Empty<string>();

            EditorGUILayout.Space();

            // The first rule that uses an MMD blend shape wins; later ones are flagged.
            var mmdOwner = new Dictionary<string, int>();
            for (var i = 0; i < _rules.arraySize; i++)
            {
                var list = _rules.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(FaceFixRule.mmdShapes));
                for (var j = 0; j < list.arraySize; j++)
                {
                    var name = list.GetArrayElementAtIndex(j).stringValue;
                    if (!string.IsNullOrEmpty(name) && !mmdOwner.ContainsKey(name)) mmdOwner[name] = i;
                }
            }

            int? moveFrom = null, moveTo = null;

            for (var i = 0; i < _rules.arraySize; i++)
            {
                var action = DrawRule(i, renderer, mesh, shapeNames, mmdOwner);
                switch (action)
                {
                    case RuleAction.MoveUp:
                        moveFrom = i;
                        moveTo = i - 1;
                        break;
                    case RuleAction.MoveDown:
                        moveFrom = i;
                        moveTo = i + 1;
                        break;
                }
            }

            if (moveFrom.HasValue && moveTo.Value >= 0 && moveTo.Value < _rules.arraySize)
            {
                _rules.MoveArrayElement(moveFrom.Value, moveTo.Value);
            }

            if (GUILayout.Button("ルールを追加"))
            {
                AddRule();
            }

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(
                "NDMF プレビューが有効なら、対象レンダラーの MMD シェイプキー（まばたき等）のスライダーを動かすと、補正込みの見た目をシーンビューで確認できます。",
                MessageType.None);

            serializedObject.ApplyModifiedProperties();
        }

        private enum RuleAction
        {
            None,
            MoveUp,
            MoveDown
        }

        private RuleAction DrawRule(int index, SkinnedMeshRenderer renderer, Mesh mesh, string[] shapeNames,
            Dictionary<string, int> mmdOwner)
        {
            var action = RuleAction.None;
            var rule = _rules.GetArrayElementAtIndex(index);
            var nameProp = rule.FindPropertyRelative(nameof(FaceFixRule.name));
            var foldout = rule.FindPropertyRelative(nameof(FaceFixRule.foldout));
            var mmdShapes = rule.FindPropertyRelative(nameof(FaceFixRule.mmdShapes));
            var targets = rule.FindPropertyRelative(nameof(FaceFixRule.targets));
            var importClip = rule.FindPropertyRelative(nameof(FaceFixRule.importClip));

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var foldRect = GUILayoutUtility.GetRect(14f, EditorGUIUtility.singleLineHeight, GUILayout.Width(14f));
                    foldout.boolValue = EditorGUI.Foldout(foldRect, foldout.boolValue, GUIContent.none, true);

                    nameProp.stringValue = EditorGUILayout.TextField(nameProp.stringValue);

                    using (new EditorGUI.DisabledScope(index == 0))
                    {
                        if (GUILayout.Button(new GUIContent("↑", "上へ"), GUILayout.Width(SmallButtonWidth))) action = RuleAction.MoveUp;
                    }

                    using (new EditorGUI.DisabledScope(index == _rules.arraySize - 1))
                    {
                        if (GUILayout.Button(new GUIContent("↓", "下へ"), GUILayout.Width(SmallButtonWidth))) action = RuleAction.MoveDown;
                    }

                    if (GUILayout.Button(new GUIContent("×", "ルールを削除"), GUILayout.Width(SmallButtonWidth)))
                    {
                        var label = string.IsNullOrEmpty(nameProp.stringValue) ? $"ルール {index + 1}" : nameProp.stringValue;
                        if (EditorUtility.DisplayDialog("MMD Face Fix", $"「{label}」を削除しますか？", "削除", "キャンセル"))
                        {
                            _rules.DeleteArrayElementAtIndex(index);
                        }

                        // The dialog breaks the layout of this frame; save and start a new frame.
                        serializedObject.ApplyModifiedProperties();
                        GUIUtility.ExitGUI();
                    }
                }

                if (!foldout.boolValue) return action;

                // MMD blend shapes
                EditorGUILayout.Space(2);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent("MMD シェイプキー",
                        "これらのキーに補正を足します。補正はキーの値に比例してかかります（50 なら半分、100 で目標どおり）。\n上の「プレビュー」を押すと、各行のスライダーで一時的に動かして試せます。"),
                        EditorStyles.boldLabel);
                    if (_isPreviewing && mmdShapes.arraySize > 0)
                    {
                        GUILayout.Label(new GUIContent("試す", "一時的に動かして見た目を確かめます（保存されません）"),
                            PreviewTitleStyle, GUILayout.Width(TrySliderWidth));
                    }
                }

                int? removeMmd = null;
                for (var j = 0; j < mmdShapes.arraySize; j++)
                {
                    var element = mmdShapes.GetArrayElementAtIndex(j);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("×", "削除"), GUILayout.Width(SmallButtonWidth))) removeMmd = j;
                        element.stringValue = EditorGUILayout.TextField(element.stringValue);
                        DrawSide(renderer, mesh, element.stringValue);
                        if (_isPreviewing) DrawTrySlider(renderer, mesh, element.stringValue);
                        else DrawCurrentValue(renderer, mesh, element.stringValue);
                    }

                    var warning = MmdWarning(mesh, element.stringValue, index, mmdOwner);
                    if (warning != null) EditorGUILayout.LabelField(warning, WarningStyle);
                }

                if (removeMmd.HasValue) mmdShapes.DeleteArrayElementAtIndex(removeMmd.Value);

                using (new EditorGUILayout.HorizontalScope())
                {
                    var mmdPath = mmdShapes.propertyPath;
                    ShapeDropdownButton(new GUIContent("＋ 追加"), shapeNames, "MMD シェイプキー",
                        name => AppendString(mmdPath, name), GUILayout.Width(60f));

                    using (new EditorGUI.DisabledScope(mesh == null))
                    {
                        foreach (var preset in MMDShapeNames.Presets)
                        {
                            var label = preset.Label;
                            if (preset.ShowSide) label += SideLabel(renderer, mesh, preset.Names);
                            if (GUILayout.Button(new GUIContent(label, string.Join(" / ", preset.Names)),
                                    EditorStyles.miniButton))
                            {
                                AddPreset(mmdShapes, preset, shapeNames);
                            }
                        }
                    }
                }

                // Targets
                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField(new GUIContent("追加するシェイプキー",
                    "MMD キーが 100 のとき、これらのキーがこの値になった見た目にします。途中の値では割合に応じて近づきます。"),
                    EditorStyles.boldLabel);

                if (targets.arraySize > 0)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(SmallButtonWidth + 4f);
                        EditorGUILayout.LabelField("シェイプキー", EditorStyles.miniLabel);
                        GUILayout.Label("値", EditorStyles.miniLabel, GUILayout.Width(150f));
                        GUILayout.Label(new GUIContent("現在値", "対象レンダラーの今の値（補正の基準）"), EditorStyles.miniLabel,
                            GUILayout.Width(ValueWidth));
                    }
                }

                var mmdNames = new HashSet<string>();
                for (var j = 0; j < mmdShapes.arraySize; j++) mmdNames.Add(mmdShapes.GetArrayElementAtIndex(j).stringValue);

                var seenTargets = new HashSet<string>();
                int? removeTarget = null;
                for (var j = 0; j < targets.arraySize; j++)
                {
                    var element = targets.GetArrayElementAtIndex(j);
                    var targetName = element.FindPropertyRelative(nameof(ShapeTarget.name));
                    var targetValue = element.FindPropertyRelative(nameof(ShapeTarget.value));

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("×", "削除"), GUILayout.Width(SmallButtonWidth))) removeTarget = j;
                        targetName.stringValue = EditorGUILayout.TextField(targetName.stringValue);

                        var namePath = targetName.propertyPath;
                        ShapeDropdownButton(new GUIContent("▼", "メッシュのシェイプキーから選ぶ"), shapeNames, "シェイプキー",
                            name => SetString(namePath, name), GUILayout.Width(SmallButtonWidth));

                        EditorGUI.BeginChangeCheck();
                        var value = EditorGUILayout.Slider(targetValue.floatValue, 0f, 100f, GUILayout.Width(150f));
                        if (EditorGUI.EndChangeCheck()) targetValue.floatValue = value;

                        DrawCurrentValue(renderer, mesh, targetName.stringValue);
                    }

                    var warning = TargetWarning(mesh, targetName.stringValue, mmdNames, seenTargets);
                    if (warning != null) EditorGUILayout.LabelField(warning, WarningStyle);
                }

                if (removeTarget.HasValue) targets.DeleteArrayElementAtIndex(removeTarget.Value);

                var targetsPath = targets.propertyPath;
                using (new EditorGUILayout.HorizontalScope())
                {
                    ShapeDropdownButton(new GUIContent("＋ シェイプキーを追加"), shapeNames, "シェイプキー",
                        name => AppendTarget(targetsPath, name, renderer), GUILayout.Width(150f));
                    GUILayout.FlexibleSpace();
                }

                // Import
                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PropertyField(importClip, new GUIContent("アニメーションから取り込み"));
                    using (new EditorGUI.DisabledScope(importClip.objectReferenceValue == null))
                    {
                        if (GUILayout.Button("取り込む", GUILayout.Width(70f)))
                        {
                            ImportClip(targets, importClip, renderer);
                        }
                    }
                }
            }

            return action;
        }

        private const float TrySliderWidth = 130f;

        /// <summary>
        /// A slider that temporarily moves the MMD blend shape on the renderer, so the corrected face shows in the
        /// Scene view. The value is restored by <see cref="TryWeights"/>.
        /// </summary>
        private static void DrawTrySlider(SkinnedMeshRenderer renderer, Mesh mesh, string shapeName)
        {
            var index = renderer != null && mesh != null && !string.IsNullOrEmpty(shapeName)
                ? mesh.GetBlendShapeIndex(shapeName)
                : -1;

            if (index < 0)
            {
                GUILayout.Space(TrySliderWidth + 4f);
                return;
            }

            EditorGUI.BeginChangeCheck();
            var value = EditorGUILayout.Slider(
                GUIContent.none, renderer.GetBlendShapeWeight(index), 0f, 100f, GUILayout.Width(TrySliderWidth));
            if (EditorGUI.EndChangeCheck()) TryWeights.Set(renderer, index, value);
        }

        private static void DrawCurrentValue(SkinnedMeshRenderer renderer, Mesh mesh, string shapeName)
        {
            var text = "";
            if (renderer != null && mesh != null && !string.IsNullOrEmpty(shapeName))
            {
                var index = mesh.GetBlendShapeIndex(shapeName);
                if (index >= 0) text = renderer.GetBlendShapeWeight(index).ToString("0.#");
            }

            GUILayout.Label(text, EditorStyles.miniLabel, GUILayout.Width(ValueWidth));
        }

        private static GUIStyle _sideStyle;

        private static GUIStyle SideStyle
        {
            get
            {
                if (_sideStyle != null) return _sideStyle;
                _sideStyle = new GUIStyle(EditorStyles.miniLabel);
                _sideStyle.normal.textColor = EditorGUIUtility.isProSkin ? new Color(0.6f, 0.6f, 0.6f) : new Color(0.45f, 0.45f, 0.45f);
                return _sideStyle;
            }
        }

        /// <summary>Which side of the model the blend shape moves, in faint text after the name.</summary>
        private void DrawSide(SkinnedMeshRenderer renderer, Mesh mesh, string shapeName)
        {
            if (renderer == null || mesh == null || string.IsNullOrEmpty(shapeName)) return;

            var index = mesh.GetBlendShapeIndex(shapeName);
            if (index < 0) return;

            var text = ShapeSide.Label(ShapeSide.Get(renderer, AvatarRoot((MMDFaceFix)target), index));
            if (text.Length > 0) GUILayout.Label(text, SideStyle, GUILayout.ExpandWidth(false));
        }

        /// <summary>The side moved by the first name of <paramref name="names"/> found on the mesh.</summary>
        private string SideLabel(SkinnedMeshRenderer renderer, Mesh mesh, string[] names)
        {
            if (renderer == null || mesh == null) return "";

            foreach (var name in names)
            {
                var index = mesh.GetBlendShapeIndex(name);
                if (index >= 0) return ShapeSide.Label(ShapeSide.Get(renderer, AvatarRoot((MMDFaceFix)target), index));
            }

            return "";
        }

        private static string MmdWarning(Mesh mesh, string name, int ruleIndex, Dictionary<string, int> mmdOwner)
        {
            if (string.IsNullOrEmpty(name)) return "⚠ 名前が空です";
            if (mesh != null && mesh.GetBlendShapeIndex(name) < 0) return "⚠ メッシュにありません（無視されます）";
            if (mmdOwner.TryGetValue(name, out var owner) && owner != ruleIndex)
            {
                return $"⚠ 先のルール（{owner + 1} 番目）でも使われています。先のルールだけが使われます";
            }
            return null;
        }

        private static string TargetWarning(Mesh mesh, string name, HashSet<string> mmdNames, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(name)) return "⚠ 名前が空です";
            if (mesh != null && mesh.GetBlendShapeIndex(name) < 0) return "⚠ メッシュにありません（無視されます）";
            if (mmdNames.Contains(name)) return "⚠ このルールの MMD シェイプキーそのものです（無視されます）";
            if (!seen.Add(name)) return "⚠ 同じシェイプキーが上にもあります（上の行が使われます）";
            return null;
        }

        private void AddRule()
        {
            var index = _rules.arraySize;
            _rules.arraySize++;
            var rule = _rules.GetArrayElementAtIndex(index);
            rule.FindPropertyRelative(nameof(FaceFixRule.name)).stringValue = $"ルール {index + 1}";
            rule.FindPropertyRelative(nameof(FaceFixRule.mmdShapes)).arraySize = 0;
            rule.FindPropertyRelative(nameof(FaceFixRule.targets)).arraySize = 0;
            rule.FindPropertyRelative(nameof(FaceFixRule.importClip)).objectReferenceValue = null;
            rule.FindPropertyRelative(nameof(FaceFixRule.foldout)).boolValue = true;
        }

        private static void AddPreset(SerializedProperty list, MMDShapeNames.Preset preset, string[] shapeNames)
        {
            var existing = new HashSet<string>();
            for (var i = 0; i < list.arraySize; i++) existing.Add(list.GetArrayElementAtIndex(i).stringValue);

            var available = new HashSet<string>(shapeNames);
            var added = 0;
            foreach (var name in preset.Names)
            {
                if (!available.Contains(name) || !existing.Add(name)) continue;
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = name;
                added++;
            }

            if (added == 0)
            {
                EditorUtility.DisplayDialog("MMD Face Fix",
                    $"「{preset.Label}」のシェイプキーで、メッシュにあって未追加のものはありませんでした。\n\n対象: {string.Join(" / ", preset.Names)}",
                    "OK");
                list.serializedObject.ApplyModifiedProperties();
                GUIUtility.ExitGUI();
            }
        }

        private void ImportClip(SerializedProperty targets, SerializedProperty importClip, SkinnedMeshRenderer renderer)
        {
            var clip = importClip.objectReferenceValue as AnimationClip;
            if (clip == null) return;

            var bindings = AnimationUtility.GetCurveBindings(clip)
                .Where(b => b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith(BlendShapePrefix))
                .ToList();

            if (bindings.Count == 0)
            {
                EditorUtility.DisplayDialog("MMD Face Fix", $"「{clip.name}」には blendShape のカーブがありません。", "OK");
                serializedObject.ApplyModifiedProperties();
                GUIUtility.ExitGUI();
                return;
            }

            // Prefer the curves for the target renderer; if none match its path, use all blend shape curves.
            var note = "";
            if (renderer != null)
            {
                var root = AvatarRoot((MMDFaceFix)target);
                var path = AnimationUtility.CalculateTransformPath(renderer.transform, root);
                var matched = bindings.Where(b => b.path == path).ToList();
                if (matched.Count > 0)
                {
                    bindings = matched;
                }
                else
                {
                    note = $"\n\n（対象レンダラーのパス「{path}」のカーブが無いため、すべての blendShape カーブを取り込みます）";
                }
            }

            var entries = new List<(string name, float value)>();
            var seen = new HashSet<string>();
            foreach (var binding in bindings)
            {
                var name = binding.propertyName.Substring(BlendShapePrefix.Length);
                if (!seen.Add(name)) continue;

                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                entries.Add((name, curve != null ? curve.Evaluate(0f) : 0f));
            }

            var message = $"「{clip.name}」から {entries.Count} 個のシェイプキーを取り込みます。\n";
            if (targets.arraySize > 0)
            {
                message += $"今の追加するシェイプキー（{targets.arraySize} 行）は消えて、アニメーションの内容に置き換わります。（Ctrl+Z で元に戻せます）\n";
            }
            message += "\nよろしいですか？" + note;

            if (EditorUtility.DisplayDialog("アニメーションから取り込み", message, "取り込む", "キャンセル"))
            {
                targets.arraySize = entries.Count;
                for (var i = 0; i < entries.Count; i++)
                {
                    var element = targets.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative(nameof(ShapeTarget.name)).stringValue = entries[i].name;
                    element.FindPropertyRelative(nameof(ShapeTarget.value)).floatValue = entries[i].value;
                }

                // The values are copied; the clip is no longer needed.
                importClip.objectReferenceValue = null;
            }

            serializedObject.ApplyModifiedProperties();
            GUIUtility.ExitGUI();
        }

        private void AppendString(string listPath, string value)
        {
            serializedObject.Update();
            var list = serializedObject.FindProperty(listPath);
            if (list == null) return;

            for (var i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).stringValue == value) return;
            }

            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).stringValue = value;
            serializedObject.ApplyModifiedProperties();
        }

        private void SetString(string propertyPath, string value)
        {
            serializedObject.Update();
            var property = serializedObject.FindProperty(propertyPath);
            if (property == null) return;

            property.stringValue = value;
            serializedObject.ApplyModifiedProperties();
        }

        private void AppendTarget(string listPath, string name, SkinnedMeshRenderer renderer)
        {
            serializedObject.Update();
            var list = serializedObject.FindProperty(listPath);
            if (list == null) return;

            list.arraySize++;
            var element = list.GetArrayElementAtIndex(list.arraySize - 1);
            element.FindPropertyRelative(nameof(ShapeTarget.name)).stringValue = name;

            // Start from the current value, so adding a row changes nothing until the value is edited.
            var value = 0f;
            var mesh = renderer != null ? renderer.sharedMesh : null;
            if (mesh != null)
            {
                var index = mesh.GetBlendShapeIndex(name);
                if (index >= 0) value = renderer.GetBlendShapeWeight(index);
            }

            element.FindPropertyRelative(nameof(ShapeTarget.value)).floatValue = value;
            serializedObject.ApplyModifiedProperties();
        }

        private static void ShapeDropdownButton(GUIContent content, string[] shapeNames, string title,
            Action<string> onSelected, params GUILayoutOption[] options)
        {
            using (new EditorGUI.DisabledScope(shapeNames.Length == 0))
            {
                var rect = GUILayoutUtility.GetRect(content, EditorStyles.miniButton, options);
                if (GUI.Button(rect, content, EditorStyles.miniButton))
                {
                    new ShapeDropdown(shapeNames, title, onSelected).Show(rect);
                }
            }
        }

        private static Transform AvatarRoot(MMDFaceFix component)
        {
            var descriptor = component.GetComponentInParent<VRCAvatarDescriptor>(true);
            return descriptor != null ? descriptor.transform : component.transform.root;
        }

        private static SkinnedMeshRenderer FindFaceRenderer(MMDFaceFix component)
        {
            var descriptor = component.GetComponentInParent<VRCAvatarDescriptor>(true);
            if (descriptor == null) return null;

            if (descriptor.VisemeSkinnedMesh != null) return descriptor.VisemeSkinnedMesh;

            return descriptor.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .FirstOrDefault(r => r.name == "Body" && r.sharedMesh != null);
        }

        /// <summary>A searchable list of the mesh's blend shapes.</summary>
        private sealed class ShapeDropdown : AdvancedDropdown
        {
            private readonly string[] _names;
            private readonly string _title;
            private readonly Action<string> _onSelected;

            public ShapeDropdown(string[] names, string title, Action<string> onSelected)
                : base(new AdvancedDropdownState())
            {
                _names = names;
                _title = title;
                _onSelected = onSelected;
                minimumSize = new Vector2(260f, 320f);
            }

            protected override AdvancedDropdownItem BuildRoot()
            {
                var root = new AdvancedDropdownItem(_title);
                for (var i = 0; i < _names.Length; i++)
                {
                    root.AddChild(new AdvancedDropdownItem(_names[i]) { id = i });
                }
                return root;
            }

            protected override void ItemSelected(AdvancedDropdownItem item)
            {
                if (item.id >= 0 && item.id < _names.Length) _onSelected(_names[item.id]);
            }
        }
    }
}
