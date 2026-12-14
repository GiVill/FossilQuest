using System;
using FossilAR.UI.Shared;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Gestisce la pulizia con il pennello di un reperto (es. un pezzo del Triceratopo).
    /// Finché restano grumi di terra (DirtClump) attivi, il reperto non è ancora pronto
    /// per l'analisi né per il montaggio sulla pedana.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CleanableFossil : MonoBehaviour
    {
        private DirtClump[] clumps = Array.Empty<DirtClump>();  // Grumi di terra figli di questo reperto.
        private bool initialized;
        private bool cleanedRaised;  // Evita di registrare due volte il completamento pulizia negli hint.

        // True quando tutti i DirtClump del reperto sono stati spazzolati via.
        public bool IsClean
        {
            get
            {
                EnsureInitialized();
                if (cleanedRaised || clumps.Length == 0)
                    return true;

                for (int i = 0; i < clumps.Length; i++)
                {
                    var clump = clumps[i];
                    if (clump && !clump.IsCleared)
                        return false;
                }

                return true;
            }
        }

        // Frazione media di pulizia (0..1) calcolata su tutti i grumi del reperto.
        public float CleanProgress
        {
            get
            {
                EnsureInitialized();
                if (clumps.Length == 0 || cleanedRaised)
                    return 1f;

                float sum = 0f;
                for (int i = 0; i < clumps.Length; i++)
                    sum += clumps[i] ? clumps[i].Progress : 1f;
                return Mathf.Clamp01(sum / clumps.Length);
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (initialized)
                return;

            clumps = GetComponentsInChildren<DirtClump>(true);
            for (int i = 0; i < clumps.Length; i++)
                if (clumps[i])
                    clumps[i].Initialize();
            initialized = true;
            cleanedRaised = clumps.Length == 0;
        }

        // Quando tutti i blocchi sono rimossi, registra la pulizia per gli aiuti del museo.
        // Da questo momento IsClean permette di analizzare o montare il reperto.
        internal void OnClumpCleared()
        {
            if (cleanedRaised || !IsClean)
                return;

            cleanedRaised = true;
            HintManager.RecordFossilCleaned();
            HintManager.RecordToolUse(HintToolKind.Brush);
        }
    }
}
