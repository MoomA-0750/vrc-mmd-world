using MmdWorld.L10n;
using UnityEditor;
using UnityEditor.AssetImporters;

namespace MmdWorld.Vmd
{
    /// <summary>.vmd の取り込みの設定の Inspector。項目名と説明を、辞書の field.VmdImporter.* から出す。</summary>
    [CustomEditor(typeof(VmdImporter)), CanEditMultipleObjects]
    sealed class VmdImporterEditor : ScriptedImporterEditor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            foreach (var name in new[] { "armAngle", "scale", "importMorphs", "faceMeshPath" })
                EditorGUILayout.PropertyField(serializedObject.FindProperty(name), L.Content("field.VmdImporter." + name));
            serializedObject.ApplyModifiedProperties();
            ApplyRevertGUI();
        }
    }
}
