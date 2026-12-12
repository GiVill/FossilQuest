using FossilAR.AI;
using UnityEditor;
using UnityEngine;

namespace FossilAR.Editor.AI
{
    [CustomEditor(typeof(LLMManager))]
    public sealed class LLMManagerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            var config = serializedObject.FindProperty("settings");
            var manager = (LLMManager)target;
            using (new EditorGUI.DisabledScope(manager.IsBusy))
            {
                EditorGUILayout.PropertyField(config.FindPropertyRelative("systemPrompt"), new GUIContent("System Prompt"));
                EditorGUILayout.PropertyField(config.FindPropertyRelative("groqModel"), new GUIContent("Modello Groq"));
            }
            serializedObject.ApplyModifiedProperties();
            if (!manager.GetComponent<GroqClient>())
            {
                EditorGUILayout.HelpBox("Il client Groq viene aggiunto automaticamente in Play Mode.", MessageType.Info);
                using (new EditorGUI.DisabledScope(Application.isPlaying))
                    if (GUILayout.Button("Aggiungi client Groq"))
                        Undo.AddComponent<GroqClient>(manager.gameObject);
            }
            using (new EditorGUI.DisabledScope(!Application.isPlaying || manager.IsBusy))
            {
                string key = manager.Settings.SessionGroqKey;
                string edited = EditorGUILayout.PasswordField("Chiave Groq (solo sessione)", key);
                if (edited != key) manager.Settings.SessionGroqKey = edited;
            }
            EditorGUILayout.HelpBox("La chiave di sessione vale per le risposte e la trascrizione. Puoi usare anche GROQ_API_KEY o il file locale configurato dal menu Tools > FossilAR > Configura chiavi IA.", MessageType.Info);
            using (new EditorGUI.DisabledScope(!Application.isPlaying || manager.IsBusy || !manager.isActiveAndEnabled))
                if (GUILayout.Button("Test Groq (solo testo)")) manager.TestTextOnly();
            EditorGUILayout.HelpBox(manager.LastDiagnostic, MessageType.Info);
            EditorGUILayout.LabelField(manager.LastRequestStatistics, EditorStyles.wordWrappedMiniLabel);
            if (manager.IsBusy) Repaint();
        }
    }
}
