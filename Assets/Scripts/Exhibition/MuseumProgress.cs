using System;
using System.Collections.Generic;
using FossilAR.Excavation;
using UnityEngine;

namespace FossilAR.Exhibition
{
    [DisallowMultipleComponent]
    public sealed class MuseumProgress : MonoBehaviour
    {
        [SerializeField] private MuseumExhibitCatalog catalog;
        [SerializeField] private TriceratopsAssemblyStation triceratops;
        private readonly HashSet<string> exhibited = new(StringComparer.Ordinal);

        public event Action Changed;
        public MuseumExhibitCatalog Catalog => catalog;
        public int ExhibitTotal => catalog ? catalog.Entries.Count : 0;
        public int ExhibitedCount => exhibited.Count;
        public int TriceratopsTotal => triceratops ? triceratops.TotalCount : 0;
        public int TriceratopsMissing => triceratops ? triceratops.TotalCount - triceratops.PlacedCount : 0;

        public IEnumerable<string> MissingPieceNames()
        {
            if (!triceratops)
                yield break;
            foreach (var socket in triceratops.Sockets)
                if (socket && !socket.IsFilled)
                    yield return FossilAssemblyPiece.GetDisplayName(socket.PartId);
        }

        public bool IsExhibited(string socketId) => exhibited.Contains(socketId);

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

        private void OnPiecePlaced(int placed, int total) => Changed?.Invoke();
    }
}
