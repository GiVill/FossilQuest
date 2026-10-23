using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace FossilRevive.Diagnostics
{
    [InitializeOnLoad]
    internal static class LinkDiagnosticsEditor
    {
        private const string Menu = "Tools/Link Diagnostics/";
        private const string EnabledKey = "FossilRevive.LinkDiagnostics.Enabled";
        private const string FolderKey = "FossilRevive.LinkDiagnostics.Folder";
        private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        static LinkDiagnosticsEditor()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.quitting += StopMonitor;
        }

        [MenuItem(Menu + "Record on Play")]
        private static void Toggle() => EditorPrefs.SetBool(EnabledKey, !EditorPrefs.GetBool(EnabledKey, false));

        [MenuItem(Menu + "Record on Play", true)]
        private static bool ToggleValidate()
        {
            UnityEditor.Menu.SetChecked(Menu + "Record on Play", EditorPrefs.GetBool(EnabledKey, false));
            return true;
        }

        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                StopMonitor();
                SessionState.SetString(FolderKey, "");
                if (EditorPrefs.GetBool(EnabledKey, false)) StartMonitor();
            }
            else if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string folder = SessionState.GetString(FolderKey, "");
                if (string.IsNullOrEmpty(folder)) return;
                var recorder = new GameObject("Link Diagnostics (Play only)").AddComponent<LinkDiagnosticsRecorder>();
                UnityEngine.Object.DontDestroyOnLoad(recorder.gameObject);
                recorder.Begin(folder);
            }
            else if (state == PlayModeStateChange.EnteredEditMode) StopMonitor();
        }

        private static void StartMonitor()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) return;
            string folder = Path.Combine(Root, "Logs", "LinkDiagnostics",
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(folder);
                SessionState.SetString(FolderKey, folder);
                string script = Path.Combine(Root, "Tools", "LinkDiagnostics", "Watch-Link.ps1");
                string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    "WindowsPowerShell", "v1.0", "powershell.exe");
                var start = new ProcessStartInfo(shell,
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File " + Quote(script) +
                    " -OutputDirectory " + Quote(folder) + " -UnityProcessId " + Process.GetCurrentProcess().Id)
                { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Root };
                using (Process.Start(start)) { }
                Debug.Log("Link diagnostics: recording to " + folder);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Link host monitor could not start: " + exception.GetType().Name +
                    ". Unity logging will still be attempted.");
            }
        }

        private static string Quote(string argument) => "\"" + argument + "\"";

        [MenuItem(Menu + "Mark problem now")]
        private static void Mark()
        {
            var recorder = UnityEngine.Object.FindFirstObjectByType<LinkDiagnosticsRecorder>();
            if (recorder) recorder.Mark();
            string folder = SessionState.GetString(FolderKey, "");
            if (Directory.Exists(folder))
                File.AppendAllText(Path.Combine(folder, "markers.txt"), DateTime.UtcNow.ToString("O") + Environment.NewLine);
        }

        [MenuItem(Menu + "Open latest recording")]
        private static void OpenFolder()
        {
            string folder = SessionState.GetString(FolderKey, "");
            if (!Directory.Exists(folder)) folder = Path.Combine(Root, "Logs", "LinkDiagnostics");
            Directory.CreateDirectory(folder);
            EditorUtility.RevealInFinder(folder);
        }

        [MenuItem(Menu + "Stop host monitor")]
        private static void StopMonitor()
        {
            string folder = SessionState.GetString(FolderKey, "");
            if (!Directory.Exists(folder)) return;
            try { File.WriteAllText(Path.Combine(folder, "stop.request"), DateTime.UtcNow.ToString("O")); }
            catch (IOException) { }
        }
    }
}
