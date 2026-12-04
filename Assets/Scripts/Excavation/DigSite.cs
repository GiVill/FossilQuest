using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class DigSite : MonoBehaviour
    {
        public enum DigState { SetupRequired, Digging, Emerging, ReadyToCollect, WaitingForNext, Finished }
        [Serializable] public sealed class ProgressEvent : UnityEvent<float> { }

        [Header("Scene references")]
        [SerializeField] BoxCollider digZone;
        [SerializeField] Transform fossilSpawnPoint;
        [SerializeField] Transform fossilRevealPoint;
        [Tooltip("Optional: assign Cave_Earth's collider to use the actual surface height.")]
        [SerializeField] Collider groundCollider;
        [Tooltip("Prefab assets with one XR Grab Interactable and Rigidbody on the root, and simple solid colliders.")]
        [SerializeField] GameObject[] fossilPrefabs = Array.Empty<GameObject>();
        [Header("Excavation")]
        [SerializeField, Min(1)] int strokesRequired = 12;
        [SerializeField, Min(.01f)] float emergenceSpeed = .5f;
        [SerializeField, Min(0)] float nextFossilDelay = 1;
        [SerializeField, Min(0)] float surfaceClearance = .02f;
        [SerializeField, Min(.01f)] float buriedPadding = .05f;
        [SerializeField, Min(0)] float minimumStrokeInterval = .15f;
        [Header("Digging particles")]
        [SerializeField] bool showDigParticles = true;
        [SerializeField, Range(1, 24)] int particlesPerStroke = 10;
        [Tooltip("Optional material override. By default uses Resources/Excavation/DigSoil.")]
        [SerializeField] Material soilParticleMaterial;
        [Header("Events")]
        [SerializeField] ProgressEvent onProgress = new ProgressEvent();
        [SerializeField] UnityEvent onFossilReady = new UnityEvent();
        [SerializeField] UnityEvent onFossilCollected = new UnityEvent();
        [SerializeField] UnityEvent onAllFossilsCollected = new UnityEvent();

        readonly List<GameObject> remaining = new List<GameObject>();
        GameObject current, currentPrefab;
        XRGrabInteractable currentGrab;
        Rigidbody body;
        Collider[] fossilColliders;
        bool[] colliderEnabled;
        bool originalGravity, originalKinematic, originalDetectCollisions;
        Vector3 buriedPosition, revealedPosition;
        float visibleProgress, lastStroke = float.NegativeInfinity, nextSpawnAt;
        int strokes;
        DigSoilParticles soilParticles;
        bool particleMaterialWarning;
        public DigState State { get; private set; } = DigState.SetupRequired;
        public float Progress => Mathf.Clamp01((float)strokes / Mathf.Max(1, strokesRequired));
        public GameObject CurrentFossil => current;
        public bool CanDig => isActiveAndEnabled && State == DigState.Digging && current != null;

        void Start()
        {
            if (digZone == null || !digZone.enabled || !digZone.isTrigger ||
                fossilSpawnPoint == null || fossilRevealPoint == null)
            { Debug.LogError("DigSite: assegna Dig Zone (Box Collider trigger), Spawn Point e Reveal Point.", this); return; }
            foreach (var prefab in fossilPrefabs)
            {
                if (prefab == null || remaining.Contains(prefab)) continue;
                if (!ValidPrefab(prefab))
                { Debug.LogError("DigSite: prefab non valido: " + prefab.name + ". Servono XR Grab Interactable e Rigidbody sulla radice, un collider solido e una mesh. Evita Rigidbody/Grab annidati.", prefab); continue; }
                remaining.Add(prefab);
            }
            if (remaining.Count == 0)
            { Debug.LogWarning("DigSite: nessun prefab valido assegnato; lo scavo resta in attesa di configurazione.", this); return; }
            SpawnNext();
        }

        static bool ValidPrefab(GameObject prefab)
        {
            if (!prefab.activeSelf || prefab.GetComponent<XRGrabInteractable>() == null ||
                prefab.GetComponent<Rigidbody>() == null ||
                prefab.GetComponentsInChildren<Rigidbody>(true).Length != 1 ||
                prefab.GetComponentsInChildren<XRGrabInteractable>(true).Length != 1) return false;
            bool solid = false, mesh = false;
            foreach (var collider in prefab.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeSelf) continue;
                if (collider is MeshCollider mc && (!mc.convex || mc.sharedMesh == null)) return false;
                solid = true;
            }
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null) mesh = true;
            return solid && mesh;
        }

        void SpawnNext()
        {
            if (remaining.Count == 0)
            { State = DigState.Finished; onAllFossilsCollected.Invoke(); return; }
            currentPrefab = remaining[UnityEngine.Random.Range(0, remaining.Count)];
            current = Instantiate(currentPrefab, fossilRevealPoint.position,
                fossilRevealPoint.rotation * currentPrefab.transform.rotation);
            currentGrab = current.GetComponent<XRGrabInteractable>();
            currentGrab.enabled = false;
            body = current.GetComponent<Rigidbody>();
            originalGravity = body.useGravity; originalKinematic = body.isKinematic;
            originalDetectCollisions = body.detectCollisions;
            body.isKinematic = true; body.useGravity = false; body.detectCollisions = false;
            fossilColliders = current.GetComponentsInChildren<Collider>(true);
            colliderEnabled = new bool[fossilColliders.Length];
            for (int i = 0; i < fossilColliders.Length; i++)
            { colliderEnabled[i] = fossilColliders[i].enabled; fossilColliders[i].enabled = false; }

            Bounds bounds = WorldMeshBounds(current);
            Vector3 surface = fossilRevealPoint.position;
            if (groundCollider != null && groundCollider.enabled)
            {
                var ray = new Ray(surface + Vector3.up * 2, Vector3.down);
                if (groundCollider.Raycast(ray, out RaycastHit hit, 10)) surface.y = hit.point.y;
                else Debug.LogWarning("DigSite: il terreno assegnato non si trova sotto Reveal Point; uso l'altezza del punto.", this);
            }
            // Center the visible geometry, not the imported asset's potentially offset pivot.
            revealedPosition = current.transform.position + new Vector3(
                surface.x - bounds.center.x, surface.y + surfaceClearance - bounds.min.y, surface.z - bounds.center.z);
            buriedPosition = revealedPosition + fossilSpawnPoint.position - fossilRevealPoint.position;
            buriedPosition.y = Mathf.Min(buriedPosition.y,
                revealedPosition.y - bounds.size.y - surfaceClearance - buriedPadding);
            current.transform.position = buriedPosition;
            strokes = 0; visibleProgress = 0; lastStroke = float.NegativeInfinity;
            State = DigState.Digging;
            currentGrab.selectEntered.AddListener(HandleCollected);
            onProgress.Invoke(0);
        }

        static Bounds WorldMeshBounds(GameObject root)
        {
            var bounds = new Bounds(); bool first = true;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var local = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var p = filter.transform.TransformPoint(local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }

        void Update()
        {
            if (State == DigState.WaitingForNext)
            { if (Time.time >= nextSpawnAt) SpawnNext(); return; }
            if (State == DigState.SetupRequired || State == DigState.Finished) return;
            if (current == null)
            {
                // A destroyed/uncollected piece is retried, not removed from the remaining pool.
                State = DigState.WaitingForNext; nextSpawnAt = Time.time + nextFossilDelay; return;
            }
            if (State != DigState.Digging && State != DigState.Emerging) return;
            visibleProgress = Mathf.MoveTowards(visibleProgress, Progress, emergenceSpeed * Time.deltaTime);
            current.transform.position = Vector3.Lerp(buriedPosition, revealedPosition, visibleProgress);
            if (State == DigState.Emerging && visibleProgress >= 1) MakeCollectable();
        }

        public bool IntersectsStroke(Vector3 previous, Vector3 tip)
        {
            return TryGetStrokePoint(previous, tip, out _);
        }

        bool TryGetStrokePoint(Vector3 previous, Vector3 tip, out Vector3 point)
        {
            point = tip;
            if (digZone == null || !digZone.enabled || !digZone.gameObject.activeInHierarchy) return false;
            var bounds = new Bounds(digZone.center, digZone.size);
            var a = digZone.transform.InverseTransformPoint(previous);
            var b = digZone.transform.InverseTransformPoint(tip);
            if (bounds.Contains(b)) return true;
            if (bounds.Contains(a)) { point = previous; return true; }
            var delta = b - a;
            if (delta.sqrMagnitude <= 1e-10f || !bounds.IntersectRay(new Ray(a, delta.normalized), out float distance)
                || distance > delta.magnitude) return false;
            point = digZone.transform.TransformPoint(a + delta.normalized * distance);
            return true;
        }

        public bool TryDigStroke(Vector3 previous, Vector3 tip)
        {
            if (!CanDig || !TryGetStrokePoint(previous, tip, out Vector3 point) || Time.time - lastStroke < minimumStrokeInterval) return false;
            lastStroke = Time.time;
            strokes = Mathf.Min(strokes + 1, Mathf.Max(1, strokesRequired));
            if (Progress >= 1) State = DigState.Emerging;
            PlaySoilFeedback(point);
            onProgress.Invoke(Progress);
            return true;
        }

        void PlaySoilFeedback(Vector3 point)
        {
            if (!showDigParticles) return;
            if (soilParticles == null)
            {
                var material = soilParticleMaterial;
                if (material == null) material = Resources.Load<Material>("Excavation/DigSoil");
                if (material == null)
                {
                    if (!particleMaterialWarning)
                        Debug.LogWarning("DigSite: manca il materiale delle particelle DigSoil.", this);
                    particleMaterialWarning = true;
                    return;
                }
                soilParticles = new DigSoilParticles(transform, material);
            }
            Vector3 normal = Vector3.up;
            if (groundCollider != null && groundCollider.enabled &&
                groundCollider.Raycast(new Ray(point + Vector3.up * 2, Vector3.down), out RaycastHit hit, 10))
            { point = hit.point; normal = hit.normal; }
            else if (fossilRevealPoint != null) point.y = fossilRevealPoint.position.y;
            soilParticles.Emit(point, normal, particlesPerStroke);
        }

        void MakeCollectable()
        {
            for (int i = 0; i < fossilColliders.Length; i++)
                if (fossilColliders[i] != null) fossilColliders[i].enabled = colliderEnabled[i];
            body.useGravity = originalGravity; body.isKinematic = originalKinematic;
            body.detectCollisions = originalDetectCollisions;
            ExcavationDropRecovery.Protect(body, currentGrab, parkUntilGrabbed: false);
            State = DigState.ReadyToCollect;
            currentGrab.enabled = true;
            onFossilReady.Invoke();
        }

        void HandleCollected(SelectEnterEventArgs args)
        {
            if (State != DigState.ReadyToCollect) return;
            currentGrab.selectEntered.RemoveListener(HandleCollected);
            remaining.Remove(currentPrefab);
            current = null; currentGrab = null; body = null; currentPrefab = null;
            strokes = 0; visibleProgress = 0;
            State = DigState.WaitingForNext; nextSpawnAt = Time.time + nextFossilDelay;
            onFossilCollected.Invoke();
        }

        void OnDestroy()
        {
            soilParticles?.Dispose();
            if (currentGrab != null) currentGrab.selectEntered.RemoveListener(HandleCollected);
            if (current != null) Destroy(current);
        }

        [ContextMenu("Test/Simula un colpo (solo Play Mode)")]
        void SimulateStroke()
        {
            if (!Application.isPlaying) { Debug.Log("Avvia Play Mode per simulare lo scavo.", this); return; }
            if (digZone == null) return;
            var point = digZone.transform.TransformPoint(digZone.center);
            TryDigStroke(point, point);
            Debug.Log("Scavo: " + strokes + "/" + strokesRequired + " — " + State, this);
        }

        [ContextMenu("Test/Anteprima particelle (solo Play Mode)")]
        void PreviewParticles()
        {
            if (!Application.isPlaying) { Debug.Log("Avvia Play Mode per vedere le particelle.", this); return; }
            if (digZone != null) PlaySoilFeedback(digZone.transform.TransformPoint(digZone.center));
        }
    }
}
