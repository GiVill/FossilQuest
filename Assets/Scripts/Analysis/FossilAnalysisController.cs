using System;
using FossilAR.AI;
using FossilAR.Excavation;
using FossilAR.Triceratops;
using FossilAR.UI.Analysis;
using FossilAR.UI.Hints;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Controller principale dell'analisi dei reperti: individua il fossile tenuto in mano,
    /// apre la FossilAnalysisSession con anteprima 3D/ologramma e coordina la conversazione IA (file .Dialogue.cs).
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(LLMManager))]
    public sealed partial class FossilAnalysisController : MonoBehaviour
    {
        // Riferimenti configurati in Inspector: pannello risultati, interactor delle mani e impostazioni grafiche.
        public AnalysisPanel resultUI;
        public XRBaseInteractor[] hands = Array.Empty<XRBaseInteractor>();
        public FossilAnalysisSettings presentation;

        // Sessione attiva durante l'apertura del pannello (null quando il pannello è chiuso).
        FossilAnalysisSession session;
        // Suggerimento fluttuante vicino alla mano quando si impugna un reperto analizzabile o sporco.
        FossilAnalysisHintController hints;

        public bool HasHeldAnalyzableSpecimen => FindHeld(out _) != null;
        public bool HasHeldDirtySpecimen => FindHeldDirty(out _) != null;

        void Awake()
        {
            client = GetComponent<LLMManager>();
        }

        // A pannello chiuso aggiorna i suggerimenti sulla mano; a pannello aperto gestisce
        // chiusura automatica, animazione iniziale di volo e aggiornamento della preview 3D.
        void LateUpdate()
        {
            if (!resultUI || !resultUI.IsReady) return;
            if (!resultUI.IsVisible)
            {
                if (presentation) (hints ??= new FossilAnalysisHintController(this)).Update();
                return;
            }

            if (session?.HasSpecimen != true)
            {
                CloseAnalysis();
                return;
            }

            if (session.Transfer is { } animation)
            {
                UpdateTransferAnimation(animation);
                return;
            }

            resultUI.UpdateXRInteraction();
            session?.Preview?.RenderIfDirty();
        }

        // Il pannello calcola la cornice. L'animazione riceve solo le coordinate del punto di arrivo.
        void UpdateTransferAnimation(FossilTransferAnimation animation)
        {
            try
            {
                if (resultUI.TryGetModelFrame(out var center, out var side))
                {
                    Vector3? eyePosition = resultUI.centerEye ? resultUI.centerEye.position : null;
                    if (!animation.AdvanceAnimation(center, side, resultUI.transform.rotation, eyePosition))
                        return;
                }
                else if (!animation.LayoutWaitExpired)
                {
                    return;
                }

                // Se la cornice tarda, passa direttamente alla texture e avvia l'analisi.
                session.FinishTransfer();
                resultUI.FinishTransferAnimation();
                ShowDialogue();

                if (Dialogue?.HasIntroduction == false)
                    RequestIntroduction();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                CloseAnalysis();
            }
        }

        // Cerca tra le mani un reperto pronto per l'analisi (pulito e disponibile).
        internal IFossilAnalysisTarget FindHeld(out XRBaseInteractor selectedHand) =>
            FindHeldTarget<IFossilAnalysisTarget>(GetAnalyzableTarget, out selectedHand);

        // Cerca tra le mani un pezzo del Triceratopo ancora sporco di terra (per mostrare il suggerimento pennello).
        internal CleanableFossil FindHeldDirty(out XRBaseInteractor selectedHand) =>
            FindHeldTarget<CleanableFossil>(GetDirtyFossil, out selectedHand);

        // Scorre le mani configurate e restituisce il primo oggetto afferrato che soddisfa il filtro.
        T FindHeldTarget<T>(Func<Transform, T> getTarget, out XRBaseInteractor selectedHand) where T : class
        {
            // Controlla prima l'ultima mano configurata, di norma la destra.
            for (int i = hands.Length - 1; i >= 0; i--)
            {
                var hand = hands[i];
                if (!hand) continue;
                foreach (var selected in hand.interactablesSelected)
                {
                    var target = getTarget(selected.transform);
                    if (target == null) continue;
                    selectedHand = hand;
                    return target;
                }
            }
            selectedHand = null;
            return null;
        }

        static IFossilAnalysisTarget GetAnalyzableTarget(Transform selected)
        {
            var target = selected.GetComponent<IFossilAnalysisTarget>();
            return target?.IsAvailableForAnalysis == true ? target : null;
        }

        static CleanableFossil GetDirtyFossil(Transform selected)
        {
            var piece = selected.GetComponent<FossilAssemblyPiece>();
            return piece && piece.isActiveAndEnabled && !piece.IsPlaced && !piece.IsClean && piece.Cleanable
                ? piece.Cleanable : null;
        }

        /// <summary>Apre l'analisi del reperto impugnato e prepara la sua anteprima.</summary>
        public void ScanHeldFossil()
        {
            if (session != null || !resultUI || resultUI.scanner != this ||
                !resultUI.IsReady || resultUI.IsVisible || !presentation) return;

            var target = FindHeld(out var hand);
            if (target == null || hand is not XRBaseInputInteractor inputHand) return;

            try
            {
                var openedSession = FossilAnalysisSession.TryAcquire(target, inputHand);
                if (openedSession == null) return;

                // Registra subito la sessione per poter liberare la presa se la preparazione fallisce.
                session = openedSession;
                CancelPendingAnalysis();
                openedSession.PreparePreview(presentation);
                resultUI.ShowSpecimen(openedSession.Preview.Texture);
                // Un listener della notifica di apertura può aver già chiuso il pannello.
                if (session != openedSession) return;

                openedSession.StartPanelInteraction(resultUI.PanelGrab);
                HintManager.RecordAnalysisOpened();
                hints?.Hide();
            }
            catch (Exception exception)
            {
                CloseAnalysis();
                Debug.LogException(exception, this);
            }
        }

        // Comandi di rotazione del modello 3D chiamati dal pannello (drag con il raggio o pulsante reset).
        public void RotateModel(Vector2 degrees) => session?.Preview?.Rotate(degrees);
        public void ResetModel() => session?.Preview?.ResetRotation();

        /// <summary>Chiude il pannello e libera la sessione, anche se la UI è già stata disattivata.</summary>
        internal void CloseAnalysis()
        {
            try
            {
                if (resultUI && resultUI.scanner == this)
                    resultUI.HideResult();
            }
            finally
            {
                ReleaseSession();
            }
        }

        // Il pannello restituisce prima i comandi XR. A quel punto si può ridare il reperto alla mano.
        void ReleaseSession()
        {
            var closingSession = session;
            if (closingSession == null) return;

            session = null;
            try
            {
                CancelVoiceQuestion();
                CancelPendingAnalysis();
            }
            finally
            {
                closingSession.Dispose();
            }
        }
        // Alla disattivazione chiude il pannello e libera la sessione in modo sicuro.
        void OnDisable()
        {
            hints?.Dispose();
            hints = null;

            CloseAnalysis();
        }

        // Alla distruzione rilascia la chat vocale e svuota la cache audio TTS.
        void OnDestroy()
        {
            voice?.Dispose();
            voice = null;
            FossilSpeechAudioCache.Clear();
        }
    }
}
