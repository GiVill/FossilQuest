using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Exhibition
{
    /// <summary>
    /// Plays 3D exhibition sounds for all MuseumLabelQuiz stations (specimen set-down and label correct/wrong).
    /// </summary>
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

        private void Play(SoundCue cue, Vector3 position)
        {
            if (!cue || !cue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(cue, position);
        }

        [ContextMenu("Test/Riproduci appoggio reperto (Play Mode)")]
        private void TestPlace()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("MuseumExhibitionAudio: avvia Play Mode per provare l'appoggio.", this);
                return;
            }

            Play(specimenPlacedCue, transform.position);
        }

        [ContextMenu("Test/Riproduci targhetta corretta (Play Mode)")]
        private void TestCorrect()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("MuseumExhibitionAudio: avvia Play Mode per provare la conferma.", this);
                return;
            }

            Play(labelCorrectCue, transform.position);
        }

        [ContextMenu("Test/Riproduci targhetta errata (Play Mode)")]
        private void TestWrong()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("MuseumExhibitionAudio: avvia Play Mode per provare l'errore.", this);
                return;
            }

            Play(labelWrongCue, transform.position);
        }
    }
}
