using System.Collections.Generic;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Non-destructive overlay. The original materials and collision geometry stay intact.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(FossilAssemblyPiece))]
public sealed class FossilAnalysisVisual : MonoBehaviour
{
    public FossilAnalysisSettings settings;
    public const string OverlayName = "AnalysisHologram_Runtime";
    readonly List<MeshRenderer> overlays = new List<MeshRenderer>();
    readonly List<MeshRenderer> overlaySources = new List<MeshRenderer>();
    FossilAssemblyPiece piece;
    XRGrabInteractable grab;
    public MeshRenderer[] SourceRenderers { get; private set; }
    void Awake()
    {
        piece = GetComponent<FossilAssemblyPiece>(); grab = GetComponent<XRGrabInteractable>();
        SourceRenderers = GetComponentsInChildren<MeshRenderer>(true);
        if (!settings || !settings.hologramMaterial) return;
        foreach (var renderer in SourceRenderers)
        {
            if (!renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
            var go = new GameObject(OverlayName, typeof(MeshFilter), typeof(MeshRenderer));
            go.layer = renderer.gameObject.layer;
            go.transform.SetParent(renderer.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var copy = go.GetComponent<MeshRenderer>();
            // Preserve submesh coverage without changing the original materials.
            var materials = new Material[filter.sharedMesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = settings.hologramMaterial;
            copy.sharedMaterials = materials; copy.enabled = false;
            copy.shadowCastingMode = ShadowCastingMode.Off; copy.receiveShadows = false;
            copy.lightProbeUsage = LightProbeUsage.Off; copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
            overlays.Add(copy); overlaySources.Add(renderer);
        }
    }
    void LateUpdate()
    {
        bool show = piece && !piece.IsAnalyzed && !piece.IsPlaced && grab && grab.enabled;
        for (int i = 0; i < overlays.Count; i++)
            if (overlays[i]) overlays[i].enabled = show && overlaySources[i] && overlaySources[i].enabled;
    }
    void OnDisable() { foreach (var renderer in overlays) if (renderer) renderer.enabled = false; }
    void OnDestroy()
    {
        // Overlays are children of the original meshes so they follow their exact transforms.
        foreach (var renderer in overlays) if (renderer) Destroy(renderer.gameObject);
    }
}
