using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace FossilAR.Editor.AI
{
    /// <summary>
    /// Simple Unity Editor window for configuring local Groq and Azure Speech keys
    /// before building the Quest APK, without hand-editing JSON files or exposing keys in VR.
    /// </summary>
    public sealed class AICredentialsWindow : EditorWindow
    {
        private const string LocalDir = "Assets/Resources/Local";
        private const string GroqFilePath = LocalDir + "/GroqCredentials.json";

        private string groqKey = string.Empty;
        private string azureKey = string.Empty;
        private bool showKeys;
        private string feedback = string.Empty;

        [MenuItem("Tools/FossilAR/Configura chiavi IA")]
        public static void Open()
        {
            var window = GetWindow<AICredentialsWindow>(utility: false, title: "Chiavi IA · Fossil Quest");
            window.minSize = new Vector2(480f, 290f);
            window.LoadExistingKeys();
            window.Show();
        }

        private void OnEnable()
        {
            LoadExistingKeys();
        }

        private void LoadExistingKeys()
        {
            groqKey = ReadJsonField(GroqFilePath, "apiKey");
            azureKey = ReadJsonField(GroqFilePath, "azureSpeechKey");
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Configurazione locale chiavi IA", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Inserisci qui le chiavi Groq e Azure Speech prima di creare la build Quest. Il file Assets/Resources/Local/GroqCredentials.json è escluso da Git e letto automaticamente da LLMManager e dalla bacheca Impostazioni.",
                MessageType.Info);

            EditorGUILayout.Space(6);
            DrawKeyField("Groq API Key (Chat + Voce STT)", ref groqKey, "GROQ_API_KEY");
            DrawKeyField("Azure Speech Key · France Central (Voce Isabella)", ref azureKey, "AZURE_SPEECH_KEY");

            EditorGUILayout.Space(6);
            showKeys = EditorGUILayout.ToggleLeft("Mostra chiavi in chiaro", showKeys);

            EditorGUILayout.Space(10);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Salva chiavi locali", GUILayout.Height(30)))
                    SaveKeys();

                if (GUILayout.Button("Ricarica", GUILayout.Width(96), GUILayout.Height(30)))
                {
                    LoadExistingKeys();
                    feedback = "Valori ricaricati dal file locale.";
                }

                if (GUILayout.Button("Svuota locali", GUILayout.Width(116), GUILayout.Height(30)))
                {
                    if (EditorUtility.DisplayDialog("Svuota chiavi locali",
                        "Rimuovere le chiavi salvate in Assets/Resources/Local/GroqCredentials.json?", "Rimuovi", "Annulla"))
                    {
                        groqKey = azureKey = string.Empty;
                        SaveKeys();
                        feedback = "Chiavi locali svuotate.";
                    }
                }
            }

            if (!string.IsNullOrEmpty(feedback))
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox(feedback, MessageType.None);
            }
        }

        private void DrawKeyField(string label, ref string value, string envName)
        {
            bool hasEnv = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(envName));
            bool hasLocal = !string.IsNullOrWhiteSpace(value);
            string status = hasEnv ? "Ambiente attivo" : (hasLocal ? "Configurata" : "Mancante");

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                var prevColor = GUI.color;
                GUI.color = (hasEnv || hasLocal) ? new Color(0.55f, 0.85f, 0.45f) : new Color(0.95f, 0.70f, 0.40f);
                EditorGUILayout.LabelField(status, EditorStyles.miniBoldLabel, GUILayout.Width(110));
                GUI.color = prevColor;
            }

            value = showKeys
                ? EditorGUILayout.TextField(value ?? string.Empty)
                : EditorGUILayout.PasswordField(value ?? string.Empty);

            EditorGUILayout.Space(4);
        }

        private void SaveKeys()
        {
            Directory.CreateDirectory(LocalDir);

            var groqObj = new JObject
            {
                ["apiKey"] = (groqKey ?? string.Empty).Trim(),
                ["azureSpeechKey"] = (azureKey ?? string.Empty).Trim()
            };
            File.WriteAllText(GroqFilePath, groqObj.ToString());

            AssetDatabase.Refresh();
            feedback = "Chiavi salvate in Assets/Resources/Local/GroqCredentials.json.";
        }

        private static string ReadJsonField(string path, string field)
        {
            if (!File.Exists(path)) return string.Empty;
            try
            {
                var token = JObject.Parse(File.ReadAllText(path))[field];
                return token != null && token.Type == JTokenType.String ? token.Value<string>() : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
