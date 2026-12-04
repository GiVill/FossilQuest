using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ExcavationDropRecovery : MonoBehaviour
    {
        private const float FallDepth = 3f;
        private const float MaxDepenetrationSpeed = 1f;
        private const float GroundCheckInterval = .2f;
        private const float ReturnHomeGraceDelay = .5f;
        private const float GroundTolerance = .2f;
        private const float FloorBoundsMargin = .15f;
        private const int OutsideChecksBeforeReturn = 2;
        private const float ThinSpecimenThreshold = .03f;
        private const float MinimumSpecimenLinearDamping = .2f;
        private const float MinimumSpecimenAngularDamping = .45f;
        private const string GrabbableLayerName = "Grabbable";

        private static PhysicsMaterial specimenFrictionMaterial;

        private Rigidbody body;
        private XRGrabInteractable grab;
        private Collider[] recoveryFloors;
        private Pose homePose;
        private RigidbodyConstraints constraintsBeforeParking;
        private bool parked;
        private float nextGroundCheck;
        private int consecutiveOutsideChecks;
        private bool isThinSpecimen;
        private float thinHalfHeight;
        private int landingSurfaceMask;

        /// <summary>
        /// Prevents excavation tools from physically pushing or flinging grabbable specimens and rocks,
        /// while keeping collisions with floors/surfaces and XRI ray/sphere interaction intact.
        /// </summary>
        internal static void IgnoreGrabbableCollisions(GameObject toolRoot)
        {
            if (!toolRoot)
                return;

            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            if (grabbableLayer < 0)
                return;

            int grabbableMask = 1 << grabbableLayer;
            if (toolRoot.TryGetComponent<Rigidbody>(out var toolBody))
                toolBody.excludeLayers |= grabbableMask;

            foreach (var collider in toolRoot.GetComponentsInChildren<Collider>(true))
                collider.excludeLayers |= grabbableMask;
        }

        internal static void Protect(Rigidbody body, XRGrabInteractable grab, bool parkUntilGrabbed,
            Collider[] recoveryFloors = null, Pose? homePoseOverride = null)
        {
            if (body.TryGetComponent<ExcavationDropRecovery>(out _))
                return;

            var recovery = body.gameObject.AddComponent<ExcavationDropRecovery>();
            recovery.body = body;
            recovery.grab = grab;
            recovery.recoveryFloors = recoveryFloors;
            recovery.homePose = homePoseOverride ?? new Pose(body.transform.position, body.transform.rotation);

            grab.throwOnDetach = false;
            body.maxDepenetrationVelocity = Mathf.Min(body.maxDepenetrationVelocity, MaxDepenetrationSpeed);
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            bool isTool = body.GetComponent<DigTool>() || body.GetComponent<ShovelDigTool>();
            if (!isTool)
                recovery.ConfigureSpecimenPhysics();

            grab.firstSelectEntered.AddListener(recovery.OnGrabbed);
            grab.lastSelectExited.AddListener(recovery.OnReleased);
            if (parkUntilGrabbed)
                recovery.Park();
        }

        private void ConfigureSpecimenPhysics()
        {
            body.linearDamping = Mathf.Max(body.linearDamping, MinimumSpecimenLinearDamping);
            body.angularDamping = Mathf.Max(body.angularDamping, MinimumSpecimenAngularDamping);

            var material = GetSpecimenFrictionMaterial();
            bool hasBounds = false;
            var combined = default(Bounds);
            foreach (var col in GetComponentsInChildren<Collider>(true))
            {
                if (!col || col.isTrigger)
                    continue;

                if (!col.sharedMaterial)
                    col.sharedMaterial = material;

                if (col.enabled && col.gameObject.activeInHierarchy)
                {
                    if (!hasBounds)
                    {
                        combined = col.bounds;
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(col.bounds);
                    }
                }
            }

            if (hasBounds)
            {
                float minAxis = Mathf.Min(combined.size.x, Mathf.Min(combined.size.y, combined.size.z));
                if (minAxis < ThinSpecimenThreshold)
                {
                    isThinSpecimen = true;
                    thinHalfHeight = Mathf.Max(.003f, combined.extents.y);
                    landingSurfaceMask = LayerMask.GetMask("Default", "Walkable", StratifiedDigSite.PitGeometryLayerName);
                }
            }
        }

        private static PhysicsMaterial GetSpecimenFrictionMaterial()
        {
            if (specimenFrictionMaterial)
                return specimenFrictionMaterial;

            specimenFrictionMaterial = new PhysicsMaterial("ExcavationSpecimenFriction")
            {
                dynamicFriction = .72f,
                staticFriction = .82f,
                bounciness = .04f,
                frictionCombine = PhysicsMaterialCombine.Average,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            return specimenFrictionMaterial;
        }

        private void FixedUpdate()
        {
            // Held objects may cross the limit temporarily. Analysis parks specimens with collisions off.
            if (parked || !grab || !grab.isActiveAndEnabled || grab.isSelected || body.isKinematic || !body.detectCollisions)
                return;

            if (isThinSpecimen)
                PreventThinTunneling();

            if (body.position.y < homePose.position.y - FallDepth)
            {
                ReturnHome();
                return;
            }

            if (recoveryFloors == null || Time.fixedTime < nextGroundCheck)
                return;

            nextGroundCheck = Time.fixedTime + GroundCheckInterval;
            if (IsOutsidePlayableFloor(body.worldCenterOfMass))
            {
                consecutiveOutsideChecks++;
                if (consecutiveOutsideChecks >= OutsideChecksBeforeReturn)
                    ReturnHome();
            }
            else
            {
                consecutiveOutsideChecks = 0;
            }
        }

        private void PreventThinTunneling()
        {
            var velocity = body.linearVelocity;
            if (velocity.y >= -.05f)
                return;

            float dt = Time.fixedDeltaTime;
            float fallStep = -velocity.y * dt;
            float probeOffset = .02f;
            var center = body.worldCenterOfMass;
            var origin = center + Vector3.up * probeOffset;
            float distance = probeOffset + thinHalfHeight + fallStep + .015f;

            if (Physics.Raycast(origin, Vector3.down, out var hit, distance, landingSurfaceMask, QueryTriggerInteraction.Ignore))
            {
                float targetCenterY = hit.point.y + thinHalfHeight + .002f;
                float predictedNextY = center.y + velocity.y * dt;
                if (predictedNextY <= targetCenterY)
                {
                    float deltaY = targetCenterY - center.y;
                    if (deltaY > -.03f && deltaY < .03f)
                    {
                        body.position += Vector3.up * deltaY;
                        body.linearVelocity = new Vector3(velocity.x * .35f, 0f, velocity.z * .35f);
                        body.angularVelocity *= .35f;
                    }
                    else
                    {
                        float clampedVy = Mathf.Min(0f, (targetCenterY - center.y) / dt);
                        body.linearVelocity = new Vector3(velocity.x, clampedVy, velocity.z);
                    }
                }
            }
        }

        private bool IsOutsidePlayableFloor(Vector3 position)
        {
            bool hasFloor = false;
            foreach (var floor in recoveryFloors)
            {
                if (!floor || !floor.enabled || !floor.gameObject.activeInHierarchy)
                    continue;

                hasFloor = true;
                var bounds = floor.bounds;
                if (position.x < bounds.min.x - FloorBoundsMargin || position.x > bounds.max.x + FloorBoundsMargin ||
                    position.z < bounds.min.z - FloorBoundsMargin || position.z > bounds.max.z + FloorBoundsMargin)
                    continue;

                // First probe downward from the object itself so walls or ramps above a pit never cause false positives.
                float raySpan = Mathf.Max(bounds.size.y, position.y - bounds.min.y) + 2f * GroundTolerance;
                var fromObject = new Vector3(position.x, position.y + GroundTolerance, position.z);
                if (floor.Raycast(new Ray(fromObject, Vector3.down), out var below, raySpan) &&
                    position.y >= below.point.y - GroundTolerance)
                    return false;

                var fromTop = new Vector3(position.x, bounds.max.y + GroundTolerance, position.z);
                if (floor.Raycast(new Ray(fromTop, Vector3.down), out var ground, bounds.size.y + 2f * GroundTolerance) &&
                    position.y >= ground.point.y - GroundTolerance)
                    return false;

                // Pit collision meshes can have vertical walls/seams; anything still above the collider's pit floor is inside.
                if (position.y >= bounds.min.y - GroundTolerance &&
                    position.x >= bounds.min.x && position.x <= bounds.max.x &&
                    position.z >= bounds.min.z && position.z <= bounds.max.z &&
                    bounds.size.y > .4f)
                    return false;
            }

            return hasFloor;
        }

        public bool IsHeld => grab && grab.isSelected;
        public bool IsInAnalysisCustody => body && !body.detectCollisions;

        /// <summary>
        /// Safely returns this protected tool or specimen to its recorded home pose with gravity enabled.
        /// </summary>
        public bool TryReturnHome(bool forceReleaseIfHeld)
        {
            if (!body || !grab || !gameObject.activeInHierarchy)
                return false;

            if (grab.isSelected)
            {
                if (!forceReleaseIfHeld)
                    return false;

                if (grab.interactionManager)
                    grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);
            }

            if (!body.detectCollisions)
                return false;

            ReturnHome();
            return true;
        }

        private void ReturnHome()
        {
            if (parked)
            {
                body.constraints = constraintsBeforeParking;
                parked = false;
            }

            StopMotion();
            body.transform.SetPositionAndRotation(homePose.position, homePose.rotation);
            body.position = homePose.position;
            body.rotation = homePose.rotation;
            if (!body.isKinematic)
                body.WakeUp();

            consecutiveOutsideChecks = 0;
            nextGroundCheck = Time.fixedTime + ReturnHomeGraceDelay;
        }

        private void Park()
        {
            StopMotion();
            if (!parked)
                constraintsBeforeParking = body.constraints;
            body.constraints = RigidbodyConstraints.FreezeAll;
            parked = true;
        }

        private void OnGrabbed(SelectEnterEventArgs args)
        {
            consecutiveOutsideChecks = 0;
            if (!parked)
                return;

            body.constraints = constraintsBeforeParking;
            parked = false;
        }

        private void OnReleased(SelectExitEventArgs args)
        {
            StopMotion();
            if (body && !body.isKinematic)
                body.WakeUp();
            consecutiveOutsideChecks = 0;
            nextGroundCheck = Time.fixedTime + GroundCheckInterval;
        }

        private void StopMotion()
        {
            if (body && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void OnDestroy()
        {
            if (grab)
            {
                grab.firstSelectEntered.RemoveListener(OnGrabbed);
                grab.lastSelectExited.RemoveListener(OnReleased);
            }
        }
    }
}
