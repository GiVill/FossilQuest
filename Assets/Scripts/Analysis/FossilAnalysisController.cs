using System;
using FossilAR.AI;
using FossilAR.Excavation;
using FossilAR.Triceratops;
using FossilAR.UI.Analysis;
using FossilAR.UI.Hints;
using FossilAR.UI.Settings;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Analysis
{
    /// <summary>Collega il reperto in mano al pannello e alla guida IA.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(LLMManager))]
    public sealed class FossilAnalysisController : MonoBehaviour
    {
        public AnalysisPanel resultUI;
        public XRBaseInteractor[] hands = Array.Empty<XRBaseInteractor>();
        public FossilAnalysisSettings presentation;
        LLMManager client;
        FossilPreviewRenderer model;
        int requestVersion;
        IFossilAnalysisTarget source;
        (MeshRenderer renderer, bool visible)[] sourceMeshes;
        FossilTransferAnimation transferAnimation;
        FossilAnalysisHintController hints;
        FossilAnalysisGripSession gripSession;
        AnalysisVoiceChat voice;
        public bool IsTransitioning => transferAnimation != null;
        public FossilDialogueHistory Dialogue => source?.Dialogue;
        public bool HasHeldSpecimen => source?.IsAvailableForAnalysis == true &&
            ((gripSession && gripSession.Owns(source.Grab)) || HeldByOurHands(source.Grab));
        public bool HasHeldAnalyzableSpecimen => FindHeld(out _) != null;
        public bool HasHeldDirtySpecimen => FindHeldDirty(out _) != null;

        bool IsBusy => client && client.IsBusy;
        bool CanUsePanel => isActiveAndEnabled && resultUI && resultUI.IsVisible &&
            HasHeldSpecimen && !IsTransitioning;

        void Awake()
        {
            client = GetComponent<LLMManager>();
        }
        void Update()
        {
            if (resultUI && resultUI.IsVisible && !HasHeldSpecimen) resultUI.CloseResult();
        }
        void LateUpdate()
        {
            if (!presentation || !resultUI || !resultUI.IsReady) return;
            HintManager.SetAnalysisPanelOpen(resultUI.IsVisible);
            if (resultUI.IsVisible)
            {
                hints?.Hide();
                UpdateTransferAnimation();
                return;
            }

            (hints ??= new FossilAnalysisHintController(this)).Update();
        }

        // Aspetta che il reperto arrivi nel pannello, poi riprende la chat o chiede l'introduzione.
        void UpdateTransferAnimation()
        {
            if (transferAnimation == null) return;
            if (!HasHeldSpecimen)
            {
                resultUI.CloseResult();
                return;
            }

            try
            {
                if (!transferAnimation.AdvanceAnimation(resultUI)) return;
                transferAnimation.Dispose();
                transferAnimation = null;
                resultUI.FinishTransferAnimation();
                resultUI.RestoreDialogue();

                if (Dialogue.HasIntroduction) return;
                RequestIntroduction(resultUI.ReceiveAnswer);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                resultUI.CloseResult();
            }
        }

        internal IFossilAnalysisTarget FindHeld(out XRBaseInteractor selectedHand)
        {
            // Controlla prima l'ultima mano configurata, di norma la destra.
            for (int i = hands.Length - 1; i >= 0; i--)
            {
                var hand = hands[i];
                if (!hand) continue;
                foreach (var selected in hand.interactablesSelected)
                {
                    var target = selected.transform.GetComponent<IFossilAnalysisTarget>();
                    if (target?.IsAvailableForAnalysis == true)
                    {
                        selectedHand = hand;
                        return target;
                    }
                }
            }
            selectedHand = null;
            return null;
        }
        internal CleanableFossil FindHeldDirty(out XRBaseInteractor selectedHand)
        {
            for (int i = hands.Length - 1; i >= 0; i--)
            {
                var hand = hands[i];
                if (!hand) continue;
                foreach (var selected in hand.interactablesSelected)
                {
                    var piece = selected.transform.GetComponent<FossilAssemblyPiece>();
                    if (piece && piece.isActiveAndEnabled && !piece.IsPlaced && !piece.IsClean && piece.Cleanable)
                    {
                        selectedHand = hand;
                        return piece.Cleanable;
                    }
                }
            }
            selectedHand = null;
            return null;
        }
        bool HeldByOurHands(XRGrabInteractable grab)
        {
            foreach (var hand in hands)
                if (hand && hand.interactablesSelected.Contains(grab))
                    return true;

            return false;
        }

        // Il componente di presa custodisce l'originale mentre il pannello usa una copia visiva.
        public void ScanHeldFossil()
        {
            if (!resultUI || !resultUI.IsReady || resultUI.IsVisible || !presentation) return;

            var target = FindHeld(out _);
            if (target == null) return;
            var grab = target.Grab;
            XRBaseInputInteractor selectedHand = null;
            foreach (var hand in hands)
            {
                if (hand is not XRBaseInputInteractor inputHand || !inputHand.interactablesSelected.Contains(grab))
                    continue;

                selectedHand = inputHand;
                break;
            }
            if (!selectedHand) return;
            gripSession = FossilAnalysisGripSession.Acquire(selectedHand, grab);
            if (!gripSession) return;

            CancelPendingAnalysis();
            model?.Dispose();
            model = null;
            try
            {
                var renderers = FossilPreviewRenderer.SourceMeshes(grab.gameObject);
                model = new FossilPreviewRenderer(grab.gameObject, renderers, presentation.previewResolution, target.AnalysisProfile);
                source = target;
                // Salva la visibilità di ogni mesh per ripristinarla alla chiusura.
                sourceMeshes = new (MeshRenderer, bool)[renderers.Length];
                for (int i = 0; i < renderers.Length; i++)
                    sourceMeshes[i] = (renderers[i], renderers[i] && renderers[i].enabled);
                model.RenderIfDirty();
                transferAnimation = new FossilTransferAnimation(model, grab.transform, presentation);
                resultUI.ShowSpecimen(model.Texture);
                HintManager.RecordAnalysisOpened();
                hints?.Hide();
                gripSession.AllowPanelGrab(resultUI.PanelGrab);
                foreach (var (renderer, _) in sourceMeshes)
                    if (renderer) renderer.enabled = false;
            }
            catch (Exception exception)
            {
                resultUI.CloseResult();
                Debug.LogException(exception, this);
            }
        }

        public void RotateModel(Vector2 degrees) => model?.Rotate(degrees);
        public void ResetModel() => model?.ResetRotation();
        public void RefreshPreview() => model?.RenderIfDirty();

        internal void RequestIntroduction(Action<string, bool> completed)
        {
            if (voice?.BlocksQuestions == true)
            {
                completed?.Invoke("Attendi la risposta alla domanda vocale.", false);
                return;
            }
            RequestAnswer(isIntroduction: true, transcript: null, completed);
        }

        internal void BeginVoiceQuestion()
        {
            if (!CanUsePanel || !client) return;
            if (IsBusy || voice?.BlocksQuestions == true) return;
            if (Dialogue?.HasIntroduction != true)
            {
                resultUI.SetVoiceStatus(VoicePhase.Notice, "Completa l’analisi del reperto per fare una domanda vocale.", false);
                return;
            }
            voice ??= new AnalysisVoiceChat(this);
            voice.Begin(client.Settings);
        }

        internal void EndVoiceQuestion() => voice?.End();
        internal void CancelVoiceQuestion() => voice?.Cancel();
        internal void AskSpoken(string transcript, Action<string, bool> completed) =>
            RequestAnswer(isIntroduction: false, transcript, completed);

        internal void ToggleMessageAudio(int exchangeIndex)
        {
            if (!CanUsePanel) return;
            if (IsBusy || voice?.BlocksQuestions == true) return;
            if (!SettingsStore.VoiceSpeechEnabled) return;
            var dialogue = Dialogue;
            if (dialogue == null || exchangeIndex < 0 || exchangeIndex >= dialogue.Exchanges.Count) return;
            voice ??= new AnalysisVoiceChat(this);
            voice.ToggleExchangeAudio(exchangeIndex, dialogue.Exchanges[exchangeIndex].Answer, client ? client.Settings : null);
        }

        // Con la voce attiva mostra l'introduzione quando parte la lettura.
        void ReadIntroduction(FossilDialogueHistory dialogue)
        {
            if (!CanUsePanel) return;
            if (!SettingsStore.VoiceSpeechEnabled || dialogue == null || dialogue.Exchanges.Count == 0)
            {
                resultUI.RestoreDialogue();
                return;
            }
            voice ??= new AnalysisVoiceChat(this);
            voice.SpeakExchange(0, dialogue.Exchanges[0].Answer, client ? client.Settings : null, revealWithAudio: true);
        }

        // Invia a Groq la scheda del reperto e il suo storico. Salva la risposta solo
        // se appartiene ancora alla richiesta in corso e al reperto aperto nel pannello.
        void RequestAnswer(bool isIntroduction, string transcript, Action<string, bool> completed)
        {
            if (!CanUsePanel || model == null)
            {
                completed?.Invoke("Il modello non è pronto per l'analisi. Chiudi e riapri il pannello con il fossile impugnato.", false);
                return;
            }
            var target = source;
            var dialogue = target.Dialogue;
            bool canAsk = isIntroduction
                ? !dialogue.HasIntroduction
                : dialogue.HasIntroduction && !string.IsNullOrWhiteSpace(transcript);
            if (!canAsk)
            {
                completed?.Invoke("Questa domanda non è disponibile.", false);
                return;
            }
            if (!client || !client.isActiveAndEnabled)
            {
                completed?.Invoke("Il servizio di analisi non è attivo.", false);
                return;
            }
            if (client.IsBusy)
            {
                completed?.Invoke("Attendi la risposta in corso.", false);
                return;
            }
            if (!client.HasApiKey)
            {
                completed?.Invoke("Configura la chiave Groq nelle impostazioni IA.", false);
                return;
            }
            var prompt = target.AnalysisPrompt;
            if (string.IsNullOrWhiteSpace(prompt))
            {
                completed?.Invoke("Assegna un Analysis Profile con un prompt a questo fossile.", false);
                return;
            }
            string question = isIntroduction ? FossilDialogueHistory.IntroductionPrompt : transcript;
            int version = ++requestVersion;
            try
            {
                if (isIntroduction)
                    resultUI.SetWaiting();

                client.Analyze(prompt, (response, succeeded) =>
                {
                    if (version != requestVersion || source != target || !CanUsePanel) return;
                    bool saved = succeeded && (isIntroduction
                        ? dialogue.TryCompleteIntroduction(response) : dialogue.TryCompleteSpoken(transcript, response));
                    if (saved && isIntroduction && SettingsStore.VoiceSpeechEnabled)
                    {
                        ReadIntroduction(dialogue);
                        return;
                    }
                    completed?.Invoke(response, saved);
                }, question, dialogue.CreateHistory());
            }
            catch (Exception exception)
            {
                completed?.Invoke("Impossibile preparare l'analisi del modello.", false);
                Debug.LogException(exception, this);
            }
        }

        internal void CancelPendingAnalysis()
        {
            ++requestVersion;
            if (client) client.Cancel();
        }

        // Alla chiusura ferma le richieste, ripristina il reperto originale e libera l'anteprima.
        public void ReleaseSpecimen()
        {
            CancelVoiceQuestion();
            CancelPendingAnalysis();
            if (gripSession) gripSession.FinishAnalysis();
            gripSession = null;
            transferAnimation?.Dispose();
            transferAnimation = null;

            if (sourceMeshes != null)
                foreach (var (renderer, visible) in sourceMeshes)
                    if (renderer) renderer.enabled = visible;

            sourceMeshes = null;
            source = null;
            model?.Dispose();
            model = null;
        }
        void OnApplicationPause(bool paused)
        {
            if (paused) CancelVoiceQuestion();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelVoiceQuestion();
        }
        void OnDisable()
        {
            hints?.Dispose();
            hints = null;

            if (resultUI && resultUI.scanner == this)
                resultUI.CloseResult();
            else
                ReleaseSpecimen();
        }
        void OnDestroy()
        {
            hints?.Dispose();
            hints = null;
            ReleaseSpecimen();
            voice?.Dispose();
            voice = null;
            FossilSpeechAudioCache.Clear();
        }
    }
}
