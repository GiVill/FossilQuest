using System;
using FossilAR.Analysis;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.UI.Analysis
{
    public sealed class AnalysisPanel : MonoBehaviour, IXRSelectFilter
    {
        public Transform centerEye;
        public FossilAnalysisController scanner;
        [Range(.9f, 2f)] public float distance = 1.5f;
        [Range(.8f, 1.3f)] public float panelScale = 1;
        public InteractionAttachController[] attachments = Array.Empty<InteractionAttachController>();

        AnalysisPanelView view;
        AnalysisPanelXRInput input;
        Vector2 leftStick;
        Vector2 rightStick;

        public event Action<bool> VisibilityChanged;
        public bool IsVisible { get; private set; }
        internal bool IsReady => view != null;
        internal XRGrabInteractable PanelGrab => input?.Grab;

        public bool canProcess => isActiveAndEnabled && IsVisible;
        public bool Process(IXRSelectInteractor hand, IXRSelectInteractable target) =>
            ReferenceEquals(target, PanelGrab) || hand.interactablesSelected.Contains(target);

        void OnEnable()
        {
            if (!TryGetComponent<UIDocument>(out var document) || !AnalysisPanelView.TryCreate(document, out view))
            {
                Debug.LogWarning("Il pannello di analisi richiede il documento UI Toolkit del museo.", this);
                return;
            }

            input = new AnalysisPanelXRInput(document, view);
            view.Bind(CloseResult, Recenter, RetryIntroduction, RotateModel, ResetModel);
            view.BindVoice(BeginVoice, EndVoice);
            view.BindMessageAudio(ToggleMessageAudio);
            view.SetVisible(false);
            IsVisible = false;

            if (!scanner) return;
            foreach (var hand in scanner.hands)
                if (hand) hand.selectFilters.Add(this);
        }

        // Apre il pannello in attesa dell'anteprima e adatta i comandi XR all'analisi.
        public void ShowSpecimen(Texture image)
        {
            if (!IsReady) throw new InvalidOperationException("Pannello di analisi non collegato.");

            bool wasVisible = IsVisible;
            IsVisible = true;
            view.SetVisible(true);
            input?.Open(scanner ? scanner.hands : Array.Empty<XRBaseInteractor>(), attachments);
            Recenter();
            HintManager.SetAnalysisPanelOpen(true);
            view.ShowResult(image, "Preparazione del reperto per la guida IA...");
            view.SetTransferAnimationActive(true);

            if (wasVisible) return;
            MuseumUIAudio.PlayPanelOpen();
            VisibilityChanged?.Invoke(true);
        }

        // Rilegge lo storico del reperto ogni volta che deve comparire una risposta.
        public void RestoreDialogue()
        {
            if (IsVisible && scanner) view.ShowDialogue(scanner.Dialogue);
        }

        internal void ShowPendingUserQuestion(string text)
        {
            if (IsVisible) view?.ShowPendingUserQuestion(text);
        }

        public void ReceiveAnswer(string answer, bool succeeded)
        {
            if (!IsVisible) return;
            if (succeeded)
                RestoreDialogue();
            else
                view.ReceiveError(answer);
        }

        public void FinishTransferAnimation() => view?.SetTransferAnimationActive(false);
        public void SetWaiting() => view?.SetWaiting();

        internal void SetVoiceStatus(VoicePhase phase, string message, bool blocksQuestions) =>
            view?.SetVoiceStatus(phase, message, blocksQuestions);

        internal void SetMessageAudioState(int exchangeIndex, bool isLoading, bool isPlaying) =>
            view?.SetMessageAudioState(exchangeIndex, isLoading, isPlaying);

        public bool TryGetModelFrame(out Vector3 center, out float side)
        {
            if (view != null) return view.TryGetModelFrame(out center, out side);
            center = Vector3.zero;
            side = 0f;
            return false;
        }

        void RetryIntroduction()
        {
            if (scanner)
                scanner.RequestIntroduction(ReceiveAnswer);
            else
                ReceiveAnswer("Scanner non collegato.", false);
        }

        void BeginVoice()
        {
            if (scanner) scanner.BeginVoiceQuestion();
        }

        void EndVoice()
        {
            if (scanner) scanner.EndVoiceQuestion();
        }

        void ToggleMessageAudio(int exchangeIndex)
        {
            if (scanner) scanner.ToggleMessageAudio(exchangeIndex);
        }

        void RotateModel(Vector2 degrees)
        {
            if (scanner) scanner.RotateModel(degrees);
        }

        void ResetModel()
        {
            if (scanner) scanner.ResetModel();
        }

        // Chiude la vista, restituisce i comandi XR e chiede allo scanner di liberare il reperto.
        public void CloseResult()
        {
            bool wasVisible = IsVisible;
            IsVisible = false;
            HintManager.SetAnalysisPanelOpen(false);
            leftStick = Vector2.zero;
            rightStick = Vector2.zero;
            view?.SetVisible(false);
            input?.Close();
            if (scanner) scanner.ReleaseSpecimen();

            if (!wasVisible) return;
            MuseumUIAudio.PlayPanelClose();
            VisibilityChanged?.Invoke(false);
        }

        public void Recenter()
        {
            if (!centerEye) return;
            input?.ReleaseGrab();
            var forward = Vector3.ProjectOnPlane(centerEye.forward, Vector3.up);
            if (forward.sqrMagnitude < .01f) forward = Vector3.forward;
            forward.Normalize();
            transform.localScale = Vector3.one * panelScale;
            transform.SetPositionAndRotation(centerEye.position + forward * distance, Quaternion.LookRotation(forward, Vector3.up));
        }

        internal void SetStickInput(Vector2 left, Vector2 right)
        {
            leftStick = left;
            rightStick = right;
        }

        void LateUpdate()
        {
            if (!IsReady || !IsVisible) return;
            if (!scanner || !scanner.HasHeldSpecimen)
            {
                CloseResult();
                return;
            }
            if (scanner.IsTransitioning) return;
            input?.Update(Time.unscaledDeltaTime, leftStick, rightStick);
            scanner.RefreshPreview();
        }

        void OnDisable()
        {
            CloseResult();
            if (scanner)
                foreach (var hand in scanner.hands)
                    if (hand) hand.selectFilters.Remove(this);

            input?.Dispose();
            view?.Unbind();
            view = null;
            input = null;
        }
    }
}
