using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Plays 3D impact and final rock-break cues at the exact contact point reported by DigTool.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(DigTool))]
    public sealed class PickaxeAudio : MonoBehaviour
    {
        [Tooltip("Colpo secco 3D riprodotto nel punto d'impatto su roccia o terreno.")]
        [SerializeField] private SoundCue impactCue;
        [Tooltip("Crepa e detriti 3D riprodotti solo alla rottura finale della roccia.")]
        [SerializeField] private SoundCue rockBreakCue;
        [Tooltip("Se attivo, sulla rottura finale sovrappone anche il colpo secco; disattivalo se la clip di rottura include già l'impatto.")]
        [SerializeField] private bool playImpactOnBreak = true;
        [Tooltip("Opzionale: lascia vuoto per usare automaticamente il SoundEffectPlayer in scena.")]
        [SerializeField] private SoundEffectPlayer soundPlayer;

        private DigTool digTool;

        private void Awake()
        {
            digTool = GetComponent<DigTool>();
        }

        private void OnEnable()
        {
            if (!digTool)
                digTool = GetComponent<DigTool>();

            digTool.Struck += HandleStruck;
        }

        private void OnDisable()
        {
            if (digTool)
                digTool.Struck -= HandleStruck;
        }

        private void HandleStruck(Vector3 hitPoint, RockStrikeOutcome outcome)
        {
            switch (outcome)
            {
                case RockStrikeOutcome.Hit:
                    Play(impactCue, hitPoint);
                    break;
                case RockStrikeOutcome.Broken:
                    if (playImpactOnBreak)
                        Play(impactCue, hitPoint);
                    Play(rockBreakCue, hitPoint);
                    break;
            }
        }

        private void Play(SoundCue cue, Vector3 position)
        {
            if (!cue || !cue.HasClip)
                return;

            var player = SoundEffectPlayer.Resolve(soundPlayer);
            if (player)
                player.Play(cue, position);
        }

        [ContextMenu("Test/Riproduci colpo su roccia (Play Mode)")]
        private void TestImpact()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("PickaxeAudio: avvia Play Mode per provare il colpo del piccone.", this);
                return;
            }

            HandleStruck(transform.position, RockStrikeOutcome.Hit);
        }

        [ContextMenu("Test/Riproduci rottura roccia (Play Mode)")]
        private void TestRockBreak()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("PickaxeAudio: avvia Play Mode per provare la rottura della roccia.", this);
                return;
            }

            HandleStruck(transform.position, RockStrikeOutcome.Broken);
        }
    }
}
