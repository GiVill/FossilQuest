using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Exhibition
{
    // Riproduce l'audio 3D delle teche nel punto di appoggio del reperto o della targhetta.
    [DisallowMultipleComponent]
    public sealed class MuseumExhibitionAudio : MonoBehaviour
    {
        [Tooltip("Suono 3D di appoggio del reperto sull'espositore.")]
        [SerializeField] private SoundCue specimenPlacedCue;
        [Tooltip("Conferma 3D quando viene abbinata la targhetta corretta.")]
        [SerializeField] private SoundCue labelCorrectCue;
        [Tooltip("Feedback 3D morbido quando viene scelta una targhetta errata.")]
        [SerializeField] private SoundCue labelWrongCue;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;

        // Ascolta gli esiti di tutte le teche della scena.
        private void OnEnable()
        {
            MuseumLabelQuiz.SpecimenPlaced += HandleSpecimenPlaced;
            MuseumLabelQuiz.LabelAnswered += HandleLabelAnswered;
        }

        private void OnDisable()
        {
            MuseumLabelQuiz.SpecimenPlaced -= HandleSpecimenPlaced;
            MuseumLabelQuiz.LabelAnswered -= HandleLabelAnswered;
        }

        private void HandleSpecimenPlaced(Vector3 position) => Play(specimenPlacedCue, position);

        private void HandleLabelAnswered(Vector3 position, bool isCorrect) =>
            Play(isCorrect ? labelCorrectCue : labelWrongCue, position);

        // Usa il player assegnato o quello condiviso nella scena.
        private void Play(SoundCue cue, Vector3 position)
        {
            if (!cue || !cue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(cue, position);
        }
    }
}
