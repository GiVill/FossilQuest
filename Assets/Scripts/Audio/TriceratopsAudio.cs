using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Triceratops
{
    // Riproduce il suono 3D di incastro nel punto in cui viene montato il pezzo.
    [DisallowMultipleComponent, RequireComponent(typeof(TriceratopsStation))]
    public sealed class TriceratopsAudio : MonoBehaviour
    {
        [Tooltip("Suono 3D di incastro osso/pietra riprodotto sull'ancora del pezzo appena montato.")]
        [SerializeField] private SoundCue pieceSnapCue;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;

        private TriceratopsStation station;

        private void OnEnable()
        {
            station = GetComponent<TriceratopsStation>();
            station.PieceSnapped += HandlePieceSnapped;
        }

        private void OnDisable()
        {
            if (station)
                station.PieceSnapped -= HandlePieceSnapped;
        }

        // La stazione passa la posizione dell'alloggiamento appena riempito.
        private void HandlePieceSnapped(Vector3 anchorPosition)
        {
            if (!pieceSnapCue || !pieceSnapCue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(pieceSnapCue, anchorPosition);
        }
    }
}
