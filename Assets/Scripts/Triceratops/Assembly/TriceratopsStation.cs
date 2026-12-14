using System;
using FossilAR.UI.Hints;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.Events;

namespace FossilAR.Triceratops
{
    /// <summary>
    /// Coordina l'assemblaggio degli 8 pezzi del Triceratopo: controlla i pezzi rilasciati vicino
    /// agli alloggiamenti (TriceratopsSocket), aggiorna progresso/audio e avvia TriceratopsReward a completamento.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TriceratopsStation : MonoBehaviour
    {
        private const int PartCount = 8;  // Numero fisso di pezzi ossei che compongono lo scheletro completo.

        [Serializable]
        public sealed class AssemblyProgressEvent : UnityEvent<int, int>
        {
        }

        [SerializeField] private TriceratopsSocket[] sockets = Array.Empty<TriceratopsSocket>(); // Gli 8 alloggiamenti sulla pedana.
        [SerializeField] private TriceratopsReward reward;                                       // Sequenza animata finale (RiseUp + Roar).
        [SerializeField, Min(0)] private float rewardDelay = .75f;                               // Breve pausa dopo l'8° pezzo prima dell'animazione.
        [SerializeField] private AssemblyProgressEvent onPiecePlaced = new();                    // Evento (piazzati, totali) per progresso e UI.

        private readonly TriceratopsHints hints = new();
        private bool initialized;
        private bool rewardStarted;  // Evita di avviare la ricompensa finale più di una volta.
        private float rewardAt;      // Istante (Time.time) in cui far partire la ricompensa dopo l'ultimo pezzo.

        public event Action<Vector3> PieceSnapped;
        public int PlacedCount { get; private set; }
        public int TotalCount => sockets?.Length ?? 0;
        public TriceratopsReward Reward => reward;
        public AssemblyProgressEvent PiecePlaced => onPiecePlaced;
        private bool IsComplete => PlacedCount == TotalCount;

        private void Awake() => Initialize();

        private void OnEnable()
        {
            Initialize();
            if (!initialized || rewardStarted)
                return;
            foreach (var socket in sockets)
                socket.ShowGuide(true);
        }

        // Controlla che la pedana abbia un alloggiamento per ogni pezzo e prepara guide e ricompensa.
        private void Initialize()
        {
            if (initialized)
                return;
            if (TotalCount != PartCount)
            {
                Debug.LogError("Triceratops: servono otto posizioni configurate.", this);
                enabled = false;
                return;
            }

            var usedParts = new bool[PartCount];
            foreach (var socket in sockets)
            {
                int id = socket ? (int)socket.PartId : -1;
                if (!socket || !socket.Anchor || !socket.AssembledModel || id < 0 || id >= PartCount || usedParts[id])
                {
                    Debug.LogError("Triceratops: alloggiamento incompleto o identificativo non valido o duplicato.", this);
                    enabled = false;
                    return;
                }

                usedParts[id] = true;
            }

            initialized = true;
            foreach (var socket in sockets)
                socket.Initialize();
            if (reward)
                reward.Prepare();
        }

        // Dopo gli aggiornamenti XR cerca i pezzi rilasciati. A scheletro completo gestisce solo il premio.
        private void LateUpdate()
        {
            if (!initialized)
                return;

            float now = Time.time;
            if (!IsComplete)
            {
                var pieces = FossilAssemblyPiece.ActivePieces;
                // L'aggancio rimuove il pezzo dalla lista, quindi la scorriamo dalla fine.
                for (int i = pieces.Count - 1; i >= 0 && !IsComplete; i--)
                    if (i < pieces.Count && pieces[i])
                        TryPlacePiece(pieces[i], now);

                if (!IsComplete)
                    hints.Update(this, pieces, sockets);
            }

            if (IsComplete)
                TryStartReward(now);
        }

        // Prova gli alloggiamenti e comunica l'aggancio all'audio, al tutorial e al progresso del museo.
        private void TryPlacePiece(FossilAssemblyPiece piece, float now)
        {
            foreach (var socket in sockets)
            {
                if (!socket.TryPlace(piece, now))
                    continue;
                PlacedCount++;
                if (IsComplete)
                    rewardAt = now + rewardDelay;

                HintManager.RecordTriceratopsMounted();
                PieceSnapped?.Invoke(socket.Anchor.position);
                onPiecePlaced.Invoke(PlacedCount, TotalCount);
                return;
            }
        }

        // Nasconde lo scheletro montato soltanto quando il modello animato è partito.
        private void TryStartReward(float now)
        {
            if (rewardStarted || now < rewardAt || !reward || !reward.Begin())
                return;
            rewardStarted = true;
            foreach (var socket in sockets)
                socket.HideForReward();
        }

        // Nasconde le guide degli alloggiamenti vuoti quando si disattiva la pedana.
        private void OnDisable()
        {
            if (initialized && !rewardStarted)
                foreach (var socket in sockets)
                    if (socket != null)
                        socket.ShowGuide(false);
        }
    }
}
