using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Gestisce il distacco fisico, il lancio e la dissolvenza temporizzata delle metà
    /// e delle schegge quando una BreakableExcavationRock viene spaccata dal piccone.
    /// </summary>
    internal static class RockDebrisSpawner
    {
        private const string GrabbableLayerName = "Grabbable";
        private const int IgnoreRaycastLayer = 2;
        private const float HalfMass = 0.45f;
        private const float ShardMass = 0.08f;
        private const float HalfLifetime = 7.5f;
        private const float HalfShrinkDuration = 0.7f;
        private const float ShardLifetime = 4.5f;
        private const float ShardShrinkDuration = 0.5f;
        private const float DebrisFallDestroyDepth = 6f;

        // Stacca metà e schegge dal modello aperto, imposta fisica e collisioni e avvia il timer di scomparsa.
        internal static void Release(
            GameObject openedRoot,
            XRGrabInteractable enclosedFind,
            Vector3 rockCenter,
            Vector3 hitPoint,
            Vector3 inheritedVelocity,
            Transform worldParent,
            Rigidbody enclosedFindBody)
        {
            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            int pitLocomotionLayer = LayerMask.NameToLayer(StratifiedDigSite.PitLocomotionLayerName);
            int halfExcludeMask = (1 << IgnoreRaycastLayer) |
                (pitLocomotionLayer >= 0 ? (1 << pitLocomotionLayer) : 0);
            int shardExcludeMask = halfExcludeMask |
                (grabbableLayer >= 0 ? (1 << grabbableLayer) : 0);

            foreach (var filter in openedRoot.GetComponentsInChildren<MeshFilter>(false))
            {
                if (!filter || !filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled)
                    continue;

                // Salta eventuali mesh che appartengono al reperto liberato.
                if (enclosedFind && (filter.transform == enclosedFind.transform ||
                    filter.transform.IsChildOf(enclosedFind.transform)))
                    continue;

                bool isShard = IsShardTransform(filter.transform);
                int pieceExcludeMask = isShard ? shardExcludeMask : halfExcludeMask;
                var piece = filter.gameObject;
                var pieceCenter = renderer.bounds.center;

                piece.transform.SetParent(worldParent, worldPositionStays: true);
                piece.layer = IgnoreRaycastLayer;

                var collider = EnsureDebrisCollider(piece, filter.sharedMesh, isShard);
                if (collider)
                    collider.excludeLayers = pieceExcludeMask;

                if (!piece.TryGetComponent<Rigidbody>(out var pieceBody))
                    pieceBody = piece.AddComponent<Rigidbody>();

                pieceBody.mass = isShard ? ShardMass : HalfMass;
                pieceBody.useGravity = true;
                pieceBody.isKinematic = false;
                pieceBody.detectCollisions = true;
                pieceBody.linearDamping = 0.25f;
                pieceBody.angularDamping = 0.4f;
                pieceBody.maxDepenetrationVelocity = isShard ? 1.2f : 0.65f;
                pieceBody.collisionDetectionMode = isShard
                    ? CollisionDetectionMode.Discrete
                    : CollisionDetectionMode.ContinuousSpeculative;
                pieceBody.excludeLayers = pieceExcludeMask;

                LaunchDebris(pieceBody, pieceCenter - rockCenter, pieceCenter - hitPoint, inheritedVelocity, isShard);

                var lifetime = piece.AddComponent<RockDebrisLifetime>();
                lifetime.Configure(
                    lifetimeSeconds: isShard ? ShardLifetime : HalfLifetime,
                    shrinkDurationSeconds: isShard ? ShardShrinkDuration : HalfShrinkDuration,
                    minY: rockCenter.y - DebrisFallDestroyDepth,
                    supportedBody: isShard ? null : enclosedFindBody);
            }
        }

        // Applica una spinta iniziale verso l'esterno (le schegge partono più veloci e ruotano più delle metà).
        private static void LaunchDebris(
            Rigidbody pieceBody,
            Vector3 awayFromCenter,
            Vector3 awayFromHit,
            Vector3 inheritedVelocity,
            bool isShard)
        {
            if (awayFromCenter.sqrMagnitude < 0.00001f)
            {
                var randomFlat = UnityEngine.Random.insideUnitCircle.normalized;
                awayFromCenter = new Vector3(randomFlat.x, 0f, randomFlat.y);
            }
            else
            {
                awayFromCenter.Normalize();
            }

            if (awayFromHit.sqrMagnitude > 0.0001f)
                awayFromCenter = (awayFromCenter * 0.7f + awayFromHit.normalized * 0.3f).normalized;

            var launchDirection = (awayFromCenter + Vector3.up * (isShard ? 0.45f : 0.25f)).normalized;
            float speed = isShard ? UnityEngine.Random.Range(0.75f, 1.45f) : UnityEngine.Random.Range(0.35f, 0.65f);
            pieceBody.linearVelocity = inheritedVelocity * 0.4f + launchDirection * speed;
            pieceBody.angularVelocity = UnityEngine.Random.insideUnitSphere * (isShard ? 8f : 3.5f);
            pieceBody.WakeUp();
        }

        private static bool IsShardTransform(Transform node)
        {
            if (node.name.IndexOf("_Shard_", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            for (var parent = node.parent; parent; parent = parent.parent)
                if (string.Equals(parent.name, "Schegge", StringComparison.OrdinalIgnoreCase))
                    return true;

            return false;
        }

        // Garantisce un singolo BoxCollider leggero per la caduta del frammento.
        private static BoxCollider EnsureDebrisCollider(GameObject piece, Mesh mesh, bool isShard)
        {
            BoxCollider box = null;
            foreach (var col in piece.GetComponents<Collider>())
            {
                if (!col) continue;
                if (col is BoxCollider existingBox && !box)
                    box = existingBox;
                else
                    col.enabled = false;
            }

            if (!box)
            {
                box = piece.AddComponent<BoxCollider>();
                if (mesh)
                {
                    var bounds = mesh.bounds;
                    box.center = bounds.center;
                    box.size = Vector3.Max(bounds.size, Vector3.one * (isShard ? 0.005f : 0.015f));
                }
            }

            box.isTrigger = false;
            box.enabled = true;
            return box;
        }

        // Componente temporaneo sui singoli frammenti: li rimpicciolisce e li distrugge dopo lifetimeSeconds.
        [AddComponentMenu("")]
        private sealed class RockDebrisLifetime : MonoBehaviour
        {
            private float lifetime;
            private float shrinkDuration;
            private float minY;
            private Vector3 initialScale;
            private float age;
            private Rigidbody supportedBody;
            private bool wokeOnShrink;

            internal void Configure(float lifetimeSeconds, float shrinkDurationSeconds, float minY, Rigidbody supportedBody)
            {
                lifetime = lifetimeSeconds;
                shrinkDuration = Mathf.Max(0.05f, shrinkDurationSeconds);
                this.minY = minY;
                this.supportedBody = supportedBody;
                wokeOnShrink = false;
                initialScale = transform.localScale;
            }

            private void WakeSupportedBody()
            {
                if (supportedBody && !supportedBody.isKinematic)
                    supportedBody.WakeUp();
            }

            private void Update()
            {
                if (transform.position.y < minY)
                {
                    WakeSupportedBody();
                    Destroy(gameObject);
                    return;
                }

                age += Time.deltaTime;
                if (age < lifetime)
                    return;

                if (!wokeOnShrink)
                {
                    wokeOnShrink = true;
                    WakeSupportedBody();
                }

                float t = Mathf.Clamp01((age - lifetime) / shrinkDuration);
                transform.localScale = initialScale * (1f - Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                {
                    WakeSupportedBody();
                    Destroy(gameObject);
                }
            }
        }
    }
}
