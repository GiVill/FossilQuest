using System;
using System.Collections.Generic;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Gestisce la transizione visiva di uno strato di terra: mostra una superficie integra unica
    /// finché lo strato è intatto e passa alle zolle crepate al primo colpo di pala o all'apertura dello strato.
    /// </summary>
    internal sealed class SoilLayerVisuals
    {
        private readonly GameObject intact;
        private readonly (MeshFilter Filter, MeshRenderer Renderer, Mesh CrackedMesh)[] clods;

        private SoilLayerVisuals(GameObject intact, (MeshFilter, MeshRenderer, Mesh)[] clods)
        {
            this.intact = intact;
            this.clods = clods;
        }

        // Prepara lo strato mostrando la mesh integra unica e nascondendo i renderer delle singole zolle.
        public static SoilLayerVisuals Prepare(Transform layerRoot, List<MeshCollider> clods)
        {
            Transform intact = null;
            Transform library = null;
            foreach (Transform child in layerRoot)
            {
                if (child.name.EndsWith("_Integro", StringComparison.Ordinal))
                    intact = child;
                else if (child.name.EndsWith("_Zolle_Crepate", StringComparison.Ordinal))
                    library = child;
            }

            if (library)
                library.gameObject.SetActive(false);
            if (intact)
                intact.gameObject.SetActive(false);

            if (!intact || !intact.TryGetComponent<MeshRenderer>(out var intactRenderer) || !library)
            {
                Debug.LogWarning("SoilLayerVisuals: missing intact mesh or cracked mesh library. Using the original clod visuals.", layerRoot);
                return null;
            }

            // Validate the whole layer before hiding its original renderers.
            var visuals = new (MeshFilter Filter, MeshRenderer Renderer, Mesh CrackedMesh)[clods.Count];
            for (int i = 0; i < clods.Count; i++)
            {
                var clod = clods[i];
                var cracked = library.Find(clod.name + "_Crepata");
                if (!clod.TryGetComponent<MeshFilter>(out var filter) ||
                    !clod.TryGetComponent<MeshRenderer>(out var renderer) ||
                    !cracked || !cracked.TryGetComponent<MeshFilter>(out var source) || !source.sharedMesh)
                {
                    Debug.LogWarning($"SoilLayerVisuals: missing mesh or renderer for {clod.name}. Using the original clod visuals.", layerRoot);
                    return null;
                }

                visuals[i] = (filter, renderer, source.sharedMesh);
            }

            intact.localScale = Vector3.one;
            intactRenderer.enabled = true;
            intact.gameObject.SetActive(true);
            foreach (var clod in visuals)
                clod.Renderer.enabled = false;

            return new SoilLayerVisuals(intact.gameObject, visuals);
        }

        // Nasconde la superficie integra e sostituisce le singole zolle con la loro variante crepata.
        public void RevealCracks()
        {
            intact.SetActive(false);
            foreach (var (filter, renderer, crackedMesh) in clods)
            {
                filter.sharedMesh = crackedMesh;
                renderer.enabled = true;
            }
        }
    }
}
