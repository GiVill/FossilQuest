using System;
using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Gestisce le buche stratificate dello scavo: raggruppa le zolle per buca e per strato (Strato_1..3),
    /// permette di scavare con la pala solo lo strato aperto, riduce e rimuove le zolle in due palate
    /// e notifica i reperti sepolti (BuriedFossil) quando una zolla cambia stato.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class StratifiedDigSite : MonoBehaviour
    {
        public const string PitLocomotionLayerName = "PitLocomotion";
        public const string PitGeometryLayerName = "PitGeometry";

        [Tooltip("Superfici solide di scavo (includere Walkable e Default, escludere il layer della pala).")]
        [SerializeField] private LayerMask solidSurfaces = Physics.DefaultRaycastLayers;
        [SerializeField, Range(0.1f, 0.95f)] private float remainingWidth = 0.6f;   // Larghezza residua della zolla dopo la 1a palata.
        [SerializeField, Range(0.1f, 0.95f)] private float remainingHeight = 0.35f; // Altezza residua della zolla dopo la 1a palata.

        private const float SoilProbeHeight = 0.26f;       // Altezza da cui parte il raycast verso il basso sopra la punta.
        private const float MinimumUpwardNormal = 0.22f;   // Scarta superfici verticali (si scava solo dall'alto).
        private const int LayerCount = 3;                  // Numero di strati per buca (Strato_1..Strato_3).
        private const string GrabbableLayerName = "Grabbable";

        private readonly Dictionary<MeshCollider, Clod> clods = new();  // Mappa collider zolla -> stato della zolla.
        private readonly Collider[] overlapHits = new Collider[32];     // Buffer per risvegliare corpi sopra la zolla.
        private int grabbableLayerBit;
        private int pitGeometryLayerBit;

        // Evento ascoltato da BuriedFossil per verificare se un reperto è stato finalmente scoperto.
        internal event Action<MeshCollider> ClodChanged;

        // Maschera usata dal piccone per individuare le rocce e gli ostacoli che le coprono.
        internal int RockRaycastMask => solidSurfaces.value | grabbableLayerBit | pitGeometryLayerBit;

        private void Reset() => solidSurfaces = LayerMask.GetMask("Default", "Walkable");

        private void Awake()
        {
            int grabbableLayer = LayerMask.NameToLayer(GrabbableLayerName);
            grabbableLayerBit = grabbableLayer >= 0 ? 1 << grabbableLayer : 0;

            pitGeometryLayerBit = PitCollisionSetup.Configure(transform, grabbableLayer);
            RegisterClods();
        }

        // Scansiona la gerarchia della scena (Buca -> Strato_1..3 -> *_Zolla_*) e costruisce lo stato degli strati.
        private void RegisterClods()
        {
            var pits = new Dictionary<Transform, Pit>();
            foreach (var collider in GetComponentsInChildren<MeshCollider>(true))
            {
                if (!TryGetClodLayer(collider, out int index))
                    continue;

                var layerRoot = collider.transform.parent;
                var pitRoot = layerRoot.parent;
                if (!pits.TryGetValue(pitRoot, out var pit))
                {
                    pit = new Pit();
                    pits.Add(pitRoot, pit);
                }

                clods.Add(collider, new Clod(collider, pit, pit.Register(collider, layerRoot, index)));
            }

            if (clods.Count == 0)
                Debug.LogWarning("StratifiedDigSite: nessuna zolla trovata. Controlla gerarchia, MeshCollider e Solid Surfaces.", this);

            foreach (var pit in pits.Values)
                pit.Initialize();
        }

        private bool TryGetClodLayer(MeshCollider collider, out int index)
        {
            index = -1;
            if (!collider || !collider.enabled || !collider.gameObject.activeSelf ||
                collider.isTrigger || !collider.sharedMesh ||
                (solidSurfaces.value & (1 << collider.gameObject.layer)) == 0 ||
                !collider.name.Contains("_Zolla_", StringComparison.Ordinal))
                return false;

            var layer = collider.transform.parent;
            return layer && layer.parent && TryGetLayerIndex(layer.name, out index);
        }

        private static bool TryGetLayerIndex(string name, out int index)
        {
            index = -1;
            if (!name.StartsWith("Strato_", StringComparison.Ordinal) ||
                !int.TryParse(name.AsSpan("Strato_".Length), out int number))
                return false;

            index = number - 1;
            return index >= 0 && index < LayerCount;
        }

        internal bool ContainsClod(MeshCollider collider) => collider && clods.ContainsKey(collider);

        internal bool IsClodRemoved(MeshCollider collider) =>
            !collider || (clods.TryGetValue(collider, out var clod) && clod.IsRemoved);

        // Trova le zolle che coprono un oggetto (es. una roccia), ignorando quelle su cui l'oggetto poggia soltanto.
        internal MeshCollider[] FindOverlappingClods(Bounds worldBounds)
        {
            float supportTolerance = Mathf.Min(0.012f, worldBounds.size.y * 0.25f);
            var result = new List<MeshCollider>();
            foreach (var pair in clods)
            {
                var collider = pair.Key;
                if (!collider || pair.Value.IsRemoved || !collider.enabled || !collider.gameObject.activeInHierarchy)
                    continue;

                var clodBounds = collider.bounds;
                if (clodBounds.Intersects(worldBounds) && clodBounds.max.y > worldBounds.min.y + supportTolerance)
                    result.Add(collider);
            }

            return result.ToArray();
        }

        // Controlla se la punta della pala ha penetrato dall'alto una zolla appartenente allo strato attualmente aperto.
        internal bool TryFindDiggableClod(Vector3 tip, float penetrationPercent, out RaycastHit hit)
        {
            hit = default;
            if (!isActiveAndEnabled ||
                !Physics.Raycast(tip + Vector3.up * SoilProbeHeight, Vector3.down, out hit,
                    SoilProbeHeight, solidSurfaces, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < MinimumUpwardNormal ||
                hit.collider is not MeshCollider collider ||
                !clods.TryGetValue(collider, out var clod) || !clod.CanDig)
                return false;

            var bounds = collider.bounds;
            float requiredDepth = bounds.size.y * (penetrationPercent / 100f);
            return tip.y >= bounds.min.y && hit.point.y - tip.y >= requiredDepth;
        }

        // Prima palata: riduce la zolla e mostra le crepe dello strato. Seconda palata: rimuove la zolla.
        internal bool TryScoop(Collider target, out int soilLayer)
        {
            soilLayer = -1;
            if (!isActiveAndEnabled || target is not MeshCollider collider || !collider ||
                !collider.enabled || !collider.gameObject.activeInHierarchy ||
                !clods.TryGetValue(collider, out var clod) || !clod.CanDig)
                return false;

            soilLayer = clod.LayerIndex;
            var preScoopBounds = collider.bounds;
            if (clod.IsReduced)
                clod.Remove();
            else
                clod.Reduce(remainingWidth, remainingHeight);

            Physics.SyncTransforms();
            WakeBodiesAboveClod(preScoopBounds);
            ClodChanged?.Invoke(collider);
            return true;
        }

        // Risveglia eventuali corpi rigidi appoggiati sopra la zolla appena rimossa o ridotta.
        private void WakeBodiesAboveClod(Bounds clodBounds)
        {
            var center = clodBounds.center + Vector3.up * 0.12f;
            var halfExtents = clodBounds.extents + new Vector3(0.08f, 0.18f, 0.08f);
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, overlapHits, Quaternion.identity,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var body = overlapHits[i] ? overlapHits[i].attachedRigidbody : null;
                if (body && !body.isKinematic)
                    body.WakeUp();
            }
        }

        // Singola zolla scavabile: tiene traccia dello stato (intera -> ridotta -> rimossa).
        private sealed class Clod
        {
            private readonly MeshCollider collider;
            private readonly Pit pit;
            private readonly SoilLayer layer;
            private readonly Vector3 baseCenter;

            public bool IsReduced { get; private set; }
            public bool IsRemoved { get; private set; }
            public bool CanDig => !IsRemoved && layer.IsOpen;
            public int LayerIndex => layer.Index;

            public Clod(MeshCollider collider, Pit pit, SoilLayer layer)
            {
                this.collider = collider;
                this.pit = pit;
                this.layer = layer;
                var bounds = collider.sharedMesh.bounds;
                baseCenter = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            }

            public void Reduce(float width, float height)
            {
                layer.RevealCracks();
                // Mantiene fissa la base della zolla durante lo scalamento anche se il pivot importato è decentrato.
                var tr = collider.transform;
                var basePosition = tr.TransformPoint(baseCenter);
                tr.localScale = Vector3.Scale(tr.localScale, new Vector3(width, height, width));
                tr.position += basePosition - tr.TransformPoint(baseCenter);
                IsReduced = true;
            }

            public void Remove()
            {
                IsRemoved = true;
                collider.enabled = false;
                collider.gameObject.SetActive(false);
                pit.OnClodRemoved(layer);
            }
        }

        // Buca di scavo: apre gli strati in sequenza man mano che tutte le zolle dello strato corrente vengono rimosse.
        private sealed class Pit
        {
            private readonly SoilLayer[] layers = new SoilLayer[LayerCount];

            public SoilLayer Register(MeshCollider collider, Transform root, int index)
            {
                var layer = layers[index] ??= new SoilLayer(root, index);
                layer.Clods.Add(collider);
                return layer;
            }

            // Inizializza gli strati della buca: solo il primo strato parte aperto allo scavo.
            public void Initialize()
            {
                bool open = true;
                foreach (var layer in layers)
                {
                    if (layer == null)
                        continue;

                    layer.Remaining = layer.Clods.Count;
                    layer.PrepareVisuals();
                    layer.IsOpen = open;
                    open = false;
                }
            }

            // Quando le zolle rimaste nello strato arrivano a zero, apre automaticamente lo strato successivo.
            public void OnClodRemoved(SoilLayer layer)
            {
                if (--layer.Remaining != 0)
                    return;

                layer.IsOpen = false;
                for (int i = layer.Index + 1; i < layers.Length; i++)
                {
                    var next = layers[i];
                    if (next == null)
                        continue;

                    next.IsOpen = true;
                    next.RevealCracks();
                    break;
                }
            }
        }

        // Singolo strato di una buca: conta le zolle residue e coordina la sostituzione mesh integra -> crepata.
        private sealed class SoilLayer
        {
            public readonly int Index;
            public readonly List<MeshCollider> Clods = new();
            public int Remaining;
            public bool IsOpen;

            private readonly Transform root;
            private SoilLayerVisuals visuals;

            public SoilLayer(Transform root, int index)
            {
                this.root = root;
                Index = index;
            }

            public void PrepareVisuals() => visuals = SoilLayerVisuals.Prepare(root, Clods);

            public void RevealCracks()
            {
                visuals?.RevealCracks();
                visuals = null;
            }
        }
    }
}
