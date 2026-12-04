using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace FossilAR.Locomotion
{
    [DisallowMultipleComponent]
    public sealed class ComfortRig : MonoBehaviour
    {
        [SerializeField] XROrigin origin;
        [SerializeField] TeleportationProvider teleportation;
        [SerializeField] bool teleportEnabled = true;
        [SerializeField] CharacterController body;
        [SerializeField] Material fadeMaterial;
        [Tooltip("Only static obstacles: exclude the floor, held objects and teleport markers.")]
        [SerializeField] LayerMask headObstacles = 1;
        [SerializeField, Min(.02f)] float headMargin = .08f;
        [SerializeField, Min(.02f)] float fadeInTime = .10f;
        [SerializeField, Min(.02f)] float fadeOutTime = .12f;
        readonly Collider[] overlaps = new Collider[32];
        MaterialPropertyBlock properties;
        GameObject cover;
        MeshRenderer coverRenderer;
        float opacity, coverUntil, preparingUntil;
        bool preparing;
        static readonly int Opacity = Shader.PropertyToID("_Opacity");

        void Awake()
        {
            if (!origin) origin = GetComponent<XROrigin>();
            if (!body) body = GetComponent<CharacterController>();
            if (!teleportation) teleportation = GetComponentInChildren<TeleportationProvider>(true);
            if (origin)
                foreach (var controller in origin.GetComponentsInChildren<ControllerInputActionManager>(true))
                    controller.teleportEnabled = teleportEnabled;
            if (!teleportEnabled && teleportation) teleportation.enabled = false;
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
            cover.layer = 2; // Ignore Raycast; this is a visual overlay only.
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

        void OnEnable()
        {
            if (!teleportation) teleportation = GetComponentInChildren<TeleportationProvider>(true);
            if (!teleportation) return;
            teleportation.locomotionStateChanged += StateChanged;
            teleportation.locomotionStarted += Moving;
            teleportation.afterStepLocomotion += Arrived;
        }

        void OnDisable()
        {
            if (teleportation)
            {
                teleportation.locomotionStateChanged -= StateChanged;
                teleportation.locomotionStarted -= Moving;
                teleportation.afterStepLocomotion -= Arrived;
            }
            preparing = false;
            coverUntil = 0;
            SetOpacity(0);
        }

        void OnDestroy() { if (cover) Destroy(cover); }

        void StateChanged(LocomotionProvider provider, LocomotionState state)
        {
            if (state != LocomotionState.Preparing) return;
            preparing = true;
            preparingUntil = Time.unscaledTime + 2f;
        }

        void Moving(LocomotionProvider provider)
        {
            // Never reveal the discontinuous move even if the frame rate is low.
            preparing = true;
            preparingUntil = Time.unscaledTime + 2f;
            SetOpacity(1);
        }

        void Arrived(LocomotionProvider provider)
        {
            preparing = false;
            coverUntil = Time.unscaledTime + .04f;
        }

        void LateUpdate()
        {
            if (!origin || !origin.Camera || !coverRenderer) return;
            if (preparing && (!teleportation || !teleportation.isActiveAndEnabled || Time.unscaledTime > preparingUntil))
                preparing = false;

            // Follow crouching/standing without moving, filtering or rotating the tracked camera.
            if (body)
            {
                var local = origin.Origin.transform.InverseTransformPoint(origin.Camera.transform.position);
                body.height = Mathf.Clamp(local.y, .6f, 3f);
                body.center = new Vector3(local.x, body.height * .5f + body.skinWidth, local.z);
            }

            float proximity = 0;
            var head = origin.Camera.transform.position;
            int count = Physics.OverlapSphereNonAlloc(head, headMargin, overlaps, headObstacles, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) proximity = 1;
            for (int i = 0; i < count; ++i)
            {
                var obstacle = overlaps[i];
                if (!obstacle || obstacle.transform.IsChildOf(transform)) continue;
                float distance = Vector3.Distance(head, obstacle.ClosestPoint(head));
                proximity = Mathf.Max(proximity, 1f - Mathf.InverseLerp(.015f, headMargin, distance));
            }
            float target = preparing || Time.unscaledTime < coverUntil ? 1f : proximity;
            float duration = target > opacity ? fadeInTime : fadeOutTime;
            SetOpacity(Mathf.MoveTowards(opacity, target, Time.unscaledDeltaTime / duration));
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
