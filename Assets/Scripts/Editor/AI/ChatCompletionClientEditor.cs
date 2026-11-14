using UnityEditor;

[CustomEditor(typeof(ChatCompletionClient), true)]
public sealed class ChatCompletionClientEditor : Editor
{
    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("Trasporto solo testo. Provider, modelli, thinking, token e API key si configurano nel LLM Manager sullo stesso oggetto.", MessageType.Info);
    }
}
