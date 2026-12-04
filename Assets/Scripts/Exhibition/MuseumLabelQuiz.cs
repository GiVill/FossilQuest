using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Exhibition
{
    [DisallowMultipleComponent]
    public sealed class MuseumLabelQuiz : MonoBehaviour
    {
        public static event Action<Vector3> SpecimenPlaced;
        public static event Action<Vector3, bool> LabelAnswered;

        [SerializeField] private string socketId;
        [SerializeField] private MuseumProgress progress;
        [SerializeField] private FossilModelScanner scanner;
        [SerializeField] private Transform specimenMount;
        [SerializeField] private Transform labelMount;
        [SerializeField] private Transform[] labelSpawns;
        [SerializeField] private MuseumLabelCard labelPrefab;
        [SerializeField] private Renderer[] feedbackRenderers;
        [SerializeField] private Material correctFeedback;
        [SerializeField] private Material incorrectFeedback;

        private readonly List<MuseumLabelCard> cards = new(3);
        private MuseumExhibitCatalog.Entry entry;
        private GameObject specimenVisual;
        private XRGrabInteractable previewOwner;
        private (Renderer renderer, bool wasHidden)[] previewRenderers;
        private Material[][] originalMaterials;
        private Coroutine feedback;
        private bool specimenDeposited;
        private bool completed;

        public string SocketId => socketId;
        internal IReadOnlyList<XRBaseInteractor> PlayerHands => scanner ? scanner.hands : Array.Empty<XRBaseInteractor>();

        private void Awake()
        {
            entry = progress && progress.Catalog ? progress.Catalog.FindBySocketId(socketId) : null;
            if (entry?.HasLabelQuiz != true || !scanner || !specimenMount || !labelMount || !labelPrefab ||
                labelSpawns == null || labelSpawns.Length != 3 || Array.Exists(labelSpawns, spawn => !spawn))
            {
                Debug.LogError($"Postazione {socketId} incompleta. Esegui il collegamento del quiz in Editor.", this);
                enabled = false;
            }
        }

        internal bool IsPlayerHand(IXRSelectInteractor interactor)
        {
            foreach (var hand in PlayerHands)
                if (ReferenceEquals(hand, interactor))
                    return true;
            return false;
        }

        internal bool CanAcceptSpecimen(XRGrabInteractable grab) =>
            entry != null && !specimenDeposited && (!previewOwner || previewOwner == grab) && !progress.IsExhibited(socketId) &&
            scanner.resultUI && !scanner.resultUI.IsVisible &&
            grab.TryGetComponent<FossilAnalyzable>(out var specimen) && specimen.IsAvailableForAnalysis &&
            specimen.AnalysisProfile == entry.AnalysisProfile && specimen.Dialogue.HasIntroduction;

        internal bool CanAcceptLabel(XRGrabInteractable grab) =>
            specimenDeposited && !completed && grab.TryGetComponent<MuseumLabelCard>(out var card) &&
            card.Owner == this && card.IsReady;

        internal void PreviewSpecimen(XRGrabInteractable grab)
        {
            if (previewOwner || !CanAcceptSpecimen(grab))
                return;

            var renderers = grab.GetComponentsInChildren<Renderer>(false);
            previewRenderers = new (Renderer, bool)[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                previewRenderers[i] = (renderers[i], renderers[i].forceRenderingOff);
                renderers[i].forceRenderingOff = true;
            }
            previewOwner = grab;
            ShowSpecimen();
        }

        internal void EndSpecimenPreview(XRGrabInteractable grab)
        {
            if (ReferenceEquals(previewOwner, grab))
                ClearSpecimenPreview();
        }

        private void ShowSpecimen()
        {
            if (!specimenVisual)
            {
                specimenVisual = Instantiate(entry.DisplayModel, specimenMount, false);
                specimenVisual.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                specimenVisual.transform.localScale = Vector3.one;
            }
            specimenVisual.SetActive(true);
        }

        private void ClearSpecimenPreview()
        {
            if (previewRenderers != null)
                foreach (var (renderer, wasHidden) in previewRenderers)
                    if (renderer)
                        renderer.forceRenderingOff = wasHidden;
            previewRenderers = null;
            previewOwner = null;
            if (!specimenDeposited && specimenVisual)
                specimenVisual.SetActive(false);
        }

        internal bool Place(MuseumQuizSocket socket, XRGrabInteractable grab, bool receivesLabel)
        {
            if (receivesLabel)
            {
                if (!CanAcceptLabel(grab))
                    return false;
                Answer(grab.GetComponent<MuseumLabelCard>());
                return true;
            }
            if (!CanAcceptSpecimen(grab))
                return false;

            specimenDeposited = true;
            ShowSpecimen();
            grab.throwOnDetach = false;
            grab.gameObject.SetActive(false);
            ClearSpecimenPreview();

            var options = new List<MuseumExhibitCatalog.LabelOption>(entry.LabelOptions);
            if (entry.ShuffleLabels)
                for (int i = options.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    (options[i], options[j]) = (options[j], options[i]);
                }

            for (int i = 0; i < options.Count; i++)
            {
                var card = Instantiate(labelPrefab, transform, false);
                card.Reveal(this, options[i], labelSpawns[i], socket.interactionManager, .055f * i);
                cards.Add(card);
            }

            SpecimenPlaced?.Invoke(specimenMount ? specimenMount.position : transform.position);
            return true;
        }

        private void Answer(MuseumLabelCard card)
        {
            Vector3 feedbackPosition = labelMount ? labelMount.position : transform.position;
            if (!string.Equals(card.Id, entry.CorrectLabelId, StringComparison.Ordinal))
            {
                card.ReturnHome();
                ShowFeedback(incorrectFeedback);
                LabelAnswered?.Invoke(feedbackPosition, false);
                return;
            }

            completed = true;
            card.FixIn(labelMount);
            foreach (var other in cards)
                if (other && other != card)
                    other.Withdraw();
            cards.Clear();
            ShowFeedback(correctFeedback);
            progress.RecordExhibited(entry);
            LabelAnswered?.Invoke(feedbackPosition, true);
        }

        private void ShowFeedback(Material material)
        {
            if (!material || feedbackRenderers == null || feedbackRenderers.Length == 0)
                return;
            if (feedback != null)
            {
                StopCoroutine(feedback);
                RestoreFeedback();
            }
            feedback = StartCoroutine(Flash(material));
        }

        private IEnumerator Flash(Material material)
        {
            originalMaterials = new Material[feedbackRenderers.Length][];
            for (int i = 0; i < feedbackRenderers.Length; i++)
            {
                var renderer = feedbackRenderers[i];
                if (!renderer)
                    continue;
                originalMaterials[i] = renderer.sharedMaterials;
                var flash = new Material[originalMaterials[i].Length];
                Array.Fill(flash, material);
                renderer.sharedMaterials = flash;
            }

            yield return new WaitForSecondsRealtime(.50f);
            RestoreFeedback();
        }

        private void RestoreFeedback()
        {
            if (originalMaterials != null)
                for (int i = 0; i < feedbackRenderers.Length; i++)
                    if (feedbackRenderers[i] && originalMaterials[i] != null)
                        feedbackRenderers[i].sharedMaterials = originalMaterials[i];
            originalMaterials = null;
            feedback = null;
        }

        private void OnDisable()
        {
            ClearSpecimenPreview();
            if (feedback != null)
                StopCoroutine(feedback);
            RestoreFeedback();
        }
    }
}
