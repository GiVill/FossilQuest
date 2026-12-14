using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Triceratops
{
    /// <summary>
    /// Singolo alloggiamento sulla pedana del Triceratopo: mostra la sagoma trasparente guida
    /// finché è vuoto e, quando il pezzo corrispondente viene rilasciato entro snapDistance,
    /// lo disattiva e rende visibile il modello già allineato allo scheletro.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TriceratopsSocket : MonoBehaviour
    {
        // Stati visivi dell'alloggiamento: spento, sagoma guida trasparente, oppure osso montato definitivo.
        private enum VisualState { Hidden, Guide, Mounted }

        [SerializeField] private FossilPartId partId;      // Identificativo del pezzo che questo alloggiamento accetta.
        [SerializeField] private Transform anchor;         // Punto 3D di riferimento per la distanza di aggancio e l'audio.
        [SerializeField] private Transform assembledModel; // Modello già posizionato nello scheletro sulla pedana.
        [SerializeField] private Material guideMaterial;   // Materiale semi-trasparente usato per l'anteprima guida.
        [SerializeField, Min(.05f)] private float snapDistance = .35f; // Raggio di aggancio attorno ad anchor.

        private Renderer[] visuals;
        // Materiali e ombre originali salvati all'avvio per ripristinarli quando passa da Guide a Mounted.
        private (Material[] Materials, ShadowCastingMode Shadows, bool ReceiveShadows)[] originalVisuals;
        private VisualState? visualState;

        public FossilPartId PartId => partId;
        public Transform Anchor => anchor;
        public Transform AssembledModel => assembledModel;
        public float SnapDistance => snapDistance;
        public bool IsFilled { get; private set; }

        // Memorizza i materiali e le ombre del modello montato prima di usare la versione guida.
        internal void Initialize()
        {
            if (visuals != null)
                return;
            visuals = assembledModel ? assembledModel.GetComponentsInChildren<Renderer>(true) : Array.Empty<Renderer>();
            originalVisuals = new (Material[], ShadowCastingMode, bool)[visuals.Length];
            for (int i = 0; i < visuals.Length; i++)
            {
                var renderer = visuals[i];
                originalVisuals[i] = (renderer.sharedMaterials, renderer.shadowCastingMode, renderer.receiveShadows);
            }

            SetVisualState(VisualState.Hidden);
        }

        internal bool Matches(FossilAssemblyPiece piece) => piece && piece.PartId == partId;

        // Suggerimenti e aggancio usano lo stesso raggio e misurano la distanza dal pivot del pezzo.
        internal bool InRange(FossilAssemblyPiece piece)
        {
            return Matches(piece) && anchor && piece.AssemblyPivot &&
                   (piece.AssemblyPivot.position - anchor.position).sqrMagnitude <= snapDistance * snapDistance;
        }

        // Se il rilascio è valido, sostituisce il pezzo fisico con il modello montato.
        internal bool TryPlace(FossilAssemblyPiece piece, float now)
        {
            if (IsFilled || !assembledModel || !InRange(piece) || !piece.CanDock(now))
                return false;

            IsFilled = true;
            piece.CommitPlacement(transform);
            SetVisualState(VisualState.Mounted);
            return true;
        }

        // Una guida accesa mostra l'anteprima trasparente finché l'alloggiamento è vuoto.
        internal void ShowGuide(bool show)
        {
            if (IsFilled)
                SetVisualState(VisualState.Mounted);
            else
                SetVisualState(show && guideMaterial ? VisualState.Guide : VisualState.Hidden);
        }

        // Spegne il modello statico del socket quando parte il modello animato della ricompensa finale.
        internal void HideForReward() => SetVisualState(VisualState.Hidden);

        // Mostra la guida, ripristina i materiali del modello montato oppure spegne i renderer.
        private void SetVisualState(VisualState state)
        {
            if (visualState == state)
                return;
            visualState = state;
            for (int i = 0; i < visuals.Length; i++)
            {
                var renderer = visuals[i];
                if (renderer == null)
                    continue;
                renderer.enabled = state != VisualState.Hidden;
                if (state == VisualState.Hidden)
                    continue;

                var original = originalVisuals[i];
                if (state == VisualState.Guide)
                {
                    var guides = new Material[original.Materials.Length];
                    Array.Fill(guides, guideMaterial);
                    renderer.sharedMaterials = guides;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                else
                {
                    renderer.sharedMaterials = original.Materials;
                    renderer.shadowCastingMode = original.Shadows;
                    renderer.receiveShadows = original.ReceiveShadows;
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (anchor != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(anchor.position, snapDistance);
            }
        }
    }
}
