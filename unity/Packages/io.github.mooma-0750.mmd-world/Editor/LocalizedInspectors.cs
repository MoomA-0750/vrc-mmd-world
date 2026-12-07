using MmdWorld.L10n;
using UnityEditor;

namespace MmdWorld.EditorTools
{
    /// <summary>設定と曲の Inspector。項目名と説明を、辞書の field.型.項目 から出す。</summary>
    public abstract class LocalizedInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var property = serializedObject.GetIterator();
            for (bool children = true; property.NextVisible(children); children = false)
            {
                if (property.name == "m_Script") continue;
                EditorGUILayout.PropertyField(property, L.Content("field." + target.GetType().Name + "." + property.name), true);
            }
            serializedObject.ApplyModifiedProperties();
        }
    }

    [CustomEditor(typeof(MmdWorldSettings))]
    sealed class MmdWorldSettingsInspector : LocalizedInspector { }

    [CustomEditor(typeof(DanceSong)), CanEditMultipleObjects]
    sealed class DanceSongInspector : LocalizedInspector { }
}
