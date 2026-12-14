using System.Collections.Generic;
using FossilAR.Locomotion;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Gestisce la presa "toggle" degli attrezzi da scavo sulla mano XR (un clic per impugnare,
    /// un clic per rilasciare), nasconde il modello 3D del controller mentre lo strumento è in mano
    /// e permette di parcheggiare temporaneamente gli attrezzi quando si apre un pannello UI modale.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ToolEquipToggleSession : MonoBehaviour
    {
        // Stato salvato di uno strumento parcheggiato mentre un pannello UI modale è aperto.
        private sealed class ParkedToolEntry
        {
            public XRBaseInputInteractor Hand;
            public XRGrabInteractable Tool;
            public Rigidbody Body;
            public bool OriginalThrowOnDetach;
            public bool OriginalKinematic;
            public bool OriginalGravity;
            public bool OriginalCollisions;
            public readonly List<Renderer> DisabledRenderers = new();
            public readonly List<Collider> DisabledColliders = new();
        }

        private static readonly List<ParkedToolEntry> ParkedTools = new();

        private XRBaseInputInteractor hand;                         // Mano XR su cui è attiva la modalità Toggle.
        private XRGrabInteractable owner;                           // Strumento attualmente equipaggiato in modalità Toggle.
        private XRBaseInputInteractor.InputTriggerType originalTrigger; // Modalità Grip originale della mano da ripristinare.
        private bool originalKeepSelected;
        private bool leased;                                        // True finché la mano è in gestione Toggle.
        private int releasedFrame = -1;                             // Frame in cui lo strumento è stato rilasciato.

        // Riferimenti per nascondere il controller 3D senza disattivare il suo Animator.
        private Transform controllerVisual;
        private ControllerButtonHighlighter buttonHighlighter;
        private readonly List<Renderer> hiddenControllerRenderers = new();
        private bool controllerHidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ParkedTools.Clear();

        private static bool IsExcavationTool(XRGrabInteractable grab) =>
            grab && (grab.GetComponent<ExcavationToolBase>() || grab.GetComponent<ToolGuidanceProfile>());

        /// <summary>
        /// Parcheggia temporaneamente gli attrezzi tenuti in mano mentre un pannello UI (es. Analisi)
        /// è aperto, così il raggio UI del NearFarInteractor e il modello del controller tornano attivi.
        /// </summary>
        public static void ParkHeldToolsForUI(IEnumerable<XRBaseInteractor> hands)
        {
            HintManager.ClearToolHoverHint(null);
            HintManager.ClearToolWristHint(null);

            if (hands == null)
                return;

            var snapshot = new List<IXRSelectInteractable>(2);
            foreach (var candidate in hands)
            {
                if (candidate is not XRBaseInputInteractor inputHand || !inputHand || !inputHand.hasSelection)
                    continue;

                snapshot.Clear();
                foreach (var selected in inputHand.interactablesSelected)
                    snapshot.Add(selected);

                for (int i = 0; i < snapshot.Count; i++)
                {
                    if (snapshot[i] is not XRGrabInteractable tool || !IsExcavationTool(tool))
                        continue;

                    var entry = new ParkedToolEntry
                    {
                        Hand = inputHand,
                        Tool = tool,
                        Body = tool.GetComponent<Rigidbody>(),
                        OriginalThrowOnDetach = tool.throwOnDetach
                    };

                    tool.throwOnDetach = false;

                    if (inputHand.interactionManager && inputHand.interactablesSelected.Contains(tool))
                        inputHand.interactionManager.SelectExit((IXRSelectInteractor)inputHand, tool);

                    if (inputHand.TryGetComponent<ToolEquipToggleSession>(out var session))
                        session.Restore();

                    if (entry.Body)
                    {
                        entry.OriginalKinematic = entry.Body.isKinematic;
                        entry.OriginalGravity = entry.Body.useGravity;
                        entry.OriginalCollisions = entry.Body.detectCollisions;
                        if (!entry.Body.isKinematic)
                        {
                            entry.Body.linearVelocity = Vector3.zero;
                            entry.Body.angularVelocity = Vector3.zero;
                        }
                        entry.Body.useGravity = false;
                        entry.Body.isKinematic = true;
                        entry.Body.detectCollisions = false;
                    }

                    foreach (var r in tool.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!r || !r.enabled) continue;
                        r.enabled = false;
                        entry.DisabledRenderers.Add(r);
                    }

                    foreach (var c in tool.GetComponentsInChildren<Collider>(true))
                    {
                        if (!c || !c.enabled) continue;
                        c.enabled = false;
                        entry.DisabledColliders.Add(c);
                    }

                    ParkedTools.Add(entry);
                }
            }
        }

        /// <summary>
        /// Ripristina e riafferra automaticamente gli attrezzi parcheggiati da <see cref="ParkHeldToolsForUI"/>.
        /// </summary>
        public static void RestoreParkedToolsFromUI()
        {
            if (ParkedTools.Count == 0)
                return;

            var entries = new List<ParkedToolEntry>(ParkedTools);
            ParkedTools.Clear();

            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var tool = entry.Tool;
                if (!tool)
                    continue;

                for (int r = 0; r < entry.DisabledRenderers.Count; r++)
                    if (entry.DisabledRenderers[r])
                        entry.DisabledRenderers[r].enabled = true;

                for (int c = 0; c < entry.DisabledColliders.Count; c++)
                    if (entry.DisabledColliders[c])
                        entry.DisabledColliders[c].enabled = true;

                tool.throwOnDetach = entry.OriginalThrowOnDetach;

                if (entry.Body)
                {
                    entry.Body.isKinematic = entry.OriginalKinematic;
                    entry.Body.useGravity = entry.OriginalGravity;
                    entry.Body.detectCollisions = entry.OriginalCollisions;
                    if (!entry.Body.isKinematic)
                    {
                        entry.Body.linearVelocity = Vector3.zero;
                        entry.Body.angularVelocity = Vector3.zero;
                    }
                }

                var targetHand = entry.Hand;
                if (targetHand && targetHand.isActiveAndEnabled && tool.isActiveAndEnabled &&
                    !targetHand.hasSelection && !targetHand.isPerformingManualInteraction &&
                    targetHand.interactionManager && targetHand.interactionManager.isActiveAndEnabled &&
                    targetHand.interactionManager.IsRegistered((IXRInteractor)targetHand) &&
                    targetHand.interactionManager.IsRegistered((IXRInteractable)tool))
                {
                    targetHand.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                    targetHand.interactionManager.SelectEnter((IXRSelectInteractor)targetHand, tool);
                }
            }
        }

        // Attiva la modalità Toggle sulla mano finché lo strumento è equipaggiato e nasconde la mesh del controller.
        public static ToolEquipToggleSession Acquire(XRBaseInputInteractor hand, XRGrabInteractable tool)
        {
            var session = hand.GetComponent<ToolEquipToggleSession>();
            if (!session)
                session = hand.gameObject.AddComponent<ToolEquipToggleSession>();

            session.enabled = true;
            if (!session.leased)
            {
                session.hand = hand;
                session.originalTrigger = hand.selectActionTrigger;
                session.originalKeepSelected = hand.keepSelectedTargetValid;
                session.leased = true;
            }

            session.owner = tool;
            session.releasedFrame = -1;
            hand.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.Toggle;
            hand.keepSelectedTargetValid = true;

            if (tool)
                session.HideControllerMesh();

            return session;
        }

        // Segnala il rilascio dello strumento e riaccende subito il modello 3D del controller.
        public void Release(XRGrabInteractable tool)
        {
            if (!leased || !ReferenceEquals(owner, tool))
                return;

            owner = null;
            releasedFrame = Time.frameCount;
            RestoreControllerMesh();
        }

        private void LateUpdate()
        {
            if (!leased)
                return;

            if (!hand || !hand.isActiveAndEnabled)
            {
                Restore();
                return;
            }

            if (owner && hand.interactablesSelected.Contains(owner))
                return;

            if (releasedFrame < 0)
                releasedFrame = Time.frameCount;
            owner = null;
            RestoreControllerMesh();

            if (hand.hasSelection)
            {
                Restore();
                return;
            }

            // Attende il rilascio fisico del tasto Grip prima di ripristinare la modalità originale,
            // per evitare che la mano riafferri immediatamente lo strumento nello stesso frame.
            if (Time.frameCount > releasedFrame &&
                !hand.logicalSelectState.isPerformed &&
                !hand.logicalSelectState.wasPerformedThisFrame)
            {
                Restore();
            }
        }

        // Ripristina la modalità Grip originale della mano e la visibilità del controller.
        private void Restore()
        {
            RestoreControllerMesh();
            if (leased && hand)
            {
                hand.selectActionTrigger = originalTrigger;
                hand.keepSelectedTargetValid = originalKeepSelected;
            }
            leased = false;
            owner = null;
            hand = null;
            releasedFrame = -1;
        }

        // Nasconde i Renderer del modello 3D del controller per evitare compenetrazioni col manico dell'attrezzo.
        private void HideControllerMesh()
        {
            if (!hand)
                return;

            if (!controllerVisual)
            {
                buttonHighlighter = ControllerButtonHighlighter.ResolveForInteractor(hand);
                controllerVisual = buttonHighlighter ? buttonHighlighter.VisualRoot : null;
            }

            if (buttonHighlighter)
                buttonHighlighter.SetSuppressed(true);

            if (controllerHidden || !controllerVisual)
                return;

            hiddenControllerRenderers.Clear();
            // Spegne solo i Renderer così l'Animator del controller resta attivo e non blocca i tasti.
            foreach (var r in controllerVisual.GetComponentsInChildren<Renderer>(true))
            {
                if (!r || !r.enabled)
                    continue;
                r.enabled = false;
                hiddenControllerRenderers.Add(r);
            }
            controllerHidden = true;
        }

        private void RestoreControllerMesh()
        {
            if (controllerHidden)
            {
                for (int i = 0; i < hiddenControllerRenderers.Count; i++)
                    if (hiddenControllerRenderers[i])
                        hiddenControllerRenderers[i].enabled = true;
                hiddenControllerRenderers.Clear();
                controllerHidden = false;
            }

            if (buttonHighlighter)
                buttonHighlighter.SetSuppressed(false);
        }

        private void OnDisable() => Restore();
        private void OnDestroy() => Restore();
    }
}
