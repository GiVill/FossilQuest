using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FossilAR.Excavation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Editor
{
    public static class UpdateTriceratopsQuest3
    {
        private const string MenuPath = "Tools/FossilAR/Aggiorna Triceratopo Quest 3";
        private const string ModelFolder = "Assets/Models/TriceratopsPuzzle/Final/";
        private const string PuzzleFbxPath = ModelFolder + "Triceratops_Puzzle.fbx";
        private const string AnimatedFbxPath = ModelFolder + "Triceratops_Animated.fbx";
        private const string BaseColorPath = ModelFolder + "Triceratops_BaseColor.png";
        private const string NormalPath = ModelFolder + "Triceratops_Normal.png";
        private const string AoPath = ModelFolder + "Triceratops_AO.png";
        private const string DetailAlbedoPath = ModelFolder + "Triceratops_DetailAlbedo.png";
        private const string DetailNormalPath = ModelFolder + "Triceratops_DetailNormal.png";
        private const string MaterialPath = "Assets/Materials/Triceratops/Triceratops_Fossil_Quest3.mat";
        private const string GuidePath = "Assets/Materials/Triceratops/AssemblyGuide.mat";
        private const string ControllerPath = "Assets/Animations/Triceratops/Triceratops_AssemblyReward.controller";

        private static readonly string[] PrefabFolders =
        {
            "Assets/Prefabs/Reperti/Triceratopo",
            "Assets/Prefabs/Fossils"
        };

        private static readonly FossilPartId[] PartIds =
            (FossilPartId[])Enum.GetValues(typeof(FossilPartId));

        [MenuItem(MenuPath, true)]
        private static bool CanRun() =>
            !EditorApplication.isPlayingOrWillChangePlaymode &&
            PrefabStageUtility.GetCurrentPrefabStage() == null;

        [MenuItem(MenuPath)]
        public static void Run()
        {
            try
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                // 1. Configure Quest 3 texture import settings (Android ASTC 6x6: 4K Base/Normal, 2K AO, 512 Detail Maps)
                ConfigureTexture(BaseColorPath, isNormal: false, srgb: true, maxSize: 4096);
                ConfigureTexture(NormalPath, isNormal: true, srgb: false, maxSize: 4096);
                ConfigureTexture(AoPath, isNormal: false, srgb: false, maxSize: 2048);
                ConfigureTexture(DetailAlbedoPath, isNormal: false, srgb: true, maxSize: 512);
                ConfigureTexture(DetailNormalPath, isNormal: true, srgb: false, maxSize: 512);

                // 2. Create / update matte URP fossil bone material (Metallic = 0, Smoothness = 0.24)
                var fossilMat = EnsureQuest3Material();

                // 3. Load the 8 clean meshes from Triceratops_Puzzle.fbx
                var puzzleMeshes = LoadPuzzleMeshes();

                // 4. Update all 8 excavation prefabs
                int updatedPrefabs = UpdatePrefabs(puzzleMeshes, fossilMat);

                // 5. Refresh AnimatorController clips (RiseUp -> Roar) from updated Triceratops_Animated.fbx
                var controller = RefreshRewardController();

                // 6. Update active scene (pit instances + TriceratopsStation + hologram sockets + reward model)
                var scene = SceneManager.GetActiveScene();
                Undo.IncrementCurrentGroup();
                int undoGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Aggiorna Triceratopo Quest 3");

                int updatedPitInstances = UpdateScenePitInstances(scene, puzzleMeshes, fossilMat);
                string stationReport = UpdateStation(scene, puzzleMeshes, fossilMat, controller);

                Undo.CollapseUndoOperations(undoGroup);
                EditorSceneManager.MarkSceneDirty(scene);
                AssetDatabase.SaveAssets();
                SceneView.RepaintAll();

                Debug.Log(
                    $"TRICERATOPS_QUEST3_UPDATED: {updatedPrefabs} prefab aggiornati, " +
                    $"{updatedPitInstances} istanze nelle buche ripulite, {stationReport}. " +
                    $"Salva la scena con Ctrl+S.");
            }
            catch (Exception ex)
            {
                Debug.LogError("Aggiorna Triceratopo Quest 3: " + ex.Message + "\n" + ex.StackTrace);
            }
        }

        private static void ConfigureTexture(string assetPath, bool isNormal, bool srgb, int maxSize)
        {
            if (!File.Exists(assetPath))
                return;
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            bool dirty = false;
            var targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != targetType) { importer.textureType = targetType; dirty = true; }
            if (!isNormal && importer.sRGBTexture != srgb) { importer.sRGBTexture = srgb; dirty = true; }
            if (importer.maxTextureSize != maxSize) { importer.maxTextureSize = maxSize; dirty = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }

            var android = importer.GetPlatformTextureSettings("Android");
            if (!android.overridden || android.maxTextureSize != maxSize || android.format != TextureImporterFormat.ASTC_6x6)
            {
                android.overridden = true;
                android.maxTextureSize = maxSize;
                android.format = TextureImporterFormat.ASTC_6x6;
                android.compressionQuality = 50;
                importer.SetPlatformTextureSettings(android);
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
        }

        private static Material EnsureQuest3Material()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("Shader 'Universal Render Pipeline/Lit' non trovato.");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                EnsureFolder(MaterialPath);
                mat = new Material(shader) { name = "Triceratops_Fossil_Quest3" };
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            var baseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BaseColorPath);
            var normTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
            var aoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AoPath);
            var detailAlb = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailAlbedoPath);
            var detailNorm = AssetDatabase.LoadAssetAtPath<Texture2D>(DetailNormalPath);
            if (baseTex == null)
                throw new InvalidOperationException("Texture mancante: " + BaseColorPath);

            mat.SetFloat("_WorkflowMode", 1f);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.12f);
            mat.SetTexture("_MetallicGlossMap", null);
            mat.DisableKeyword("_METALLICSPECGLOSSMAP");

            if (normTex != null)
            {
                mat.SetTexture("_BumpMap", normTex);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (aoTex != null)
            {
                mat.SetTexture("_OcclusionMap", aoTex);
                mat.SetFloat("_OcclusionStrength", 0.65f);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }

            if (detailAlb != null || detailNorm != null)
            {
                mat.SetTexture("_DetailAlbedoMap", detailAlb);
                mat.SetTextureScale("_DetailAlbedoMap", new Vector2(26f, 26f));
                mat.SetTextureOffset("_DetailAlbedoMap", Vector2.zero);
                mat.SetFloat("_DetailAlbedoMapScale", 0.50f);
                mat.SetTexture("_DetailNormalMap", detailNorm);
                mat.SetFloat("_DetailNormalMapScale", 0.70f);
                mat.EnableKeyword("_DETAIL_MULX2");
            }

            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }

        private static Dictionary<FossilPartId, Mesh> LoadPuzzleMeshes()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(PuzzleFbxPath).OfType<Mesh>().ToArray();
            if (assets.Length == 0)
                throw new InvalidOperationException("Nessuna mesh trovata in " + PuzzleFbxPath);

            var map = new Dictionary<FossilPartId, Mesh>();
            foreach (var id in PartIds)
            {
                string expected = "Piece_" + id;
                var match = assets.FirstOrDefault(m => m.name == expected)
                    ?? assets.FirstOrDefault(m => m.name.StartsWith(expected, StringComparison.Ordinal))
                    ?? assets.FirstOrDefault(m => m.name.Contains(id.ToString()));
                if (match == null)
                    throw new InvalidOperationException($"Mesh '{expected}' non trovata in {PuzzleFbxPath}. Disponibili: {string.Join(", ", assets.Select(m => m.name))}");
                map[id] = match;
            }
            return map;
        }

        private static int UpdatePrefabs(Dictionary<FossilPartId, Mesh> puzzleMeshes, Material fossilMat)
        {
            int count = 0;
            foreach (var folder in PrefabFolders)
            {
                if (!AssetDatabase.IsValidFolder(folder))
                    continue;
                foreach (var id in PartIds)
                {
                    string path = $"{folder}/Fossil_{id}.prefab";
                    if (!File.Exists(path))
                        continue;

                    var contents = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        var mf = contents.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
                        var mr = contents.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault();
                        if (mf == null || mr == null)
                            throw new InvalidOperationException("MeshFilter o MeshRenderer mancante nel prefab: " + path);

                        mf.sharedMesh = puzzleMeshes[id];
                        mr.sharedMaterials = new[] { fossilMat };

                        var piece = contents.GetComponent<FossilAssemblyPiece>();
                        if (piece != null)
                        {
                            var so = new SerializedObject(piece);
                            so.FindProperty("partId").intValue = (int)id;
                            so.FindProperty("assemblyPivot").objectReferenceValue = mf.transform;
                            so.ApplyModifiedPropertiesWithoutUndo();
                        }

                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                        count++;
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(contents);
                    }
                }
            }

            if (count == 0)
                throw new InvalidOperationException("Nessun prefab Fossil_*.prefab trovato in " + string.Join(" o ", PrefabFolders));
            return count;
        }

        private static AnimatorController RefreshRewardController()
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                return null;

            var clips = AssetDatabase.LoadAllAssetsAtPath(AnimatedFbxPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview", StringComparison.Ordinal))
                .ToArray();

            AnimationClip FindClip(string clipName) =>
                clips.FirstOrDefault(c =>
                    c.name == clipName ||
                    c.name.EndsWith("|" + clipName, StringComparison.Ordinal) ||
                    c.name.EndsWith("_" + clipName, StringComparison.Ordinal));

            var rise = FindClip("RiseUp");
            var roar = FindClip("Roar");
            if (rise != null && roar != null)
            {
                foreach (var cs in controller.layers[0].stateMachine.states)
                {
                    if (cs.state.name == "RiseUp") cs.state.motion = rise;
                    else if (cs.state.name == "Roar") cs.state.motion = roar;
                }
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssetIfDirty(controller);
            }
            return controller;
        }

        private static int UpdateScenePitInstances(Scene scene, Dictionary<FossilPartId, Mesh> puzzleMeshes, Material fossilMat)
        {
            int count = 0;
            var pieces = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<FossilAssemblyPiece>(true))
                .ToArray();

            foreach (var piece in pieces)
            {
                var mf = piece.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
                var mr = piece.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault();
                if (mf == null || mr == null)
                    continue;

                Undo.RecordObject(mf, "Aggiorna mesh reperto in buca");
                Undo.RecordObject(mr, "Aggiorna materiale reperto in buca");
                mf.sharedMesh = puzzleMeshes[piece.PartId];
                mr.sharedMaterials = new[] { fossilMat };
                PrefabUtility.RecordPrefabInstancePropertyModifications(mf);
                PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
                count++;
            }
            return count;
        }

        private static string UpdateStation(
            Scene scene,
            Dictionary<FossilPartId, Mesh> puzzleMeshes,
            Material fossilMat,
            AnimatorController controller)
        {
            var allTransforms = scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .ToArray();

            var station = allTransforms.FirstOrDefault(t => t.name == "TriceratopsStation");
            if (station == null)
                return "TriceratopsStation non trovata nella scena attiva (apri Museum e rilancia il comando)";

            var stationNodes = station.GetComponentsInChildren<Transform>(true);

            // Locate the 8 active Socket_* anchors on Pedana_Triceratopo (preferring active nodes under TriceratopsStation)
            var anchors = new Transform[8];
            for (int i = 0; i < 8; i++)
            {
                string sockName = "Socket_" + PartIds[i];
                var match = stationNodes.FirstOrDefault(t => t.name == sockName && t.gameObject.activeInHierarchy)
                    ?? stationNodes.FirstOrDefault(t => t.name == sockName)
                    ?? allTransforms.FirstOrDefault(t => t.name == sockName && t.gameObject.activeInHierarchy)
                    ?? allTransforms.FirstOrDefault(t => t.name == sockName);
                if (match == null)
                    throw new InvalidOperationException($"Ancora '{sockName}' non trovata sulla pedana. Verifica di aver sostituito Pedana_Triceratopo.glb.");
                anchors[i] = match;
            }

            // Locate Triceratops_Puzzle container under TriceratopsStation
            var puzzle = station.Cast<Transform>()
                .FirstOrDefault(t => t.GetComponentsInChildren<Transform>(true).Count(c => c.name.StartsWith("Piece_", StringComparison.Ordinal)) == 8)
                ?? stationNodes.FirstOrDefault(t => t.name == "Triceratops_Puzzle")
                ?? allTransforms.FirstOrDefault(t => t.name == "Triceratops_Puzzle" && t.gameObject.activeInHierarchy);
            if (puzzle == null)
                throw new InvalidOperationException("Contenitore Triceratops_Puzzle (con gli 8 Piece_*) non trovato sotto TriceratopsStation.");

            var models = new Transform[8];
            for (int i = 0; i < 8; i++)
            {
                string pieceName = "Piece_" + PartIds[i];
                var m = puzzle.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == pieceName);
                if (m == null)
                    throw new InvalidOperationException($"Figlio '{pieceName}' non trovato sotto {puzzle.name}.");
                models[i] = m;

                var mf = m.GetComponent<MeshFilter>();
                var mr = m.GetComponent<MeshRenderer>();
                if (mf != null)
                {
                    Undo.RecordObject(mf, "Aggiorna mesh puzzle");
                    mf.sharedMesh = puzzleMeshes[PartIds[i]];
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mf);
                }
                if (mr != null)
                {
                    Undo.RecordObject(mr, "Aggiorna materiale puzzle");
                    mr.sharedMaterials = new[] { fossilMat };
                    mr.enabled = false;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mr);
                }
            }

            // Align Triceratops_Puzzle rigidly to the 8 Socket_* anchors
            float maxErrMm = AlignPuzzleToAnchors(puzzle, models, anchors);

            // Relink AssemblyGameplay sockets (restores the blue hologram!)
            var assemblyStation = station.GetComponentInChildren<TriceratopsAssemblyStation>(true);
            var guideMat = AssetDatabase.LoadAssetAtPath<Material>(GuidePath);
            if (assemblyStation != null)
            {
                Undo.RecordObject(assemblyStation, "Riabilita TriceratopsAssemblyStation");
                assemblyStation.enabled = true;

                var slots = assemblyStation.GetComponentsInChildren<TriceratopsAssemblySocket>(true);
                foreach (var slot in slots)
                {
                    int idx = (int)slot.PartId;
                    Undo.RecordObject(slot, "Ricollega socket ologramma");
                    var so = new SerializedObject(slot);
                    so.FindProperty("anchor").objectReferenceValue = anchors[idx];
                    so.FindProperty("assembledModel").objectReferenceValue = models[idx];
                    if (guideMat != null)
                        so.FindProperty("guideMaterial").objectReferenceValue = guideMat;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.RecordPrefabInstancePropertyModifications(slot);
                }
            }

            // Re-align and update Triceratops_RewardModel (Triceratops_Animated.fbx)
            var reward = station.GetComponentInChildren<TriceratopsRewardSequence>(true);
            if (reward != null && reward.AnimatedModel != null)
            {
                var animatedAsset = AssetDatabase.LoadAssetAtPath<GameObject>(AnimatedFbxPath);
                var puzzleAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PuzzleFbxPath);
                var animGo = reward.AnimatedModel;

                if (animatedAsset != null && puzzleAsset != null && animGo.transform.parent != null)
                {
                    var importRoot = puzzleAsset.transform;
                    float frameScale = puzzle.lossyScale.x / importRoot.lossyScale.x;
                    var frameRotation = puzzle.rotation * Quaternion.Inverse(importRoot.rotation);
                    var framePosition = puzzle.position - frameRotation * (importRoot.position * frameScale);

                    Undo.RecordObject(animGo.transform, "Riallinea Triceratops_RewardModel");
                    animGo.transform.SetPositionAndRotation(
                        framePosition + frameRotation * (animatedAsset.transform.position * frameScale),
                        frameRotation * animatedAsset.transform.rotation);
                    animGo.transform.localScale = animatedAsset.transform.localScale * (frameScale / animGo.transform.parent.lossyScale.x);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(animGo.transform);
                }

                foreach (var smr in animGo.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Undo.RecordObject(smr, "Aggiorna materiale scheletro animato");
                    smr.sharedMaterials = new[] { fossilMat };
                    PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
                }

                var animator = reward.Animator != null ? reward.Animator : animGo.GetComponent<Animator>();
                if (animator != null && controller != null)
                {
                    Undo.RecordObject(animator, "Aggiorna controller animato");
                    animator.runtimeAnimatorController = controller;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                }
            }

            return $"TriceratopsStation riallineata (errore max {maxErrMm:F3} mm), ologramma ricollegato e modello animato aggiornato";
        }

        private static float AlignPuzzleToAnchors(Transform puzzle, Transform[] models, Transform[] anchors)
        {
            var a = models.Select(t => t.position).ToArray();
            var b = anchors.Select(t => t.position).ToArray();

            int start = 0, end = 1;
            for (int i = 0; i < 8; i++)
                for (int j = i + 1; j < 8; j++)
                    if ((a[j] - a[i]).sqrMagnitude > (a[end] - a[start]).sqrMagnitude)
                    { start = i; end = j; }

            var axisA = a[end] - a[start];
            var axisB = b[end] - b[start];
            int up = Enumerable.Range(0, 8)
                .OrderByDescending(i => Vector3.Cross(axisA, a[i] - a[start]).sqrMagnitude)
                .First();

            var rotation =
                Quaternion.LookRotation(axisB, b[up] - b[start]) *
                Quaternion.Inverse(Quaternion.LookRotation(axisA, a[up] - a[start]));
            float scale = axisB.magnitude / axisA.magnitude;

            float maxErr = 0f;
            for (int i = 0; i < 8; i++)
                maxErr = Mathf.Max(maxErr, Vector3.Distance(b[start] + rotation * (a[i] - a[start]) * scale, b[i]));

            var position = b[start] + rotation * (puzzle.position - a[start]) * scale;
            Undo.RecordObject(puzzle, "Riallinea Triceratops_Puzzle alle ancore");
            puzzle.localScale *= scale;
            puzzle.SetPositionAndRotation(position, rotation * puzzle.rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(puzzle);
            return maxErr * 1000f;
        }

        private static void EnsureFolder(string assetFilePath)
        {
            string folder = Path.GetDirectoryName(assetFilePath).Replace('\\', '/');
            var parts = folder.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
