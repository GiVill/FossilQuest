using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Excavation
{
    public enum BrushHitOutcome
    {
        None,
        Brushed,
        Cleared
    }

    [DisallowMultipleComponent]
    public sealed class DirtClump : MonoBehaviour
    {
        private const int VolumeResolution = 48;
        private const float MeshUpdateInterval = .05f;
        private static readonly List<DirtClump> activeClumps = new();

        private CleanableFossil owner;
        private BuriedFossil buried;
        private Transform blockTransform;
        private Mesh runtimeMesh;
        private DirtVolume volume;
        private bool initialized;
        private bool meshNeedsUpdate;
        private float nextMeshUpdate;

        internal static IReadOnlyList<DirtClump> ActiveClumps => activeClumps;
        public float Progress { get; private set; }
        public bool IsCleared => Progress >= 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearRegistry() => activeClumps.Clear();

        private void OnEnable()
        {
            Initialize();
            if (volume != null && !IsCleared)
                activeClumps.Add(this);
        }

        private void OnDisable() => activeClumps.Remove(this);

        private void LateUpdate()
        {
            if (meshNeedsUpdate && Time.unscaledTime >= nextMeshUpdate)
                UpdateMesh();
        }

        private void OnDestroy()
        {
            if (runtimeMesh)
                Destroy(runtimeMesh);
        }

        // Usa il blocco chiuso di Blender per riempire la griglia iniziale.
        // Crea una mesh per questa istanza, così la pulizia di un reperto non modifica il modello originale.
        internal void Initialize()
        {
            if (initialized)
                return;

            initialized = true;
            owner = GetComponentInParent<CleanableFossil>();
            buried = GetComponentInParent<BuriedFossil>();
            var filter = GetComponentInChildren<MeshFilter>(true);
            if (!filter || !filter.sharedMesh || !filter.sharedMesh.isReadable)
            {
                Debug.LogWarning("Il blocco di terra richiede una mesh chiusa e leggibile.", this);
                return;
            }

            var source = filter.sharedMesh;
            var soil = new DirtVolume(source, VolumeResolution);
            if (!soil.HasSoil)
            {
                Debug.LogWarning("La mesh del blocco non contiene un volume di terra.", this);
                return;
            }

            volume = soil;
            blockTransform = filter.transform;
            runtimeMesh = new Mesh { name = source.name + " Volume" };
            runtimeMesh.MarkDynamic();
            UpdateMesh();
            filter.sharedMesh = runtimeMesh;
        }

        // Converte la punta dalla scena allo spazio del blocco, così il taglio segue il reperto quando lo giri.
        // Sottrae terra con il raggio del pennello e toglie i residui quando è raggiunta la percentuale richiesta.
        internal BrushHitOutcome ApplyBrushStroke(Vector3 brushTip, float radius, float cleanFraction)
        {
            if (volume == null || !isActiveAndEnabled || IsCleared || (buried && !buried.IsExposed))
                return BrushHitOutcome.None;

            var localTip = blockTransform.InverseTransformPoint(brushTip);
            if (!volume.Carve(localTip, blockTransform.lossyScale, radius))
                return BrushHitOutcome.None;

            float removed = volume.RemovedFraction;
            if (removed >= cleanFraction)
            {
                ClearNow();
                return BrushHitOutcome.Cleared;
            }

            Progress = removed;
            meshNeedsUpdate = true;
            return BrushHitOutcome.Brushed;
        }

        // Ridisegna la superficie del blocco, comprese le pareti della cavità.
        // Raggruppa le passate ravvicinate per tenere fluida la pulizia.
        private void UpdateMesh()
        {
            volume.UpdateMesh(runtimeMesh);
            meshNeedsUpdate = false;
            nextMeshUpdate = Time.unscaledTime + MeshUpdateInterval;
        }

        // Rimuove i residui finali e avvisa il reperto che la pulizia è finita.
        private void ClearNow()
        {
            if (IsCleared)
                return;

            Progress = 1f;
            gameObject.SetActive(false);
            if (owner)
                owner.OnClumpCleared();
        }
    }
}
