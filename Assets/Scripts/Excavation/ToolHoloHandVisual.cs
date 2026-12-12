using System.Collections.Generic;
using FossilAR.Locomotion;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Hides the 3D Meta Quest Touch Plus controller renderers (without deactivating the Animator GameObject)
    /// on a single hand while an excavation tool is equipped, so handles never clip into the controller mesh.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ToolHoloHandVisual : MonoBehaviour
    {
        private XRBaseInputInteractor interactor;
        private Transform controllerVisual;
        private ControllerButtonHighlighter buttonHighlighter;

        private readonly List<Renderer> hiddenControllerRenderers = new();
        private bool controllerHidden;

        public static ToolHoloHandVisual GetOrCreate(XRBaseInputInteractor hand)
        {
            if (!hand)
                return null;

            var visual = hand.GetComponent<ToolHoloHandVisual>();
            if (!visual)
                visual = hand.gameObject.AddComponent<ToolHoloHandVisual>();
            visual.BindInteractor(hand);
            return visual;
        }

        private void BindInteractor(XRBaseInputInteractor hand)
        {
            if (interactor == hand && controllerVisual)
                return;

            interactor = hand;
            ResolveControllerVisual();
        }

        // Nasconde il modello del controller mentre la mano impugna un attrezzo.
        public void Show()
        {
            if (!interactor)
                return;

            if (!controllerVisual)
                ResolveControllerVisual();

            HideControllerMesh();
        }

        public void Hide()
        {
            RestoreControllerMesh();
        }

        private void HideControllerMesh()
        {
            if (buttonHighlighter)
                buttonHighlighter.SetSuppressed(true);

            if (controllerHidden || !controllerVisual)
                return;

            hiddenControllerRenderers.Clear();
            // Toggle ONLY Renderer.enabled so the Touch Plus Animator stays active and never freezes/resets button poses.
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
                {
                    if (hiddenControllerRenderers[i])
                        hiddenControllerRenderers[i].enabled = true;
                }
                hiddenControllerRenderers.Clear();
                controllerHidden = false;
            }

            if (buttonHighlighter)
                buttonHighlighter.SetSuppressed(false);
        }

        private void ResolveControllerVisual()
        {
            buttonHighlighter = ControllerButtonHighlighter.ResolveForInteractor(interactor);
            controllerVisual = buttonHighlighter ? buttonHighlighter.VisualRoot : null;
        }

        private void OnDisable()
        {
            if (controllerHidden)
                Hide();
        }

        private void OnDestroy()
        {
            RestoreControllerMesh();
        }
    }
}
