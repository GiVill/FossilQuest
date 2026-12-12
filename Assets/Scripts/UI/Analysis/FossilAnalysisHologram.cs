using System.Collections.Generic;
using FossilAR.Analysis;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.UI.Analysis
{
    /// <summary>Sovrappone un ologramma alle mesh dei reperti ancora da analizzare.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class FossilAnalysisHologram : MonoBehaviour
    {
        public FossilAnalysisSettings settings;
        const string OverlayName = "AnalysisHologram_Runtime";
        readonly List<(MeshRenderer overlay, MeshRenderer source)> overlays = new();
        IFossilAnalysisTarget target;
        internal MeshRenderer[] SourceRenderers { get; private set; }

        internal static bool IsSourceMesh(MeshRenderer renderer) =>
            renderer && renderer.name != OverlayName && !renderer.GetComponentInParent<DirtClump>();

        void Awake()
        {
            target = GetComponent<IFossilAnalysisTarget>();
            var allRenderers = GetComponentsInChildren<MeshRenderer>(true);
            var cleanSources = new List<MeshRenderer>(allRenderers.Length);
            foreach (var renderer in allRenderers)
            {
                if (IsSourceMesh(renderer))
                    cleanSources.Add(renderer);
            }
            SourceRenderers = cleanSources.ToArray();
            if (!settings || !settings.hologramMaterial) return;
            foreach (var renderer in SourceRenderers)
            {
                if (!renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var go = new GameObject(OverlayName, typeof(MeshFilter), typeof(MeshRenderer));
                go.layer = renderer.gameObject.layer;
                go.transform.SetParent(renderer.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var copy = go.GetComponent<MeshRenderer>();
                // Assegna il materiale olografico a ogni sottomesh della copia.
                var materials = new Material[filter.sharedMesh.subMeshCount];
                for (int i = 0; i < materials.Length; i++) materials[i] = settings.hologramMaterial;
                copy.sharedMaterials = materials;
                copy.enabled = false;
                copy.shadowCastingMode = ShadowCastingMode.Off;
                copy.receiveShadows = false;
                copy.lightProbeUsage = LightProbeUsage.Off;
                copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
                overlays.Add((copy, renderer));
            }
        }
        void LateUpdate()
        {
            bool show = target?.IsAvailableForAnalysis == true && !target.Dialogue.HasIntroduction;
            foreach (var (overlay, source) in overlays)
                if (overlay) overlay.enabled = show && source && source.enabled;
        }

        void OnDisable()
        {
            foreach (var (overlay, _) in overlays)
                if (overlay) overlay.enabled = false;
        }

        void OnDestroy()
        {
            // L'ologramma segue posizione, rotazione e scala della mesh di cui è figlio.
            foreach (var (overlay, _) in overlays)
                if (overlay) Destroy(overlay.gameObject);
        }
    }
}
