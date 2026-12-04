using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Plays 3D bone/stone snap audio at the exact anchor position when a Triceratops piece locks in.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(TriceratopsAssemblyStation))]
    public sealed class TriceratopsAssemblyAudio : MonoBehaviour
    {
        [Tooltip("Suono 3D di incastro osso/pietra riprodotto sull'ancora del pezzo appena montato.")]
        [SerializeField] private SoundCue pieceSnapCue;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;

        private TriceratopsAssemblyStation station;

        private void Awake()
        {
            station = GetComponent<TriceratopsAssemblyStation>();
        }

        private void OnEnable()
        {
            if (!station)
                station = GetComponent<TriceratopsAssemblyStation>();

            station.PieceSnapped += HandlePieceSnapped;
        }

        private void OnDisable()
        {
            if (station)
                station.PieceSnapped -= HandlePieceSnapped;
        }

        private void HandlePieceSnapped(Vector3 anchorPosition, int placedCount, int totalCount)
        {
            Play(pieceSnapCue, anchorPosition);
        }

        private void Play(SoundCue cue, Vector3 position)
        {
            if (!cue || !cue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(cue, position);
        }

        [ContextMenu("Test/Riproduci incastro pezzo (Play Mode)")]
        private void TestSnap()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("TriceratopsAssemblyAudio: avvia Play Mode per provare il clack d'incastro.", this);
                return;
            }

            Play(pieceSnapCue, transform.position);
        }
    }
}
