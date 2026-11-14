using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

namespace FossilAR.Locomotion
{
    // A normal XRI anchor with floor/clearance checks. XRI still moves the rig
    // and compensates held XR Grab objects and their throw history.
    public sealed class ComfortTeleportAnchor : TeleportationAnchor
    {
        [SerializeField] LayerMask walkable;
        [SerializeField] LayerMask obstacles = 1;
        [SerializeField, Min(.15f)] float clearanceRadius = .25f;
        [SerializeField, Min(1f)] float clearanceHeight = 2f;
        [SerializeField] Renderer marker;
        [SerializeField] Color idleColor = new Color(.68f, .49f, .20f, 1);
        [SerializeField] Color hoverColor = new Color(.2f, .8f, .9f, 1);
        MaterialPropertyBlock properties;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public bool TryGetLandingPoint(out Vector3 position)
        {
            var target = teleportAnchorTransform ? teleportAnchorTransform : transform;
            position = target.position;
            if (!Physics.Raycast(position + Vector3.up * .2f, Vector3.down, out var hit, .45f,
                    walkable, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, Vector3.up) < .95f)
                return false;
            position = hit.point;
            float height = clearanceHeight;
            if (teleportationProvider && teleportationProvider.mediator && teleportationProvider.mediator.xrOrigin)
                height = Mathf.Max(height, teleportationProvider.mediator.xrOrigin.CameraInOriginSpaceHeight + .1f);
            height = Mathf.Max(height, clearanceRadius * 2 + .04f);
            return !Physics.CheckCapsule(position + Vector3.up * (clearanceRadius + .025f),
                position + Vector3.up * (height - clearanceRadius), clearanceRadius,
                obstacles, QueryTriggerInteraction.Ignore);
        }

        public override bool IsHoverableBy(IXRHoverInteractor interactor) =>
            base.IsHoverableBy(interactor) && TryGetLandingPoint(out _);

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            base.IsSelectableBy(interactor) && TryGetLandingPoint(out _);

        protected override bool GenerateTeleportRequest(IXRInteractor interactor, RaycastHit hit, ref TeleportRequest request)
        {
            if (!base.GenerateTeleportRequest(interactor, hit, ref request) || !TryGetLandingPoint(out var position))
                return false;
            request.destinationPosition = position;
            return true;
        }

        protected override void OnHoverEntered(HoverEnterEventArgs args)
        { base.OnHoverEntered(args); Tint(hoverColor); }
        protected override void OnHoverExited(HoverExitEventArgs args)
        { base.OnHoverExited(args); if (!isHovered) Tint(idleColor); }

        void Tint(Color color)
        {
            if (!marker) return;
            if (properties == null) properties = new MaterialPropertyBlock();
            properties.SetColor(BaseColor, color);
            marker.SetPropertyBlock(properties);
        }

        void OnDrawGizmosSelected()
        {
            var target = teleportAnchorTransform ? teleportAnchorTransform : transform;
            Gizmos.color = new Color(.2f, .8f, .9f, .6f);
            Gizmos.DrawWireSphere(target.position + Vector3.up * clearanceRadius, clearanceRadius);
            Gizmos.DrawWireCube(target.position + Vector3.up * (clearanceHeight * .5f),
                new Vector3(clearanceRadius * 2, clearanceHeight, clearanceRadius * 2));
        }
    }
}
