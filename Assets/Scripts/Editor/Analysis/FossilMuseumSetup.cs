using System;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Explicit, undoable hookup of a placed Canvas to the existing analysis system.</summary>
public static class FossilMuseumSetup
{
    public const string PresentationPath = "Assets/Settings/Analysis/FossilAnalysisSettings.asset";
    [MenuItem("Tools/FossilAR/Prepara analisi fossili 3D")]
    [MenuItem("Tools/FossilAR/Collega Canvas analisi")]
    public static void AddToScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Esci da Play Mode."); return; }
        try
        {
            var scene = SceneManager.GetActiveScene();
            var views = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FossilMuseumView>(true)).ToArray();
            if (views.Length != 1) throw new InvalidOperationException("Trascina in scena una sola istanza di " + FossilCanvasBuilder.PrefabPath + ", poi ripeti il comando.");
            Connect(scene, views[0]);
            Debug.Log("FOSSIL_CANVAS_CONNECTED: Canvas collegato al sistema IA esistente. Provider, prompt e fossili conservati. Salva la scena; Ctrl+Z annulla.");
        }
        catch (Exception e) { Debug.LogException(e); }
    }
    public static void Connect(Scene scene, FossilMuseumView view)
    {
        var origins = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<XROrigin>(true)).ToArray();
        var scanners = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FossilModelScanner>(true)).ToArray();
        if (origins.Length != 1 || !origins[0].Camera || scanners.Length != 1)
            throw new InvalidOperationException("Serve un solo XR Origin con Camera e il sistema FossilAnalysis esistente.");
        var origin = origins[0]; var scanner = scanners[0]; var go = scanner.gameObject;
        var hands = origin.GetComponentsInChildren<NearFarInteractor>(true);
        var right = hands.SingleOrDefault(h => h.GetComponentsInParent<Transform>().Any(t => t.name == "Right Controller"));
        if (hands.Length != 2 || !right) throw new InvalidOperationException("Servono i due Near-Far Interactor del rig Museum.");
        var systems = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EventSystem>(true)).ToArray();
        if (systems.Length > 1) throw new InvalidOperationException("EventSystem duplicati: conservarne uno prima del collegamento.");
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Collega Canvas analisi");
        var preview = go.GetComponent<FossilMuseumPreview>() ?? Undo.AddComponent<FossilMuseumPreview>(go);
        Undo.RecordObjects(new UnityEngine.Object[] { preview, scanner, view, view.canvas, view.transform, go.transform }, "Collega Canvas e rig");
        if (view.transform.parent != go.transform) Undo.SetTransformParent(view.transform, go.transform, "Canvas sotto FossilAnalysis");
        view.transform.localPosition = Vector3.zero; view.transform.localRotation = Quaternion.identity; view.transform.localScale = Vector3.one * .001f;
        var oldDocument = go.GetComponent<UIDocument>(); if (oldDocument) Undo.DestroyObjectImmediate(oldDocument);
        var oldRenderer = go.GetComponent<UIRenderer>(); if (oldRenderer) Undo.DestroyObjectImmediate(oldRenderer);
        scanner.resultUI = preview; scanner.hands = hands.Cast<XRBaseInteractor>().ToArray();
        if (!scanner.presentation) scanner.presentation = AssetDatabase.LoadAssetAtPath<FossilAnalysisSettings>(PresentationPath);
        preview.view = view; preview.scanner = scanner; preview.centerEye = origin.Camera.transform;
        var caster = right.GetComponentInChildren<CurveInteractionCaster>(true);
        preview.rightController = caster ? caster.castOrigin : right.transform;
        preview.distance = 1.5f; preview.panelScale = 1;
        preview.attachments = origin.GetComponentsInChildren<InteractionAttachController>(true);
        view.canvas.worldCamera = origin.Camera;
        var module = ConfigureXRUI(scene, systems.SingleOrDefault());
        preview.Recenter();
        foreach (var item in new UnityEngine.Object[] { preview, scanner, view, view.canvas, view.transform, go.transform, module })
        { EditorUtility.SetDirty(item); PrefabUtility.RecordPrefabInstancePropertyModifications(item); }
        EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group);
    }

    internal static XRUIInputModule ConfigureXRUI(Scene scene, EventSystem system)
    {
        if (!system)
        {
            var eventGo = new GameObject("XR UI EventSystem", typeof(EventSystem));
            SceneManager.MoveGameObjectToScene(eventGo, scene);
            Undo.RegisterCreatedObjectUndo(eventGo, "Crea EventSystem XR");
            system = eventGo.GetComponent<EventSystem>();
        }
        var module = system.GetComponent<XRUIInputModule>() ?? Undo.AddComponent<XRUIInputModule>(system.gameObject);
        Undo.RecordObject(module, "Configura input Canvas XR");
        foreach (var other in system.GetComponents<BaseInputModule>())
        {
            if (other == module || !other.enabled) continue;
            Undo.RecordObject(other, "Disabilita input UI duplicato");
            other.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(other);
        }
        module.enabled = true;
        module.enableXRInput = true;
        module.enableMouseInput = true;
        module.enableTouchInput = module.enableGamepadInput = module.enableJoystickInput = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(module);
        return module;
    }
}
