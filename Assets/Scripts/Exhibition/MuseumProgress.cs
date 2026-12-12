using System;
using System.Collections.Generic;
using FossilAR.Triceratops;
using UnityEngine;

namespace FossilAR.Exhibition
{
    [DisallowMultipleComponent]
    public sealed class MuseumProgress : MonoBehaviour
    {
        [SerializeField] private MuseumExhibitCatalog catalog;
        [SerializeField] private TriceratopsStation triceratops;
        private readonly HashSet<string> exhibited = new(StringComparer.Ordinal);

        public event Action Changed;
        public MuseumExhibitCatalog Catalog => catalog;
        public TriceratopsStation Triceratops => triceratops;
        public int ExhibitTotal => catalog ? catalog.Entries.Count : 0;
        public int ExhibitedCount => exhibited.Count;
        public int TriceratopsTotal => triceratops ? triceratops.TotalCount : 0;
        public int TriceratopsPlaced => triceratops ? triceratops.PlacedCount : 0;
        public bool AreAllExhibitsCompleted => ExhibitTotal > 0 && ExhibitedCount >= ExhibitTotal;
        public bool IsTriceratopsCompleted => TriceratopsTotal > 0 && TriceratopsPlaced == TriceratopsTotal;
        public bool IsExperienceCompleted => AreAllExhibitsCompleted && IsTriceratopsCompleted;

        public bool IsExhibited(string socketId) => exhibited.Contains(socketId);

        // Una teca conta una volta sola. L'evento aggiorna il tutorial e il pannello finale.
        internal void RecordExhibited(MuseumExhibitCatalog.Entry entry)
        {
            if (exhibited.Add(entry.SocketId))
                Changed?.Invoke();
        }

        private void OnEnable()
        {
            if (triceratops)
                triceratops.PiecePlaced.AddListener(OnPiecePlaced);
        }

        private void OnDisable()
        {
            if (triceratops)
                triceratops.PiecePlaced.RemoveListener(OnPiecePlaced);
        }

        // Anche il montaggio aggiorna il progresso complessivo del museo.
        private void OnPiecePlaced(int placed, int total) => Changed?.Invoke();
    }
}
