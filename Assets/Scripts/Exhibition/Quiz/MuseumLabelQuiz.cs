using System;
using System.Collections;
using System.Collections.Generic;
using FossilAR.Analysis;
using FossilAR.Triceratops;
using FossilAR.UI.Hints;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Exhibition
{
    [DisallowMultipleComponent]
    public sealed class MuseumLabelQuiz : MonoBehaviour
    {
        internal enum SpecimenIssue { None, Unavailable, NeedsAnalysis, WrongCase }

        private enum QuizStage { AwaitingSpecimen, AwaitingLabel, Completed }

        public static event Action<Vector3> SpecimenPlaced;
        public static event Action<Vector3, bool> LabelAnswered;

        [SerializeField] private string socketId;
        [SerializeField] private MuseumProgress progress;
        [SerializeField] private FossilAnalysisController scanner;
        [SerializeField] private Transform specimenMount;
        [SerializeField] private Transform labelMount;
        [SerializeField] private Transform[] labelSpawns;
        [SerializeField] private MuseumLabelCard labelPrefab;
        [SerializeField] private Renderer[] feedbackRenderers;
        [SerializeField] private Material correctFeedback;
        [SerializeField] private Material incorrectFeedback;

        private readonly List<MuseumLabelCard> cards = new(MuseumExhibitCatalog.LabelsPerQuiz);
        private MuseumLabelHologramBeam hologramBeam;
        private MuseumExhibitCatalog.Entry entry;
        private GameObject specimenVisual;
        private XRGrabInteractable previewOwner;
        private (Renderer renderer, bool wasHidden)[] previewRenderers;
        private Material[][] originalMaterials;
        private Coroutine feedback;
        private QuizStage stage = QuizStage.AwaitingSpecimen;
        private MuseumQuizHints hints;

        public string SocketId => socketId;
        public MuseumProgress Progress => progress;
        public bool HasRequiredReferences =>
            scanner && specimenMount && labelMount && labelPrefab &&
            labelSpawns != null && labelSpawns.Length == MuseumExhibitCatalog.LabelsPerQuiz &&
            Array.TrueForAll(labelSpawns, spawn => spawn);
        internal IReadOnlyList<XRBaseInteractor> PlayerHands => scanner ? scanner.hands : Array.Empty<XRBaseInteractor>();

        // Carica dal catalogo i dati di questa teca e collega i suoi suggerimenti.
        private void Awake()
        {
            entry = progress && progress.Catalog ? progress.Catalog.FindBySocketId(socketId) : null;
            if (entry?.HasLabelQuiz != true || !HasRequiredReferences)
            {
                Debug.LogError($"Postazione {socketId} incompleta. Controlla il catalogo e i riferimenti del quiz.", this);
                enabled = false;
                return;
            }

            hints = new MuseumQuizHints(this, scanner, specimenMount, labelMount, labelSpawns, cards);
        }

        internal bool IsPlayerHand(IXRInteractor interactor)
        {
            foreach (var hand in PlayerHands)
                if (ReferenceEquals(hand, interactor))
                    return true;
            return false;
        }

        // La teca deve essere libera e il pannello di analisi chiuso prima di accettare il reperto.
        internal bool CanAcceptSpecimen(XRGrabInteractable grab) =>
            entry != null && stage == QuizStage.AwaitingSpecimen &&
            (!previewOwner || previewOwner == grab) && !progress.IsExhibited(socketId) &&
            scanner.resultUI && !scanner.resultUI.IsVisible &&
            GetSpecimenIssue(grab) == SpecimenIssue.None;

        // Verifica che il reperto sia analizzato e appartenga alla teca. Lo stesso esito guida i suggerimenti.
        internal SpecimenIssue GetSpecimenIssue(XRGrabInteractable grab)
        {
            if (grab.TryGetComponent<AnalyzableSpecimen>(out var specimen) && specimen.IsAvailableForAnalysis)
            {
                if (!specimen.Dialogue.HasIntroduction)
                    return SpecimenIssue.NeedsAnalysis;
                return specimen.AnalysisProfile == entry.AnalysisProfile ? SpecimenIssue.None : SpecimenIssue.WrongCase;
            }

            return grab.TryGetComponent<FossilAssemblyPiece>(out var piece) && !piece.IsPlaced && piece.IsClean
                ? SpecimenIssue.WrongCase
                : SpecimenIssue.Unavailable;
        }

        internal bool CanAcceptLabel(XRGrabInteractable grab) =>
            grab.TryGetComponent<MuseumLabelCard>(out var card) && IsLabelReady(card);

        private bool IsLabelReady(MuseumLabelCard card) =>
            stage == QuizStage.AwaitingLabel && card && card.Owner == this && card.IsReady;

        // Durante l'avvicinamento mostra il modello in teca e nasconde solo la grafica del reperto in mano.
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

        internal void BeginLabelHover(MuseumLabelCard card)
        {
            if (IsLabelReady(card))
                hints?.BeginLabelHover(card);
        }

        internal void EndLabelHover(MuseumLabelCard card) => hints?.EndLabelHover(card);

        internal void ClearLabelHover() => hints?.ClearLabelHover();

        // Crea il modello espositivo alla prima anteprima e lo riusa al momento del deposito.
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

        // Ripristina la grafica del reperto originale. Dopo il deposito il modello in teca resta visibile.
        private void ClearSpecimenPreview()
        {
            if (previewRenderers != null)
                foreach (var (renderer, wasHidden) in previewRenderers)
                    if (renderer)
                        renderer.forceRenderingOff = wasHidden;
            previewRenderers = null;
            previewOwner = null;
            if (stage == QuizStage.AwaitingSpecimen && specimenVisual)
                specimenVisual.SetActive(false);
        }

        // Deposita il reperto e fa comparire le tre opzioni del quiz.
        internal bool PlaceSpecimen(XRGrabInteractable grab, XRInteractionManager interactionManager)
        {
            if (!CanAcceptSpecimen(grab))
                return false;

            stage = QuizStage.AwaitingLabel;
            HintManager.RecordSpecimenExhibited();
            ShowSpecimen();
            grab.throwOnDetach = false;
            grab.gameObject.SetActive(false);
            ClearSpecimenPreview();

            ShowLabelChoices(interactionManager);
            SpecimenPlaced?.Invoke(specimenMount ? specimenMount.position : transform.position);
            return true;
        }

        // Prepara le opzioni del catalogo, poi accende l'ologramma e avvia il suggerimento di scelta.
        private void ShowLabelChoices(XRInteractionManager interactionManager)
        {
            var options = new List<MuseumExhibitCatalog.LabelOption>(entry.LabelOptions);
            if (entry.ShuffleLabels)
            {
                for (int i = options.Count - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    (options[i], options[j]) = (options[j], options[i]);
                }
            }

            for (int i = 0; i < options.Count; i++)
            {
                var card = Instantiate(labelPrefab, transform, false);
                card.Reveal(this, options[i], labelSpawns[i], interactionManager, .055f * i);
                cards.Add(card);
            }

            if (!hologramBeam)
                hologramBeam = MuseumLabelHologramBeam.Create(transform);
            hologramBeam.Activate(labelMount, labelSpawns, labelPrefab.GetComponent<BoxCollider>());

            hints.StartLabelChoice();
        }

        // Verifica la risposta dopo la presa del socket. Una targhetta errata torna fra le opzioni.
        internal bool PlaceLabel(XRGrabInteractable grab)
        {
            if (!grab.TryGetComponent<MuseumLabelCard>(out var card) || !IsLabelReady(card))
                return false;

            Vector3 feedbackPosition = labelMount ? labelMount.position : transform.position;
            bool correct = string.Equals(card.Id, entry.CorrectLabelId, StringComparison.Ordinal);
            if (correct)
                FixCorrectLabel(card);
            else
            {
                hints.ClearLabelHover();
                card.ReturnHome();
            }

            ShowFeedback(correct ? correctFeedback : incorrectFeedback);
            if (hologramBeam)
            {
                hologramBeam.FlashFeedback(correct);
                if (correct)
                    hologramBeam.Deactivate();
            }

            if (correct)
                progress.RecordExhibited(entry);
            LabelAnswered?.Invoke(feedbackPosition, correct);
            return true;
        }

        // Fissa la risposta corretta e ritira le altre opzioni. La teca smette di ricevere targhette.
        private void FixCorrectLabel(MuseumLabelCard card)
        {
            stage = QuizStage.Completed;
            hints.Reset();
            HintManager.RecordLabelQuizSolved();
            card.FixIn(labelMount);
            foreach (var other in cards)
                if (other && other != card)
                    other.Withdraw();
            cards.Clear();
        }

        // Sostituisce un eventuale lampeggio ancora in corso con l'esito più recente.
        private void ShowFeedback(Material material)
        {
            if (!material || feedbackRenderers == null || feedbackRenderers.Length == 0)
                return;
            StopFeedback();
            feedback = StartCoroutine(Flash(material));
        }

        // Cambia per mezzo secondo il materiale degli indicatori della teca.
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

        private void StopFeedback()
        {
            if (feedback != null)
                StopCoroutine(feedback);
            RestoreFeedback();
        }

        private void LateUpdate() =>
            hints?.Update(stage == QuizStage.AwaitingLabel, stage == QuizStage.Completed, previewOwner);

        // Alla disattivazione ripristina gli effetti temporanei della teca.
        private void OnDisable()
        {
            hints?.Reset();
            ClearSpecimenPreview();
            if (hologramBeam)
                hologramBeam.HideImmediate();
            StopFeedback();
        }
    }
}
