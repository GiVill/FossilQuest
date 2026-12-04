using System;
using System.Collections.Generic;
using UnityEngine;
using FossilAR.Excavation;

namespace FossilAR.Exhibition
{
    [CreateAssetMenu(menuName = "FossilAR/Catalogo esposizione")]
    public sealed class MuseumExhibitCatalog : ScriptableObject
    {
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

            public bool HasLabelQuiz
            {
                get
                {
                    if (!displayModel || string.IsNullOrWhiteSpace(correctLabelId) || labelOptions.Length != 3)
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

        public Entry Find(FossilAnalysisProfile profile) =>
            profile ? Array.Find(entries, entry => entry != null && entry.AnalysisProfile == profile) : null;

        public Entry FindBySocketId(string socketId) => Array.Find(entries, entry => entry != null && entry.SocketId == socketId);

        public void Validate()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var profiles = new HashSet<FossilAnalysisProfile>();
            if (entries.Length == 0)
                throw new InvalidOperationException("Il catalogo dell’esposizione è vuoto.");
            foreach (var entry in entries)
                if (entry == null || !entry.IsValid || !ids.Add(entry.SocketId) || !profiles.Add(entry.AnalysisProfile))
                    throw new InvalidOperationException($"Voce incompleta o duplicata nel catalogo: {entry?.SocketId}");
        }
    }
}
