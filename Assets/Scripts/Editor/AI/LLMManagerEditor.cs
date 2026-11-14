using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(LLMManager))]
public sealed class LLMManagerEditor : Editor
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
            EditorGUILayout.PropertyField(config.FindPropertyRelative("provider"));
            AIProvider provider = (AIProvider)config.FindPropertyRelative("provider").intValue;
            if (provider == AIProvider.GoogleAIStudio || provider == AIProvider.GroqFast)
            {
                EditorGUILayout.PropertyField(config.FindPropertyRelative(provider == AIProvider.GoogleAIStudio ? "googleModel" : "groqModel"), new GUIContent("Model"));
                if (provider == AIProvider.GoogleAIStudio)
                {
                    EditorGUILayout.PropertyField(config.FindPropertyRelative("thinkingMode"));
                    EditorGUILayout.PropertyField(config.FindPropertyRelative("maxOutputTokens"));
                }
            }
        }
        serializedObject.ApplyModifiedProperties();
        var groq = manager.GetComponent<GroqClient>();
        var google = manager.GetComponent<GoogleAIStudioClient>();
        if (!groq || !google)
        {
            EditorGUILayout.HelpBox("Mancano i trasporti IA. In Play vengono aggiunti automaticamente se mancanti.", MessageType.Info);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
                if (GUILayout.Button("Configura client Google AI Studio e Groq"))
                {
                    Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Configura client IA");
                    if (!groq) groq = Undo.AddComponent<GroqClient>(manager.gameObject);
                    if (!google) google = Undo.AddComponent<GoogleAIStudioClient>(manager.gameObject);
                    Undo.CollapseUndoOperations(group);
                }
        }
        AIProvider selected = manager.Settings.provider;
        using (new EditorGUI.DisabledScope(!Application.isPlaying || manager.IsBusy ||
            (selected != AIProvider.GoogleAIStudio && selected != AIProvider.GroqFast)))
        {
            string key = manager.Settings.GetSessionApiKey(selected);
            string edited = EditorGUILayout.PasswordField("API Key (solo sessione)", key);
            if (edited != key) manager.Settings.SetApiKey(selected, edited);
        }
        EditorGUILayout.HelpBox("Configurazione unica in LLM Manager. La chiave temporanea non viene salvata; altrimenti si usano le variabili d'ambiente e poi Resources/Local (solo prototipo privato). Guida: Docs/Setup/AIConfiguration.md.", MessageType.Info);
        if (selected == AIProvider.GoogleAIStudio && GUILayout.Button("Apri utilizzo e limiti Google AI Studio"))
            Application.OpenURL("https://aistudio.google.com/usage");
        using (new EditorGUI.DisabledScope(!Application.isPlaying || manager.IsBusy || !manager.isActiveAndEnabled))
            if (GUILayout.Button("Test provider selezionato - solo testo")) manager.TestTextOnly();
        EditorGUILayout.HelpBox(manager.LastDiagnostic, MessageType.Info);
        EditorGUILayout.LabelField(manager.LastRequestStatistics, EditorStyles.wordWrappedMiniLabel);
        if (manager.IsBusy) Repaint();
    }
}
