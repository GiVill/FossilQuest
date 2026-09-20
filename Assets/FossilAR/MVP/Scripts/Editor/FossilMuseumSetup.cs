using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

public static class FossilMuseumSetup
{
    public const string Folder = "Assets/UI/FossilMuseum/";

    [MenuItem("FossilRevive/UI/Aggiungi anteprima alla scena")]
    [MenuItem("FossilRevive/UI/Collega foto e controller")]
    public static void AddToScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Esci da Play prima di aggiungere l'anteprima.");
            return;
        }
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var existing = Object.FindObjectsByType<FossilMuseumPreview>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(item => item.gameObject.scene == scene);
        var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Folder + "FossilMuseum.uxml");
        var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Folder + "FossilMuseum.tss");
        if (!tree || !theme)
        {
            Debug.LogError("Attendi l'importazione di FossilMuseum.uxml e FossilMuseum.tss e controlla la Console.");
            return;
        }
        var eye = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(item => item.gameObject.scene == scene && item.name == "CenterEyeAnchor");
        if (!eye)
        {
            Debug.LogError("Apri una copia della scena con il Camera Rig: manca CenterEyeAnchor.");
            return;
        }
        var capture = Object.FindObjectsByType<FossilPhotoCapture>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(item => item.gameObject.scene == scene);
        var rig = eye.GetComponentInParent<OVRCameraRig>();
        var controller = rig ? (rig.rightControllerAnchor ? rig.rightControllerAnchor :
            rig.transform.Find("TrackingSpace/RightHandAnchor/RightControllerAnchor")) : null;
        if (!capture || !rig || !controller)
        {
            Debug.LogError("La scena deve contenere PhotoCapture e il Camera Rig Meta con RightControllerAnchor.");
            return;
        }
        var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(Folder + "FossilMuseumPanel.asset");
        if (!settings)
        {
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = theme;
            // Unity 6.3 field names, verified against the installed XRI World Space UI sample.
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("m_RenderMode").intValue = 1;
            serialized.FindProperty("m_PixelsPerUnit").floatValue = 1000;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(settings, Folder + "FossilMuseumPanel.asset");
            AssetDatabase.SaveAssets();
        }
        // Reconfigure existing assets too: the ray-to-panel mapping uses these dimensions.
        var panelConfiguration = new SerializedObject(settings);
        panelConfiguration.FindProperty("m_RenderMode").intValue = 1;
        panelConfiguration.FindProperty("m_PixelsPerUnit").floatValue = 1000;
        panelConfiguration.ApplyModifiedPropertiesWithoutUndo();
        settings.themeStyleSheet = theme;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Aggiungi anteprima FossilRevive");
        var go = existing ? existing.gameObject : new GameObject("FossilMuseum UI");
        if (!existing) Undo.RegisterCreatedObjectUndo(go, "Crea interfaccia");
        var document = go.GetComponent<UIDocument>();
        if (!document) document = Undo.AddComponent<UIDocument>(go);
        Undo.RecordObject(document, "Configura documento risultato");
        document.panelSettings = settings;
        document.visualTreeAsset = tree;
        document.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Fixed;
        document.worldSpaceSize = new Vector2(1200, 720);
        document.pivot = Pivot.Center;
        document.pivotReferenceSize = PivotReferenceSize.Layout;
        var preview = existing ? existing : Undo.AddComponent<FossilMuseumPreview>(go);
        Undo.RecordObject(preview, "Collega foto e controller");
        preview.centerEye = eye;
        preview.rightController = controller;
        preview.capture = capture;
        Undo.RecordObject(go.transform, "Centra pannello");
        go.transform.localScale = Vector3.one;
        preview.Recenter();
        Undo.RecordObject(capture, "Collega pannello e riattiva scatto");
        capture.resultUI = preview;
        capture.enabled = true;
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = go;
        Debug.Log("Interfaccia collegata. Salva e avvia Play: A scatta, grilletto destro seleziona, stick scorre, B chiude, X centra. Il pannello si apre solo dopo la foto.", go);
    }
}

public sealed class FossilMuseumPreviewWindow : EditorWindow
{
    private FossilMuseumView view;
    [SerializeField] private Texture previewImage;

    [MenuItem("FossilRevive/UI/Apri anteprima desktop")]
    public static void Open()
    {
        var window = GetWindow<FossilMuseumPreviewWindow>();
        window.titleContent = new GUIContent("FossilRevive UI");
        window.minSize = new Vector2(700, 450);
        window.Show();
    }

    public void CreateGUI()
    {
        view?.Dispose();
        rootVisualElement.Clear();
        rootVisualElement.style.backgroundColor = new Color(0.035f, 0.055f, 0.065f);
        var imageField = new UnityEditor.UIElements.ObjectField("Immagine di prova (solo editor)")
        {
            objectType = typeof(Texture), allowSceneObjects = false, value = previewImage
        };
        imageField.RegisterValueChangedCallback(evt =>
        {
            previewImage = evt.newValue as Texture;
            view?.ShowResult(previewImage, previewImage ? previewImage.name : "Reperto selezionato",
                "Osserviamo insieme il contenuto selezionato. Scegli una domanda per approfondire.");
        });
        rootVisualElement.Add(imageField);
        var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(FossilMuseumSetup.Folder + "FossilMuseum.uxml");
        if (!tree) { rootVisualElement.Add(new Label("Attendi l'importazione dei file UI e riapri questa finestra.")); return; }
        var scroll = new ScrollView(ScrollViewMode.VerticalAndHorizontal);
        scroll.style.flexGrow = 1;
        rootVisualElement.Add(scroll);
        var container = new VisualElement();
        tree.CloneTree(container);
        scroll.Add(container);
        view = new FossilMuseumView(container, () => view.AnimateEntrance());
        view.ShowResult(previewImage, previewImage ? previewImage.name : "Reperto selezionato",
            "Osserviamo insieme il contenuto selezionato. Scegli una domanda per approfondire.");
    }

    private void OnDisable() { view?.Dispose(); view = null; }
}
