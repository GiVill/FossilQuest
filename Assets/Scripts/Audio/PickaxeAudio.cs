using FossilAR.Audio;
using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Riproduce i suoni 3D di impatto e rottura roccia nel punto esatto segnalato da PickaxeTool.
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

        private void Awake() => digTool = GetComponent<PickaxeTool>();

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
                    SoundEffectPlayer.PlayAt(impactCue, hitPoint, soundPlayer);
                    break;
                case RockStrikeOutcome.Broken:
                    if (playImpactOnBreak)
                        SoundEffectPlayer.PlayAt(impactCue, hitPoint, soundPlayer);
                    SoundEffectPlayer.PlayAt(rockBreakCue, hitPoint, soundPlayer);
                    break;
            }
        }
    }
}
