using System;
using System.Collections.Generic;
using System.Linq;
using FossilAR.Exhibition;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Object = UnityEngine.Object;

internal static class MuseumQuizSetup
{
    private const string Operation = "Collega quiz con targhette";
    private const string Models = "Assets/Models/02_Museo/";
    private const string DataPath = Models + "Targhette/Quiz_Targhette.json";
    private const string PrefabPath = "Assets/Prefabs/Exhibition/MuseumLabelCard.prefab";
    private const string ControllerNode = "Quiz con targhette";

    // Populated by Unity's JSON serializer.
#pragma warning disable 0649
    [Serializable]
    private sealed class QuizFile
    {
        public int versione;
        public StationData[] postazioni;
    }

    [Serializable]
    private sealed class StationData
    {
        public string id, banco, quizAnchor, specimenSocket, labelSocket, labelChoices, idRispostaCorretta, modelloEsposizione;
        public string[] labelSpawns;
        public bool mescolaOpzioni;
        public LabelData[] opzioni;
    }

    [Serializable]
    private sealed class LabelData
    {
        public string id, titolo, glb;
    }
#pragma warning restore 0649

    private sealed class Binding
    {
        internal StationData Data;
        internal Transform Root, Specimen, Label;
        internal Transform[] Spawns;
        internal GameObject DisplayModel;
        internal GameObject[] CardModels;
        internal Renderer[] Feedback;
    }

    [MenuItem("Tools/FossilAR/Collega quiz con targhette")]
    private static void ConnectActiveScene()
    {
        try
        {
            Debug.Log(Connect(SceneManager.GetActiveScene()));
        }
        catch (Exception error)
        {
            Debug.LogException(error);
        }
    }

    internal static string Connect(Scene scene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null ||
            scene.path != "Assets/Scenes/Museum.unity" || !scene.isLoaded)
            throw new InvalidOperationException("Apri Museum fuori da Play Mode e Prefab Mode.");

        var roots = scene.GetRootGameObjects();
        var progress = Find<MuseumProgress>(roots).Single();
        var scanner = Find<FossilModelScanner>(roots).Single();
        var manager = Find<XRInteractionManager>(roots).Single();
        var catalog = progress.Catalog;
        if (!catalog || !scanner.resultUI || scanner.hands.Length == 0 || scanner.hands.Any(hand => !hand) ||
            scanner.hands.Any(hand => (hand.interactionLayers.value & 1) == 0))
            throw new InvalidOperationException("Servono il catalogo, lo scanner e le mani XR con il layer di interazione Default.");
        int grabbable = LayerMask.NameToLayer("Grabbable");
        if (grabbable < 0)
            throw new InvalidOperationException("Layer fisico Grabbable mancante.");

        catalog.Validate();
        var input = AssetDatabase.LoadAssetAtPath<TextAsset>(DataPath);
        var file = input ? JsonUtility.FromJson<QuizFile>(input.text) : null;
        if (file?.versione != 1 || file.postazioni == null ||
            file.postazioni.Length != catalog.Entries.Count ||
            !file.postazioni.Select(data => data.id).ToHashSet(StringComparer.Ordinal)
                .SetEquals(catalog.Entries.Select(entry => entry.SocketId)))
            throw new InvalidOperationException("Le postazioni del JSON devono coincidere con gli ID del catalogo.");

        var nodes = Find<Transform>(roots);
        var bindings = file.postazioni.Select(data => Resolve(data, nodes)).ToDictionary(binding => binding.Data.id, StringComparer.Ordinal);
        var profilesInScene = Find<FossilAnalyzable>(roots).Select(specimen => specimen.AnalysisProfile).ToHashSet();
        var missing = catalog.Entries.Where(entry => !profilesInScene.Contains(entry.AnalysisProfile)).Select(entry => entry.SocketId).ToArray();
        if (missing.Length != 0)
            throw new InvalidOperationException("Profili senza reperto in scena: " + string.Join(", ", missing));

        var card = GetLabelPrefab(grabbable);
        var green = GetFeedbackMaterial("ConfermaTarghetta", new Color(.12f, 1f, .28f));
        var red = GetFeedbackMaterial("ErroreTarghetta", new Color(1f, .11f, .07f));

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(Operation);
        try
        {
            BindCatalog(catalog, bindings);
            foreach (var value in bindings.Values)
                ConnectStation(value, progress, scanner, manager, card, green, red);
            ValidateScene(scene, bindings.Values);
            AssetDatabase.SaveAssetIfDirty(catalog);
            EditorSceneManager.MarkSceneDirty(scene);
            Undo.CollapseUndoOperations(group);
        }
        catch
        {
            Undo.FlushUndoRecordObjects();
            Undo.RevertAllDownToGroup(group);
            throw;
        }
        return $"Quiz con targhette collegato a {bindings.Count} postazioni, con {bindings.Values.Sum(value => value.Data.opzioni.Length)} opzioni.";
    }

    private static Binding Resolve(StationData data, Transform[] sceneNodes)
    {
        string modelPath = Models + data.banco + ".glb";
        var bank = sceneNodes.Single(node => node.gameObject.activeInHierarchy &&
            PrefabUtility.IsAnyPrefabInstanceRoot(node.gameObject) &&
            PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(node.gameObject) == modelPath);
        var nodes = bank.GetComponentsInChildren<Transform>(false);
        var choices = Node(nodes, data.labelChoices);
        if (data.labelSpawns == null || data.labelSpawns.Length != 3 ||
            data.labelSpawns.Distinct(StringComparer.Ordinal).Count() != 3 ||
            data.opzioni == null || data.opzioni.Length != 3 ||
            data.opzioni.Select(option => option.id).Distinct(StringComparer.Ordinal).Count() != 3 ||
            data.opzioni.Count(option => option.id == data.idRispostaCorretta) != 1)
            throw new InvalidOperationException($"Postazione {data.id}: servono tre opzioni distinte e una risposta corretta.");

        var spawns = data.labelSpawns.Select(name => Node(nodes, name)).ToArray();
        var seat = Node(nodes, data.labelSocket);
        if (choices.parent != seat || spawns.Any(point => point.parent != choices))
            throw new InvalidOperationException($"Gerarchia delle targhette inattesa per {data.id}.");
        var feedback = Node(nodes, "Profilo_Targa_" + data.id).GetComponentsInChildren<Renderer>(false);
        if (feedback.Length == 0)
            throw new InvalidOperationException($"Profilo visivo mancante per {data.id}.");

        var labels = data.opzioni.Select(option => Model(option.glb)).ToArray();
        for (int i = 0; i < labels.Length; i++)
            Node(labels[i].GetComponentsInChildren<Transform>(true), "GripAttach_" + data.opzioni[i].id);

        return new Binding
        {
            Data = data, Root = Node(nodes, data.quizAnchor), Specimen = Node(nodes, data.specimenSocket),
            Label = seat, Spawns = spawns, DisplayModel = Model(data.modelloEsposizione), CardModels = labels,
            Feedback = feedback
        };
    }

    private static void BindCatalog(MuseumExhibitCatalog catalog, Dictionary<string, Binding> bindings)
    {
        var data = new SerializedObject(catalog);
        var entries = data.FindProperty("entries");
        for (int i = 0; i < entries.arraySize; i++)
        {
            var entry = entries.GetArrayElementAtIndex(i);
            var binding = bindings[entry.FindPropertyRelative("socketId").stringValue];
            var quiz = binding.Data;
            entry.FindPropertyRelative("label").stringValue = quiz.opzioni.Single(option => option.id == quiz.idRispostaCorretta).titolo;
            entry.FindPropertyRelative("displayModel").objectReferenceValue = binding.DisplayModel;
            entry.FindPropertyRelative("correctLabelId").stringValue = quiz.idRispostaCorretta;
            entry.FindPropertyRelative("shuffleLabels").boolValue = quiz.mescolaOpzioni;
            var options = entry.FindPropertyRelative("labelOptions");
            options.arraySize = 3;
            for (int j = 0; j < options.arraySize; j++)
            {
                var option = options.GetArrayElementAtIndex(j);
                option.FindPropertyRelative("id").stringValue = quiz.opzioni[j].id;
                option.FindPropertyRelative("model").objectReferenceValue = binding.CardModels[j];
            }
        }
        data.ApplyModifiedProperties();
        if (catalog.Entries.Any(entry => !entry.HasLabelQuiz))
            throw new InvalidOperationException("Dati di una postazione incompleti dopo l'importazione.");
    }

    private static void ConnectStation(Binding binding, MuseumProgress progress, FossilModelScanner scanner,
        XRInteractionManager manager, MuseumLabelCard card, Material green, Material red)
    {
        var quiz = ChildComponent<MuseumLabelQuiz>(binding.Root, ControllerNode);
        var data = new SerializedObject(quiz);
        data.FindProperty("socketId").stringValue = binding.Data.id;
        Reference(data, "progress", progress);
        Reference(data, "scanner", scanner);
        Reference(data, "specimenMount", binding.Specimen);
        Reference(data, "labelMount", binding.Label);
        Reference(data, "labelPrefab", card);
        Reference(data, "correctFeedback", green);
        Reference(data, "incorrectFeedback", red);
        References(data.FindProperty("labelSpawns"), binding.Spawns);
        References(data.FindProperty("feedbackRenderers"), binding.Feedback);
        data.ApplyModifiedProperties();

        var specimen = ChildComponent<MuseumQuizSocket>(binding.Specimen, "Aggancio reperto");
        var sphere = GetOrAdd<SphereCollider>(specimen.gameObject);
        Undo.RecordObject(sphere, Operation);
        sphere.isTrigger = true;
        sphere.radius = .24f;
        ConnectSocket(specimen, quiz, manager, false);

        var receiver = ChildComponent<MuseumQuizSocket>(binding.Label, "Aggancio targhetta");
        var box = GetOrAdd<BoxCollider>(receiver.gameObject);
        Undo.RecordObject(box, Operation);
        box.isTrigger = true;
        box.size = new Vector3(.28f, .14f, .15f);
        ConnectSocket(receiver, quiz, manager, true);
    }

    private static void ConnectSocket(MuseumQuizSocket socket, MuseumLabelQuiz quiz, XRInteractionManager manager, bool receivesLabel)
    {
        Undo.RecordObject(socket, Operation);
        socket.interactionManager = manager;
        socket.attachTransform = socket.transform;
        socket.keepSelectedTargetValid = true;
        socket.showInteractableHoverMeshes = false;
        socket.hoverSocketSnapping = true;
        socket.socketSnappingRadius = receivesLabel ? .13f : .24f;
        var data = new SerializedObject(socket);
        Reference(data, "quiz", quiz);
        data.FindProperty("receivesLabel").boolValue = receivesLabel;
        data.ApplyModifiedProperties();
    }

    private static void ValidateScene(Scene scene, IEnumerable<Binding> bindings)
    {
        var roots = scene.GetRootGameObjects();
        var quizzes = Find<MuseumLabelQuiz>(roots).ToDictionary(quiz => quiz.SocketId, StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            if (!quizzes.TryGetValue(binding.Data.id, out var quiz) || quiz.transform.parent != binding.Root ||
                !binding.Specimen.Find("Aggancio reperto").TryGetComponent<MuseumQuizSocket>(out _) ||
                !binding.Label.Find("Aggancio targhetta").TryGetComponent<MuseumQuizSocket>(out _))
                throw new InvalidOperationException($"Collegamento non valido per {binding.Data.id}.");
        }
        if (Find<MuseumQuizSocket>(roots).Length != quizzes.Count * 2 || quizzes.Count != bindings.Count())
            throw new InvalidOperationException("Numero inatteso di postazioni o agganci.");
    }

    private static MuseumLabelCard GetLabelPrefab(int layer)
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (existing)
            return existing.GetComponent<MuseumLabelCard>() ??
                throw new InvalidOperationException($"Prefab di presa non valido in {PrefabPath}.");

        EnsureFolder("Assets/Prefabs", "Exhibition");
        var root = new GameObject("MuseumLabelCard") { layer = layer };
        try
        {
            root.AddComponent<MuseumLabelCard>();
            var body = root.GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            var box = root.GetComponent<BoxCollider>();
            box.size = new Vector3(.232f, .014f, .054f);
            box.enabled = false;
            var grab = root.GetComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;
            grab.trackScale = false;
            grab.colliders.Clear();
            grab.colliders.Add(box);
            grab.enabled = false;
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<MuseumLabelCard>();
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static Material GetFeedbackMaterial(string name, Color color)
    {
        const string folder = "Assets/Materials/Exhibition";
        string path = $"{folder}/{name}.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing)
            return existing;
        EnsureFolder("Assets/Materials", "Exhibition");
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader)
            throw new InvalidOperationException("Shader URP Unlit mancante per il feedback delle targhette.");
        var material = new Material(shader) { name = name, color = color };
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static T ChildComponent<T>(Transform parent, string name) where T : Component
    {
        var child = parent.Find(name);
        if (child)
            return child.GetComponent<T>() ??
                throw new InvalidOperationException($"{parent.name} ha un figlio {name} con una configurazione diversa.");
        var node = new GameObject(name);
        SceneManager.MoveGameObjectToScene(node, parent.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(node, Operation);
        Undo.SetTransformParent(node.transform, parent, worldPositionStays: false, Operation);
        return Undo.AddComponent<T>(node);
    }

    private static T GetOrAdd<T>(GameObject node) where T : Component =>
        node.TryGetComponent<T>(out var component) ? component : Undo.AddComponent<T>(node);

    private static GameObject Model(string relative) =>
        AssetDatabase.LoadAssetAtPath<GameObject>(Models + relative) ??
        throw new InvalidOperationException($"Modello mancante: {relative}.");

    private static Transform Node(IEnumerable<Transform> nodes, string name) => nodes.Single(node => node.name == name);

    private static T[] Find<T>(GameObject[] roots) where T : Component =>
        roots.SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    private static void Reference(SerializedObject data, string name, Object value) =>
        data.FindProperty(name).objectReferenceValue = value;

    private static void References(SerializedProperty property, Object[] values)
    {
        property.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            AssetDatabase.CreateFolder(parent, name);
    }
}
