using System;
using FossilAR.UI.Analysis;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Rappresenta una singola sessione di analisi aperta: coordina la custodia XR del reperto
    /// (FossilAnalysisGripSession), la sua anteprima 3D nel pannello (FossilPreviewRenderer)
    /// e l'animazione iniziale di volo del modello dalla mano al pannello (FossilTransferAnimation).
    /// </summary>
    internal sealed class FossilAnalysisSession : IDisposable
    {
        // Custodia XR che tiene il reperto legato alla mano finché il pannello è aperto.
        private readonly FossilAnalysisGripSession grip;
        // Visibilità originale delle mesh del reperto (salvata prima di nasconderlo durante l'analisi).
        private (MeshRenderer renderer, bool visible)[] originalMeshes = Array.Empty<(MeshRenderer, bool)>();
        private bool disposed;

        public IFossilAnalysisTarget Target { get; }             // Reperto attualmente analizzato.
        public FossilPreviewRenderer Preview { get; private set; }   // Camera/RenderTexture che disegna il modello 3D nel pannello.
        public FossilTransferAnimation Transfer { get; private set; } // Animazione iniziale di volo del modello verso il pannello.

        // Resta valido finché il reperto è custodito dalla sessione di presa.
        public bool HasSpecimen => !disposed && Target.IsAvailableForAnalysis && grip && grip.Owns(Target.Grab);

        private FossilAnalysisSession(IFossilAnalysisTarget target, FossilAnalysisGripSession grip)
        {
            Target = target;
            this.grip = grip;
        }

        // Acquisisce la custodia XR del reperto nella mano; restituisce null se il reperto non è più afferrato.
        public static FossilAnalysisSession TryAcquire(IFossilAnalysisTarget target, XRBaseInputInteractor hand)
        {
            var grip = FossilAnalysisGripSession.Acquire(hand, target.Grab);
            return grip ? new FossilAnalysisSession(target, grip) : null;
        }

        // Crea il renderer 3D del reperto e avvia l'animazione di trasferimento dalla mano alla cornice del pannello.
        public void PreparePreview(FossilAnalysisSettings settings)
        {
            var source = Target.Grab.gameObject;
            var renderers = FossilPreviewRenderer.SourceMeshes(source);
            Preview = new FossilPreviewRenderer(source, renderers, settings.previewResolution, Target.AnalysisProfile);

            // Salva la visibilità originale delle mesh per ripristinarla alla chiusura.
            originalMeshes = new (MeshRenderer, bool)[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
                originalMeshes[i] = (renderers[i], renderers[i] && renderers[i].enabled);

            Preview.RenderIfDirty();
            Transfer = new FossilTransferAnimation(Preview, source.transform, settings);
        }

        // A pannello aperto nasconde il reperto originale in mano (sostituito dall'ologramma) e abilita la presa del pannello.
        public void StartPanelInteraction(XRGrabInteractable panelGrab)
        {
            if (grip)
                grip.AllowPanelGrab(panelGrab);
            foreach (var (renderer, _) in originalMeshes)
                if (renderer)
                    renderer.enabled = false;
        }

        // Chiude e rilascia l'animazione iniziale di volo una volta che il modello ha raggiunto il pannello.
        public void FinishTransfer()
        {
            Transfer?.Dispose();
            Transfer = null;
        }

        // Chiude la sessione: restituisce il reperto alla mano, riaccende le mesh originali e libera la RenderTexture.
        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;

            try
            {
                if (grip)
                    grip.FinishAnalysis();
            }
            finally
            {
                FinishTransfer();
                foreach (var (renderer, visible) in originalMeshes)
                    if (renderer)
                        renderer.enabled = visible;

                Preview?.Dispose();
                Preview = null;
            }
        }
    }
}
