using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Plays 3D impact and final rock-break cues at the exact contact point reported by PickaxeTool.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(PickaxeTool))]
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

        private PickaxeTool digTool;

        private void Awake()
        {
            digTool = GetComponent<PickaxeTool>();
        }

        private void OnEnable()
        {
            if (!digTool)
                digTool = GetComponent<PickaxeTool>();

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
    }
}
