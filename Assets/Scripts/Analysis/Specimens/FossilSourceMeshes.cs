using System.Linq;
using FossilAR.Excavation;
using UnityEngine;

namespace FossilAR.Analysis
{
    /// <summary>
    /// Utility che raccoglie i MeshRenderer reali di un reperto, escludendo l'ologramma di runtime
    /// e gli eventuali grumi di terra (DirtClump) ancora attaccati.
    /// </summary>
    internal static class FossilSourceMeshes
    {
        // Nome riservato al mesh ologramma generato a runtime durante il volo verso il pannello.
        public const string HologramName = "AnalysisHologram_Runtime";

        public static MeshRenderer[] Find(GameObject specimen, bool includeInactive = false) =>
            specimen.GetComponentsInChildren<MeshRenderer>(includeInactive)
                .Where(renderer => renderer && renderer.name != HologramName && !renderer.GetComponentInParent<DirtClump>())
                .ToArray();
    }
}
