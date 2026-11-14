using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Mesh-only copy. No physics, interactables or gameplay scripts are cloned.</summary>
public sealed class FossilModelPreview : IDisposable
{
    public const string LayerName = "FossilPreview";
    public RenderTexture Texture { get; private set; }
    GameObject stage;
    Transform pivot;
    Camera camera;
    Quaternion initialRotation;
    bool dirty = true;
    float nextRender;
    public Quaternion InitialRotation => initialRotation;
    public Vector3 SourceLocalCenter { get; private set; }
    public float SourceSize { get; private set; }
    public float OrthographicSize => camera.orthographicSize;
    public static MeshRenderer[] SourceMeshes(GameObject source)
    {
        var effect = source.GetComponent<FossilAnalysisVisual>();
        return effect && effect.SourceRenderers != null ? effect.SourceRenderers :
            source.GetComponentsInChildren<MeshRenderer>().Where(r => r.name != FossilAnalysisVisual.OverlayName).ToArray();
    }
    public FossilModelPreview(GameObject source, int resolution = 768)
    {
        int layer = LayerMask.NameToLayer(LayerName);
        if (layer < 0) throw new InvalidOperationException("Configura il layer FossilPreview con il comando di preparazione IA.");
        try
        {
            stage = new GameObject("Fossil model preview") { layer = layer };
            stage.transform.position = new Vector3(0, -10000, 0);
            pivot = new GameObject("Rotation").transform; pivot.SetParent(stage.transform, false);
            var content = new GameObject("Visuals").transform; content.SetParent(pivot, false);
            bool first = true; Bounds bounds = default;
            foreach (var renderer in SourceMeshes(source))
            {
                if (!renderer || !renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var item = new GameObject(filter.name, typeof(MeshFilter), typeof(MeshRenderer));
                item.layer = layer; item.transform.SetParent(content, false);
                item.transform.localPosition = Vector3.Scale(source.transform.InverseTransformPoint(filter.transform.position), source.transform.lossyScale);
                item.transform.localRotation = Quaternion.Inverse(source.transform.rotation) * filter.transform.rotation;
                item.transform.localScale = filter.transform.lossyScale;
                item.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var copy = item.GetComponent<MeshRenderer>(); copy.sharedMaterials = renderer.sharedMaterials;
                copy.shadowCastingMode = ShadowCastingMode.Off; copy.receiveShadows = false;
                copy.lightProbeUsage = LightProbeUsage.Off; copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
                copy.allowOcclusionWhenDynamic = false;
                if (first) { bounds = copy.bounds; first = false; } else bounds.Encapsulate(copy.bounds);
            }
            if (first) throw new InvalidOperationException("Il fossile non contiene mesh visibili.");
            var rootCenter = bounds.center - stage.transform.position;
            var scale = source.transform.lossyScale;
            SourceLocalCenter = new Vector3(rootCenter.x / scale.x, rootCenter.y / scale.y, rootCenter.z / scale.z);
            SourceSize = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, .001f);
            content.localPosition = stage.transform.position - bounds.center;
            content.localScale = Vector3.one / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, .001f);
            content.localPosition *= content.localScale.x;
            // Show the broad face first instead of the end of a long bone or ribcage.
            var size = bounds.size;
            var face = size.x <= size.y && size.x <= size.z ? Quaternion.Euler(0, 90, 0) :
                size.y <= size.z ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
            initialRotation = Quaternion.Euler(12, -20, 0) * face; pivot.localRotation = initialRotation;
            resolution = Mathf.Clamp(resolution, 256, 1024);
            Texture = new RenderTexture(resolution, resolution, 24, RenderTextureFormat.ARGB32)
            { name = "FossilModelPreview", antiAliasing = 2, useMipMap = false, hideFlags = HideFlags.DontSave };
            Texture.Create();
            var cameraObject = new GameObject("Preview camera", typeof(Camera)); cameraObject.transform.SetParent(stage.transform, false);
            camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
            camera.transform.localPosition = new Vector3(0, 0, -2.5f);
            camera.orthographic = true;
            camera.orthographicSize = bounds.extents.magnitude * content.localScale.x * 1.12f;
            camera.aspect = 1;
            camera.nearClipPlane = .1f; camera.farClipPlane = 5;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.047f, .078f, .094f, 1);
            camera.cullingMask = 1 << layer; camera.allowHDR = false; camera.allowMSAA = true;
            camera.useOcclusionCulling = false;
            var data = camera.GetUniversalAdditionalCameraData(); data.allowXRRendering = false;
            data.renderPostProcessing = false; data.renderShadows = false;
            data.requiresColorOption = CameraOverrideOption.Off; data.requiresDepthOption = CameraOverrideOption.Off;
            var lamp = new GameObject("Preview light", typeof(Light)); lamp.transform.SetParent(stage.transform, false);
            lamp.transform.localPosition = new Vector3(-1.2f, 1.5f, -1.5f);
            var light = lamp.GetComponent<Light>(); light.type = LightType.Point;
            light.range = 8; light.intensity = 9; light.shadows = LightShadows.None; light.cullingMask = 1 << layer;
        }
        catch { Dispose(); throw; }
    }
    public void Rotate(Vector2 degrees)
    {
        if (!pivot || degrees.sqrMagnitude < .000001f) return;
        pivot.localRotation = Quaternion.AngleAxis(degrees.x, Vector3.up) * pivot.localRotation;
        pivot.localRotation = Quaternion.AngleAxis(degrees.y, Vector3.right) * pivot.localRotation; dirty = true;
    }
    public Transform CreateTransferCopy(int layer)
    {
        var copy = UnityEngine.Object.Instantiate(pivot.gameObject).transform;
        copy.name = "AnalysisTransfer_Runtime";
        foreach (var child in copy.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
        return copy;
    }
    public void ResetRotation() { if (pivot) pivot.localRotation = initialRotation; dirty = true; }
    public void RenderIfDirty() { if (dirty && Time.unscaledTime >= nextRender) RenderNow(); }
    void RenderNow()
    {
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = Texture };
        if (!RenderPipeline.SupportsRenderRequest(camera, request)) throw new InvalidOperationException("Renderer anteprima URP non disponibile.");
        RenderPipeline.SubmitRenderRequest(camera, request); dirty = false; nextRender = Time.unscaledTime + 1f / 30;
    }
    public void Dispose()
    {
        if (stage) { stage.SetActive(false); UnityEngine.Object.Destroy(stage); } stage = null;
        if (Texture) { Texture.Release(); UnityEngine.Object.Destroy(Texture); } Texture = null;
    }
}
