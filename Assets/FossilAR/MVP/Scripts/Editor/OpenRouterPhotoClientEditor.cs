using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(OpenRouterPhotoClient))]
public sealed class OpenRouterPhotoClientEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Configura la chiave locale in Assets/Resources/Local/OpenRouterCredentials.json, escluso dal repository. Il campo sotto vale solo durante Play. Nel prototipo la configurazione locale viene inclusa nelle build: conserva la build per uso privato. Guida: Docs/SetupOtherPC.md.", MessageType.Info);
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
