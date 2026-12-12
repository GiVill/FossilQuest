using System;
using System.Collections.Generic;
using System.Linq;
using FossilAR.Exhibition;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FossilAR.Editor
{
    public sealed class MuseumCheck : IProcessSceneWithReport
    {
        private const string MuseumPath = "Assets/Scenes/Museum.unity";

        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report != null && scene.path == MuseumPath)
                Validate(scene);
        }

        [MenuItem("Tools/FossilAR/Controlla postazioni del museo")]
        private static void CheckFromMenu()
        {
            var scene = SceneManager.GetSceneByPath(MuseumPath);
            bool preview = !scene.isLoaded;
            if (preview)
                scene = EditorSceneManager.OpenPreviewScene(MuseumPath);

            try
            {
                int count = Validate(scene);
                Debug.Log($"Museum: {count} postazioni, targhette e alloggiamenti verificati.");
            }
            finally
            {
                if (preview) EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static int Validate(Scene scene)
        {
            var roots = scene.GetRootGameObjects();
            var progressObjects = roots.SelectMany(root => root.GetComponentsInChildren<MuseumProgress>(true)).ToArray();
            if (progressObjects.Length != 1 || !IsEnabled(progressObjects[0]) || !progressObjects[0].Catalog)
                throw new BuildFailedException("Museum richiede un solo MuseumProgress attivo con il catalogo assegnato.");

            var progress = progressObjects[0];
            try
            {
                progress.Catalog.Validate();
            }
            catch (InvalidOperationException exception)
            {
                throw new BuildFailedException(exception.Message);
            }

            var sockets = roots.SelectMany(root => root.GetComponentsInChildren<MuseumQuizSocket>(true)).ToArray();
            var quizzes = roots.SelectMany(root => root.GetComponentsInChildren<MuseumLabelQuiz>(true));
            var usedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var quiz in quizzes)
            {
                string id = quiz.SocketId;
                if (!IsEnabled(quiz) || quiz.Progress != progress || !quiz.HasRequiredReferences)
                    throw new BuildFailedException($"Postazione {quiz.name} ({id}): controlla i riferimenti e l'attivazione.");
                if (progress.Catalog.FindBySocketId(id) == null || !usedIds.Add(id))
                    throw new BuildFailedException($"Postazione {quiz.name} ({id}): ID assente dal catalogo o duplicato.");

                var pair = sockets.Where(socket => socket.Quiz == quiz).ToArray();
                if (pair.Length != 2 || pair[0].ReceivesLabel == pair[1].ReceivesLabel ||
                    pair.Any(socket => !IsEnabled(socket) || !socket.TryGetComponent<Collider>(out var volume) || !volume.enabled))
                    throw new BuildFailedException($"Postazione {id}: serve un alloggiamento attivo per il reperto e uno per la targhetta.");
            }

            foreach (var entry in progress.Catalog.Entries)
                if (!usedIds.Contains(entry.SocketId))
                    throw new BuildFailedException($"Manca la postazione per la voce di catalogo {entry.SocketId}.");

            return usedIds.Count;
        }

        private static bool IsEnabled(Behaviour component) => component.enabled && component.gameObject.activeInHierarchy;
    }
}
