using System;
using System.Collections.Generic;
using FossilAR.Analysis;
using UnityEngine;

namespace FossilAR.Exhibition
{
    [CreateAssetMenu(menuName = "FossilAR/Catalogo esposizione")]
    public sealed class MuseumExhibitCatalog : ScriptableObject
    {
        internal const int LabelsPerQuiz = 3;

        [Serializable]
        public sealed class LabelOption
        {
            [SerializeField] private string id;
            [SerializeField] private GameObject model;

            public string Id => id;
            public GameObject Model => model;
        }

        [Serializable]
        public sealed class Entry
        {
            [SerializeField] private string socketId;
            [SerializeField] private FossilAnalysisProfile analysisProfile;
            [SerializeField] private string label;
            [SerializeField] private GameObject displayModel;
            [SerializeField] private string correctLabelId;
            [SerializeField] private bool shuffleLabels = true;
            [SerializeField] private LabelOption[] labelOptions = Array.Empty<LabelOption>();

            public string SocketId => socketId;
            public FossilAnalysisProfile AnalysisProfile => analysisProfile;
            public string Label => label;
            public GameObject DisplayModel => displayModel;
            public string CorrectLabelId => correctLabelId;
            public bool ShuffleLabels => shuffleLabels;
            public IReadOnlyList<LabelOption> LabelOptions => labelOptions;
            internal bool IsValid => analysisProfile && !string.IsNullOrWhiteSpace(socketId) &&
                !string.IsNullOrWhiteSpace(label);

            // Una teca pronta ha il modello espositivo e tre opzioni distinte, di cui una corretta.
            public bool HasLabelQuiz
            {
                get
                {
                    if (!displayModel || string.IsNullOrWhiteSpace(correctLabelId) || labelOptions?.Length != LabelsPerQuiz)
                        return false;
                    var ids = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var option in labelOptions)
                        if (option == null || !option.Model || string.IsNullOrWhiteSpace(option.Id) || !ids.Add(option.Id))
                            return false;
                    return ids.Contains(correctLabelId);
                }
            }
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        public IReadOnlyList<Entry> Entries => entries;

        // Trova nel catalogo la voce associata all'ID che la teca espone nell'Inspector.
        public Entry FindBySocketId(string socketId) =>
            entries == null ? null : Array.Find(entries, entry => entry != null && entry.SocketId == socketId);

        // Il controllo di scena usa questa funzione per segnalare voci incomplete o doppie.
        public void Validate()
        {
            if (entries == null || entries.Length == 0)
                throw new InvalidOperationException("Il catalogo dell’esposizione è vuoto.");

            var socketIds = new HashSet<string>(StringComparer.Ordinal);
            var profiles = new HashSet<FossilAnalysisProfile>();
            foreach (var entry in entries)
            {
                if (entry == null || !entry.IsValid || !socketIds.Add(entry.SocketId) || !profiles.Add(entry.AnalysisProfile))
                    throw new InvalidOperationException($"Voce incompleta o duplicata nel catalogo: {entry?.SocketId}");
                if (!entry.HasLabelQuiz)
                    throw new InvalidOperationException($"Controlla il modello esposto, le tre targhette e la risposta corretta di {entry.SocketId}.");
            }
        }
    }
}
