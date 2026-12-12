using System.Collections.Generic;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.UI.Tutorial
{
    // Posizionamento e visibilità del banner nello spazio VR.
    public sealed partial class TutorialController
    {
        private const float FadeSharpness = 12f;
        private const float MinCameraDistance = 0.75f;
        private const float MinFlatDirectionSqrMagnitude = 0.0001f;

        private readonly List<XRGrabInteractable> toolGrabs = new();
        private Transform cameraTransform;
        private Vector3 targetForward = Vector3.forward;
        private bool hasAnchorPose;
        private float currentAlpha;
        private bool isDimmedForDigging;

        private float CameraPitch => Mathf.Asin(Mathf.Clamp(cameraTransform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        private void ResetBanner()
        {
            hasAnchorPose = false;
            currentAlpha = 0f;
            isDimmedForDigging = false;
            SnapPoseInFrontOfCamera();
            view.SetAlpha(0f, allowInteraction: false);
        }

        private void UpdateBanner(bool analysisOpen, float deltaTime)
        {
            bool visible = !IsFinished && !analysisOpen;
            bool guiding = visible && phase == TutorialPhase.Guiding;
            UpdateControllerButtonHighlights(guiding);

            if (visible)
                UpdateLazyFollow(deltaTime);

            isDimmedForDigging = guiding && ShouldDimForDigFocus();
            float targetAlpha = 0f;
            if (visible)
                targetAlpha = isDimmedForDigging ? digFocusDimAlpha : 1f;

            // L'interpolazione ammorbidisce la dissolvenza, MoveTowards fa raggiungere l'opacità finale.
            float blend = 1f - Mathf.Exp(-FadeSharpness * deltaTime);
            currentAlpha = Mathf.MoveTowards(Mathf.Lerp(currentAlpha, targetAlpha, blend), targetAlpha, deltaTime * 0.5f);
            view.SetAlpha(currentAlpha, allowInteraction: visible && phase != TutorialPhase.ShowingCompletion && !isDimmedForDigging);

            if (IsFinished && currentAlpha <= 0.005f)
            {
                view.SetAlpha(0f, allowInteraction: false);
                gameObject.SetActive(false);
            }
        }

        private bool ShouldDimForDigFocus()
        {
            if (!cameraTransform) return false;

            float pitch = CameraPitch;
            if (pitch <= lookDownDimPitchDegrees) return true;
            if (pitch > toolLookDownDimPitchDegrees) return false;

            foreach (var grab in toolGrabs)
            {
                if (grab && grab.isActiveAndEnabled && grab.isSelected)
                    return true;
            }
            return false;
        }

        private void UpdateLazyFollow(float deltaTime)
        {
            if (!cameraTransform)
                ResolveCamera();
            if (!cameraTransform) return;

            if (!hasAnchorPose)
            {
                SnapPoseInFrontOfCamera();
                return;
            }

            Vector3 flatForward = GetHorizontalForward(targetForward);
            float blend = 1f - Mathf.Exp(-followSharpness * deltaTime);

            // La direzione del banner cambia solo oltre la soglia di rotazione orizzontale.
            if (Vector3.Angle(targetForward, flatForward) > horizontalDeadzoneDegrees)
                targetForward = Vector3.Slerp(targetForward, flatForward, blend).normalized;

            float height = verticalOffsetMeters;
            // Il banner sale leggermente quando si guarda in alto e mantiene la quota quando si guarda in basso.
            if (CameraPitch > pitchDeadzoneDegrees)
                height = verticalOffsetMeters * 0.75f + Mathf.Clamp(cameraTransform.forward.y * distanceMeters * 0.35f, 0f, 0.22f);

            Pose target = GetBannerPose(height);
            transform.position = Vector3.Lerp(transform.position, target.position, blend);
            transform.rotation = Quaternion.Slerp(transform.rotation, target.rotation, blend);
        }

        private void SnapPoseInFrontOfCamera()
        {
            if (!cameraTransform)
                ResolveCamera();
            if (!cameraTransform) return;

            targetForward = GetHorizontalForward(Vector3.forward);
            Pose target = GetBannerPose(verticalOffsetMeters);
            transform.SetPositionAndRotation(target.position, target.rotation);
            hasAnchorPose = true;
        }

        private Vector3 GetHorizontalForward(Vector3 fallback)
        {
            Vector3 flatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
            return flatForward.sqrMagnitude >= MinFlatDirectionSqrMagnitude ? flatForward.normalized : fallback;
        }

        private Pose GetBannerPose(float height)
        {
            Vector3 offset = targetForward * Mathf.Max(MinCameraDistance, distanceMeters) + Vector3.up * height;
            Quaternion rotation = offset.sqrMagnitude > MinFlatDirectionSqrMagnitude
                ? Quaternion.LookRotation(offset, Vector3.up)
                : transform.rotation;
            return new Pose(cameraTransform.position + offset, rotation);
        }

        private void ResolveCamera()
        {
            Camera camera = xrOrigin && xrOrigin.Camera ? xrOrigin.Camera : Camera.main;
            if (!camera) return;

            cameraTransform = camera.transform;
            if (view)
                view.SetWorldCamera(camera);
        }

        private void CacheToolGrabs()
        {
            if (shovels == null || shovels.Length == 0)
                shovels = FindObjectsByType<ShovelTool>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (pickaxes == null || pickaxes.Length == 0)
                pickaxes = FindObjectsByType<PickaxeTool>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (brushes == null || brushes.Length == 0)
                brushes = FindObjectsByType<BrushTool>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            toolGrabs.Clear();
            AddToolGrabs(shovels);
            AddToolGrabs(pickaxes);
            AddToolGrabs(brushes);
        }

        private void AddToolGrabs<T>(T[] tools) where T : Component
        {
            foreach (var tool in tools)
            {
                if (tool && tool.TryGetComponent<XRGrabInteractable>(out var grab) && !toolGrabs.Contains(grab))
                    toolGrabs.Add(grab);
            }
        }
    }
}
