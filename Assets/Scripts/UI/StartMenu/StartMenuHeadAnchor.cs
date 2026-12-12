using UnityEngine;
using UnityEngine.XR;

namespace FossilAR.UI.StartMenu
{
    /// <summary>
    /// Posiziona il menu davanti alla testa e lo ricentra gradualmente quando il giocatore si gira.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartMenuHeadAnchor : MonoBehaviour
    {
        [SerializeField] private Transform headTransform;
        [SerializeField, Min(0.8f)] private float distance = 1.85f;
        [SerializeField] private float heightOffset = 0.04f;
        [SerializeField, Range(0f, 1f)] private float settleDelay = 0.15f;
        [SerializeField, Range(0.5f, 5f)] private float trackingWaitTimeout = 2.5f;
        [SerializeField] private bool enableLazyRecenter = true;
        [SerializeField, Range(35f, 120f)] private float recenterAngleThreshold = 68f;
        [SerializeField, Min(1f)] private float recenterSmoothSpeed = 4.5f;

        private bool initialPlaced;
        private float elapsed;
        private float trackedStableTime;
        private float lastSnappedHeadY;
        private bool recentering;
        private Vector3 targetPosition;
        private Quaternion targetRotation;

        private void Start()
        {
            if (!headTransform && Camera.main)
                headTransform = Camera.main.transform;

            // Durante l'avvio del visore la camera può partire all'altezza del pavimento.
            if (headTransform)
                SnapToHead(useFallbackEyeHeightIfUntracked: true);
        }

        // Stabilizza la posa iniziale e, in seguito, ricentra il menu se il giocatore si gira.
        private void LateUpdate()
        {
            if (!headTransform)
            {
                if (Camera.main) headTransform = Camera.main.transform;
                else return;
            }

            elapsed += Time.unscaledDeltaTime;

            bool hasRealPose = HasValidTrackedHeadPose();
            if (!initialPlaced)
            {
                if (hasRealPose)
                {
                    // Segue la posa per un breve intervallo prima di fissare la posizione iniziale.
                    SnapToHead(useFallbackEyeHeightIfUntracked: false);
                    trackedStableTime += Time.unscaledDeltaTime;
                    if (trackedStableTime >= settleDelay)
                        initialPlaced = true;
                }
                else if (elapsed >= trackingWaitTimeout || (!XRSettings.isDeviceActive && elapsed >= settleDelay))
                {
                    SnapToHead(useFallbackEyeHeightIfUntracked: true);
                    initialPlaced = true;
                }
                return;
            }

            // Un salto di altezza dopo la calibrazione richiede un riposizionamento immediato.
            if (hasRealPose && Mathf.Abs(headTransform.position.y - lastSnappedHeadY) > 0.32f)
            {
                SnapToHead(useFallbackEyeHeightIfUntracked: false);
                return;
            }

            if (!enableLazyRecenter)
                return;

            Vector3 flatForward = GetHorizontalForward(headTransform);
            Vector3 toStage = transform.position - headTransform.position;
            toStage.y = 0f;

            if (toStage.sqrMagnitude > 0.001f)
            {
                float angle = Vector3.Angle(flatForward, toStage.normalized);
                if (angle > recenterAngleThreshold)
                {
                    ComputeTargetPose(out targetPosition, out targetRotation, useFallbackEyeHeightIfUntracked: false);
                    recentering = true;
                }
            }

            if (recentering)
            {
                float t = 1f - Mathf.Exp(-recenterSmoothSpeed * Time.unscaledDeltaTime);
                transform.position = Vector3.Lerp(transform.position, targetPosition, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, t);

                if (Vector3.Distance(transform.position, targetPosition) < 0.01f &&
                    Quaternion.Angle(transform.rotation, targetRotation) < 0.5f)
                {
                    transform.SetPositionAndRotation(targetPosition, targetRotation);
                    lastSnappedHeadY = headTransform.position.y;
                    recentering = false;
                }
            }
        }

        // Riposiziona il menu subito e annulla un eventuale ricentraggio in corso.
        private void SnapToHead(bool useFallbackEyeHeightIfUntracked)
        {
            if (!headTransform) return;
            ComputeTargetPose(out targetPosition, out targetRotation, useFallbackEyeHeightIfUntracked);
            transform.SetPositionAndRotation(targetPosition, targetRotation);
            lastSnappedHeadY = headTransform.position.y;
            recentering = false;
        }

        private bool HasValidTrackedHeadPose()
        {
            // L'altezza della camera è un indizio che la posa iniziale del visore è arrivata.
            return headTransform.localPosition.y > 0.35f || headTransform.position.y > 0.35f;
        }

        // Calcola posizione e orientamento a partire dalla direzione orizzontale dello sguardo.
        private void ComputeTargetPose(out Vector3 position, out Quaternion rotation, bool useFallbackEyeHeightIfUntracked)
        {
            Vector3 headPos = headTransform.position;
            if (useFallbackEyeHeightIfUntracked && headPos.y < 0.35f)
                headPos.y = 1.45f;

            Vector3 flatForward = GetHorizontalForward(headTransform);
            position = headPos + flatForward * distance + Vector3.up * heightOffset;
            // Il Canvas guarda verso il suo asse -Z e risulta rivolto verso il giocatore.
            rotation = Quaternion.LookRotation(flatForward, Vector3.up);
        }

        private static Vector3 GetHorizontalForward(Transform source)
        {
            Vector3 forward = source.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                forward = source.up;
                forward.y = 0f;
            }
            return forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.forward;
        }
    }
}
