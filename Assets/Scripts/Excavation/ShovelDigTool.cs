using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class ShovelDigTool : MonoBehaviour
    {
        public event Action<Vector3, int> Scooped;
        public event Action<Vector3, int> Dumped;

        [Header("Riferimenti")]
        [SerializeField] private StratifiedDigSite digSite;
        [SerializeField] private Transform tip;
        [SerializeField] private bool toggleEquip = true;

        [Header("Parametri scavo")]
        [Tooltip("Semilarghezza dei punti laterali sulla lama (in metri).")]
        [SerializeField, Min(.01f)] private float bladeHalfWidth = .085f;
        [Tooltip("Distanza dalla punta ai lati della lama (in metri).")]
        [SerializeField, Min(0f)] private float bladeShoulderOffset = .055f;
        [Tooltip("Penetrazione minima reale nella zolla per un affondo valido.")]
        [SerializeField, Min(.005f)] private float requiredPenetration = .022f;
        [Tooltip("Penetrazione minima per uno scavo radente/diagonale accompagnato da avanzamento nella zolla.")]
        [SerializeField, Min(.005f)] private float shallowSlicePenetration = .012f;
        [Tooltip("Avanzamento minimo nella zolla per validare uno scavo radente.")]
        [SerializeField, Min(.01f)] private float shallowSliceTravel = .045f;
        [Tooltip("Sollevamento minimo dal punto piu basso dopo l'affondo per completare la palata.")]
        [SerializeField, Min(.01f)] private float scoopLiftDistance = .065f;
        [Tooltip("Inclinazione massima della faccia superiore della lama rispetto alla verticale al momento del carico.")]
        [SerializeField, Range(30f, 85f)] private float maxScoopBladeTilt = 68f;

        private const float EquipSettleTime = .22f;
        private const float BladeBellyOffset = .09f;
        private const float BladeProbeAbove = .26f;
        private const float MinEntryDepth = .008f;
        private const float MaxEntryDepth = .16f;
        private const float MinEntryTravel = .022f;
        private const float MinEntrySpeed = .10f;
        private const float EntryMomentumDecayTime = .22f;
        private const float EntryUpwardResetThreshold = .015f;
        private const float MinEntryBladeUpY = -.25f;
        private const float MaximumEmbeddedTime = 2.2f;
        private const float MaximumHorizontalDriftSquared = .1225f; // 35 cm
        private const float MaximumTotalDriftSquared = .16f; // 40 cm
        private const float OutsideSoilGraceTime = .45f;
        private const float MinimumLoadedTime = .16f;
        private const float DumpAngle = 58f;
        private const float MinimumTiltFromLoading = 22f;
        private const float HardDumpAngle = 82f;
        private const float FullBladeReminderDelay = .45f;
        private const float FullBladeReminderCooldown = .85f;
        private const float FullBladeReminderDepth = .018f;

        private XRGrabInteractable grab;
        private XRBaseInputInteractor hand;
        private ToolEquipToggleSession equipSession;
        private ShovelSoilEffects soilEffects;
        private Transform trackingFrame;
        private StratifiedDigSite.SoilContact contact;
        private Vector3 previousTip, entryTip, bladeUpAtLoading;
        private Vector3 lastSurfacePoint, lastSurfaceNormal;
        private Quaternion previousFrameRotation;
        private float selectedAt, insertedAt, lowestY, loadedAt;
        private float entryTravel, lastDigMotionAt, maxPenetration, inSoilTravel, lastInsideAt, lastFullReminderAt;
        private bool hasPrevious;
        private int loadedLayer = -1;

        private void Reset()
        {
            tip = transform.Find("Shovel_Tip");
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            ExcavationDropRecovery.IgnoreGrabbableCollisions(gameObject);
            if (TryGetComponent<Rigidbody>(out var body))
                ExcavationDropRecovery.Protect(body, grab, parkUntilGrabbed: false,
                    digSite ? digSite.RecoveryFloors : null);
            soilEffects = GetComponent<ShovelSoilEffects>();
            if (!soilEffects && transform.Find(ShovelSoilEffects.LoadAnchorName))
                soilEffects = gameObject.AddComponent<ShovelSoilEffects>();
        }

        private void OnEnable()
        {
            grab.selectEntered.AddListener(OnSelected);
            grab.selectExited.AddListener(OnReleased);
            foreach (var selector in grab.interactorsSelecting)
            {
                if (selector is XRBaseInputInteractor input)
                {
                    BeginHolding(input);
                    break;
                }
            }
        }

        private void OnDisable()
        {
            grab.selectEntered.RemoveListener(OnSelected);
            grab.selectExited.RemoveListener(OnReleased);
            StopHolding();
        }

        private void OnSelected(SelectEnterEventArgs args)
        {
            if (!hand && args.interactorObject is XRBaseInputInteractor input)
                BeginHolding(input);
        }

        private void BeginHolding(XRBaseInputInteractor input)
        {
            hand = input;
            var origin = input.GetComponentInParent<XROrigin>();
            trackingFrame = origin ? origin.transform : null;
            if (toggleEquip)
                equipSession = ToolEquipToggleSession.Acquire(input, grab);
            selectedAt = Time.time;
            lastFullReminderAt = float.NegativeInfinity;
            ResetGesture();
        }

        private void OnReleased(SelectExitEventArgs args)
        {
            if (ReferenceEquals(args.interactorObject, hand))
            {
                int dumpedLayer = loadedLayer;
                Vector3 spillPoint = default;
                bool spilled = !args.isCanceled && dumpedLayer >= 0 && soilEffects && tip &&
                    soilEffects.TrySpill(dumpedLayer, tip.position, out spillPoint);
                StopHolding();
                if (spilled)
                    Dumped?.Invoke(spillPoint, dumpedLayer);
            }
        }

        private void StopHolding()
        {
            if (equipSession)
                equipSession.Release(grab);
            equipSession = null;
            hand = null;
            trackingFrame = null;
            ClearLoad();
            ResetGesture();
        }

        private void ResetGesture()
        {
            hasPrevious = false;
            contact = default;
            entryTravel = 0f;
            maxPenetration = 0f;
            inSoilTravel = 0f;
            lastDigMotionAt = float.NegativeInfinity;
            lastInsideAt = float.NegativeInfinity;
        }

        private void LateUpdate()
        {
            if (!hand || !hand.isActiveAndEnabled || !grab.isSelected || !tip ||
                !digSite || !digSite.isActiveAndEnabled || Time.time - selectedAt < EquipSettleTime)
            {
                ResetGesture();
                return;
            }

            if (loadedLayer >= 0)
            {
                CheckForDump();
                return;
            }

            // Follow the controller's movement relative to the rig, ignoring stick locomotion.
            var current = trackingFrame ? trackingFrame.InverseTransformPoint(tip.position) : tip.position;
            var from = trackingFrame ? trackingFrame.TransformPoint(previousTip) : previousTip;
            var frameRotation = trackingFrame ? trackingFrame.rotation : Quaternion.identity;
            var motion = tip.position - from;
            var deltaTime = Time.deltaTime;
            bool valid = hasPrevious && deltaTime > 0f && deltaTime <= .15f &&
                motion.sqrMagnitude <= .25f && Quaternion.Angle(previousFrameRotation, frameRotation) < 15f;

            previousTip = current;
            previousFrameRotation = frameRotation;
            hasPrevious = true;
            if (!valid)
            {
                contact = default;
                entryTravel = 0f;
                maxPenetration = 0f;
                inSoilTravel = 0f;
                return;
            }

            GetBladeBasis(out var bladeUp, out var bladeForward, out var bladeRight);

            if (contact.Collider)
            {
                UpdateEmbedded(current, motion, bladeUp, bladeForward, bladeRight);
                return;
            }

            // Accept both downward stabs and forward/diagonal pushes along the cutting edge.
            float forwardPush = Vector3.Dot(motion, bladeForward);
            float digStep = Mathf.Max(-motion.y, forwardPush * .85f);
            float now = Time.time;

            if (digStep > 0f)
            {
                entryTravel = Mathf.Min(entryTravel + digStep, .25f);
                lastDigMotionAt = now;
            }
            else if (motion.y > EntryUpwardResetThreshold || now - lastDigMotionAt > EntryMomentumDecayTime)
            {
                entryTravel = 0f;
            }

            if (bladeUp.y < MinEntryBladeUpY)
                return;

            float digSpeed = digStep / deltaTime;
            if (entryTravel < MinEntryTravel && digSpeed < MinEntrySpeed)
                return;

            if (TryProbeBlade(bladeForward, bladeRight, preferredCollider: null, out var hit, out _) &&
                hit.Depth >= MinEntryDepth && hit.Depth <= MaxEntryDepth)
            {
                BeginEmbedded(hit, current, now);
            }
        }

        private void BeginEmbedded(StratifiedDigSite.SoilPenetration hit, Vector3 current, float now)
        {
            contact = hit.Contact;
            entryTip = current;
            lowestY = current.y;
            insertedAt = now;
            lastInsideAt = now;
            maxPenetration = hit.Depth;
            inSoilTravel = 0f;
            lastSurfacePoint = hit.SurfacePoint;
            lastSurfaceNormal = hit.SurfaceNormal;

            hand.SendHapticImpulse(.08f, .024f);
            if (soilEffects)
                soilEffects.EmitSoilBurst(hit.LayerIndex, hit.SurfacePoint, hit.SurfaceNormal, 6, .75f);
        }

        private void UpdateEmbedded(
            Vector3 current,
            Vector3 motion,
            Vector3 bladeUp,
            Vector3 bladeForward,
            Vector3 bladeRight)
        {
            float now = Time.time;
            var drift = current - entryTip;
            float horizontalDriftSquared = drift.x * drift.x + drift.z * drift.z;

            if (!contact.Collider.enabled || !contact.Collider.gameObject.activeInHierarchy ||
                now - insertedAt > MaximumEmbeddedTime ||
                horizontalDriftSquared > MaximumHorizontalDriftSquared ||
                drift.sqrMagnitude > MaximumTotalDriftSquared)
            {
                ResetGesture();
                return;
            }

            bool hitTarget = TryProbeBlade(bladeForward, bladeRight, contact.Collider, out var targetHit, out var alternateHit);
            if (hitTarget)
            {
                maxPenetration = Mathf.Max(maxPenetration, targetHit.Depth);
                inSoilTravel += motion.magnitude;
                lastInsideAt = now;
                lastSurfacePoint = targetHit.SurfacePoint;
                lastSurfaceNormal = targetHit.SurfaceNormal;
            }
            else if (!HasSufficientBite() && alternateHit.Contact.Collider &&
                alternateHit.Depth >= MinEntryDepth && alternateHit.Depth <= MaxEntryDepth)
            {
                // Smoothly retarget if the player slid into a neighboring clod before biting deep.
                BeginEmbedded(alternateHit, current, now);
                return;
            }
            else if (now - lastInsideAt > OutsideSoilGraceTime)
            {
                ResetGesture();
                return;
            }

            lowestY = Mathf.Min(lowestY, current.y);

            if (!HasSufficientBite())
                return;

            if (motion.y <= 0f || current.y - lowestY < scoopLiftDistance)
                return;

            if (Vector3.Angle(Vector3.up, bladeUp) > maxScoopBladeTilt)
                return;

            if (digSite.TryScoop(contact, out int soilLayer))
            {
                hand.SendHapticImpulse(.22f, .045f);
                if (soilEffects)
                {
                    soilEffects.EmitSoilBurst(soilLayer, lastSurfacePoint, lastSurfaceNormal, 12, 1.05f);
                    if (soilEffects.TryShowLoad(soilLayer))
                    {
                        loadedLayer = soilLayer;
                        bladeUpAtLoading = bladeUp;
                        loadedAt = now;
                    }
                }

                Scooped?.Invoke(lastSurfacePoint, soilLayer);
            }

            ResetGesture();
        }

        private bool HasSufficientBite()
        {
            return maxPenetration >= requiredPenetration ||
                (maxPenetration >= shallowSlicePenetration && inSoilTravel >= shallowSliceTravel);
        }

        private void CheckForDump()
        {
            if (!soilEffects || !soilEffects.isActiveAndEnabled)
            {
                ClearLoad();
                return;
            }

            float now = Time.time;
            var bladeUp = soilEffects.BladeUp;
            float tiltFromUp = Vector3.Angle(Vector3.up, bladeUp);
            float tiltFromLoading = Vector3.Angle(bladeUpAtLoading, bladeUp);

            bool readyToDump = now - loadedAt >= MinimumLoadedTime &&
                (tiltFromUp >= HardDumpAngle ||
                 (tiltFromUp >= DumpAngle && tiltFromLoading >= MinimumTiltFromLoading));

            if (readyToDump)
            {
                int dumpedLayer = loadedLayer;
                bool spilled = soilEffects.TrySpill(dumpedLayer, tip.position, out var spillPoint);
                ClearLoad();
                ResetGesture();
                if (spilled)
                {
                    hand.SendHapticImpulse(.09f, .025f);
                    Dumped?.Invoke(spillPoint, dumpedLayer);
                }

                return;
            }

            // Subtle tactile cue if the player tries to dig again while the blade is still full.
            if (now - loadedAt >= FullBladeReminderDelay &&
                now - lastFullReminderAt >= FullBladeReminderCooldown &&
                digSite.TryProbeBladePenetration(tip.position, BladeProbeAbove, out var probe) &&
                probe.Depth >= FullBladeReminderDepth)
            {
                lastFullReminderAt = now;
                hand.SendHapticImpulse(.05f, .02f);
            }
        }

        private void GetBladeBasis(out Vector3 bladeUp, out Vector3 bladeForward, out Vector3 bladeRight)
        {
            bladeUp = soilEffects ? soilEffects.BladeUp : transform.up;
            if (bladeUp.sqrMagnitude < .0001f)
                bladeUp = Vector3.up;
            else
                bladeUp.Normalize();

            var anchor = soilEffects ? soilEffects.LoadAnchor : null;
            var rawForward = anchor ? tip.position - anchor.position : -transform.forward;
            var projectedForward = Vector3.ProjectOnPlane(rawForward, bladeUp);
            bladeForward = projectedForward.sqrMagnitude > .0001f
                ? projectedForward.normalized
                : (rawForward.sqrMagnitude > .0001f ? rawForward.normalized : -transform.forward);

            bladeRight = Vector3.Cross(bladeUp, bladeForward);
            bladeRight = bladeRight.sqrMagnitude > .0001f ? bladeRight.normalized : transform.right;
        }

        private bool TryProbeBlade(
            Vector3 bladeForward,
            Vector3 bladeRight,
            MeshCollider preferredCollider,
            out StratifiedDigSite.SoilPenetration primaryHit,
            out StratifiedDigSite.SoilPenetration alternateHit)
        {
            primaryHit = default;
            alternateHit = default;

            var tipPos = tip.position;
            var shoulderBase = tipPos - bladeForward * bladeShoulderOffset;
            var leftPos = shoulderBase - bladeRight * bladeHalfWidth;
            var rightPos = shoulderBase + bladeRight * bladeHalfWidth;
            var bellyPos = tipPos - bladeForward * BladeBellyOffset;

            bool hasPrimary = false;
            bool hasAlternate = false;

            EvaluateProbePoint(tipPos, preferredCollider, ref hasPrimary, ref primaryHit, ref hasAlternate, ref alternateHit);
            EvaluateProbePoint(leftPos, preferredCollider, ref hasPrimary, ref primaryHit, ref hasAlternate, ref alternateHit);
            EvaluateProbePoint(rightPos, preferredCollider, ref hasPrimary, ref primaryHit, ref hasAlternate, ref alternateHit);
            EvaluateProbePoint(bellyPos, preferredCollider, ref hasPrimary, ref primaryHit, ref hasAlternate, ref alternateHit);

            return hasPrimary;
        }

        private void EvaluateProbePoint(
            Vector3 point,
            MeshCollider preferredCollider,
            ref bool hasPrimary,
            ref StratifiedDigSite.SoilPenetration primaryHit,
            ref bool hasAlternate,
            ref StratifiedDigSite.SoilPenetration alternateHit)
        {
            if (!digSite.TryProbeBladePenetration(point, BladeProbeAbove, out var hit))
                return;

            if (preferredCollider == null || hit.Contact.Collider == preferredCollider)
            {
                if (!hasPrimary || hit.Depth > primaryHit.Depth)
                {
                    hasPrimary = true;
                    primaryHit = hit;
                }
            }
            else if (!hasAlternate || hit.Depth > alternateHit.Depth)
            {
                hasAlternate = true;
                alternateHit = hit;
            }
        }

        private void ClearLoad()
        {
            if (soilEffects)
                soilEffects.HideLoad();
            loadedLayer = -1;
        }

        private void OnDrawGizmosSelected()
        {
            if (!tip)
                return;

            if (!soilEffects)
                soilEffects = GetComponent<ShovelSoilEffects>();

            GetBladeBasis(out _, out var bladeForward, out var bladeRight);
            var tipPos = tip.position;
            var shoulderBase = tipPos - bladeForward * bladeShoulderOffset;

            Gizmos.color = new Color(.25f, .9f, .45f, .9f);
            Gizmos.DrawWireSphere(tipPos, .016f);
            Gizmos.DrawWireSphere(shoulderBase - bladeRight * bladeHalfWidth, .016f);
            Gizmos.DrawWireSphere(shoulderBase + bladeRight * bladeHalfWidth, .016f);
            Gizmos.DrawWireSphere(tipPos - bladeForward * BladeBellyOffset, .016f);
        }
    }
}
