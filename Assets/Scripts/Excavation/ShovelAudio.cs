using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Plays distinct 3D audio cues for valid shovel scoop (load) and soil dump (spill) outcomes.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(ShovelDigTool))]
    public sealed class ShovelAudio : MonoBehaviour
    {
        [Tooltip("Suono 3D riprodotto quando una palata valida carica terra sulla lama.")]
        [SerializeField] private SoundCue scoopCue;
        [Tooltip("Suono 3D riprodotto quando la pala scarica la terra.")]
        [SerializeField] private SoundCue dumpCue;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;

        private ShovelDigTool shovel;

        private void Awake()
        {
            shovel = GetComponent<ShovelDigTool>();
        }

        private void OnEnable()
        {
            if (!shovel)
                shovel = GetComponent<ShovelDigTool>();

            shovel.Scooped += HandleScooped;
            shovel.Dumped += HandleDumped;
        }

        private void OnDisable()
        {
            if (!shovel)
                return;

            shovel.Scooped -= HandleScooped;
            shovel.Dumped -= HandleDumped;
        }

        private void HandleScooped(Vector3 position, int soilLayer) => Play(scoopCue, position);

        private void HandleDumped(Vector3 position, int soilLayer) => Play(dumpCue, position);

        private void Play(SoundCue cue, Vector3 position)
        {
            if (!cue || !cue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(cue, position);
        }

        [ContextMenu("Test/Riproduci carico terra (Play Mode)")]
        private void TestScoop()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("ShovelAudio: avvia Play Mode per provare il suono di carico.", this);
                return;
            }

            Play(scoopCue, transform.position);
        }

        [ContextMenu("Test/Riproduci scarico terra (Play Mode)")]
        private void TestDump()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("ShovelAudio: avvia Play Mode per provare il suono di scarico.", this);
                return;
            }

            Play(dumpCue, transform.position);
        }
    }
}
