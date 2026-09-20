using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(OpenRouterPhotoClient))]
public sealed class OpenRouterPhotoClientEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("La chiave persistente si inserisce in ApiKeyInCode nel file OpenRouterPhotoClient.cs. Il campo sotto e una sostituzione temporanea facoltativa durante Play. La chiave nel codice viene inclusa nelle build: non pubblicare sorgenti o build che la contengono.", MessageType.Info);
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            var client = (OpenRouterPhotoClient)target;
            client.ApiKey = EditorGUILayout.PasswordField("API Key (solo Play)", client.ApiKey);
            using (new EditorGUI.DisabledScope(client.IsBusy || !client.isActiveAndEnabled))
            {
                if (GUILayout.Button("Test OpenRouter - solo testo")) client.TestTextOnly();
            }
            EditorGUILayout.HelpBox(client.LastDiagnostic, MessageType.Info);
            if (client.IsBusy) Repaint();
        }
    }
}
