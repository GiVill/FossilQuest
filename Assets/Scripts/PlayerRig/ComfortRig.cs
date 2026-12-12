using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Attachment;

namespace FossilAR.Locomotion
{
    [DisallowMultipleComponent]
    public sealed class ComfortRig : MonoBehaviour
    {
        [SerializeField] XROrigin origin;
        [SerializeField] Material fadeMaterial;
        [Tooltip("Layer degli ostacoli fissi da controllare attorno alla testa.")]
        [SerializeField] LayerMask headObstacles = 1;
        [SerializeField, Min(.02f)] float headMargin = .08f;
        [SerializeField, Min(.02f)] float fadeInTime = .10f;
        [SerializeField, Min(.02f)] float fadeOutTime = .12f;
        readonly Collider[] overlaps = new Collider[32];
        MaterialPropertyBlock properties;
        GameObject cover;
        MeshRenderer coverRenderer;
        float opacity;
        static readonly int Opacity = Shader.PropertyToID("_Opacity");

        // Configura il rig del museo e monta la dissolvenza davanti alla camera.
        void Awake()
        {
            if (!origin) origin = GetComponent<XROrigin>();
            if (origin)
            {
                var uprightFrame = origin.Origin ? origin.Origin.transform : origin.transform;
                foreach (var attachController in origin.GetComponentsInChildren<InteractionAttachController>(true))
                    if (attachController && !attachController.manipulationRotateReferenceFrame)
                        attachController.manipulationRotateReferenceFrame = uprightFrame;
            }
            if (!origin || !origin.Camera || !fadeMaterial)
            {
                Debug.LogError("ComfortRig: assegna XR Origin, Camera e materiale della dissolvenza.", this);
                enabled = false;
                return;
            }
            properties = new MaterialPropertyBlock();
            cover = GameObject.CreatePrimitive(PrimitiveType.Quad);
            cover.name = "ComfortFade_Runtime";
            var collider = cover.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            cover.layer = 2; // Ignore Raycast
            cover.transform.SetParent(origin.Camera.transform, false);
            cover.transform.localPosition = new Vector3(0, 0, Mathf.Max(.05f, origin.Camera.nearClipPlane + .01f));
            cover.transform.localScale = Vector3.one * 4f;
            coverRenderer = cover.GetComponent<MeshRenderer>();
            coverRenderer.sharedMaterial = fadeMaterial;
            coverRenderer.allowOcclusionWhenDynamic = false;
            coverRenderer.shadowCastingMode = ShadowCastingMode.Off;
            coverRenderer.receiveShadows = false;
            coverRenderer.lightProbeUsage = LightProbeUsage.Off;
            coverRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            SetOpacity(0);
        }

        void OnDisable() => SetOpacity(0);

        void OnDestroy() { if (cover) Destroy(cover); }

        void LateUpdate()
        {
            if (!origin || !origin.Camera || !coverRenderer) return;

            float target = GetObstacleOpacity(origin.Camera.transform.position);
            float duration = target > opacity ? fadeInTime : fadeOutTime;
            SetOpacity(Mathf.MoveTowards(opacity, target, Time.unscaledDeltaTime / duration));
        }

        // L'ostacolo più vicino determina quanto oscurare la vista.
        float GetObstacleOpacity(Vector3 head)
        {
            int count = Physics.OverlapSphereNonAlloc(head, headMargin, overlaps, headObstacles, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return 1f;

            float proximity = 0f;
            for (int i = 0; i < count; ++i)
            {
                var obstacle = overlaps[i];
                if (!obstacle || obstacle.transform.IsChildOf(transform)) continue;
                float distance = Vector3.Distance(head, obstacle.ClosestPoint(head));
                proximity = Mathf.Max(proximity, 1f - Mathf.InverseLerp(.015f, headMargin, distance));
            }
            return proximity;
        }

        void SetOpacity(float value)
        {
            opacity = value;
            if (!coverRenderer || properties == null) return;
            properties.SetFloat(Opacity, value);
            coverRenderer.SetPropertyBlock(properties);
            coverRenderer.enabled = value > .001f;
        }
    }
}
