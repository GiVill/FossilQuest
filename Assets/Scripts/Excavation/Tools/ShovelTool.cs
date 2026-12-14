using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Pala da scavo: affondando la punta in una zolla dello strato aperto la scava e carica la lama;
    /// inclinando la pala scarica la terra prima di poter scavare di nuovo.
    /// </summary>
    public sealed class ShovelTool : ExcavationToolBase
    {
        // Eventi ascoltati da ShovelAudio e dai suggerimenti UI.
        public event Action<Vector3, int> Scooped;      // Posizione di scavo e indice strato (0..2).
        public event Action<Vector3, int> Dumped;       // Posizione di scarico e indice strato (0..2).
        public event Action FullBladeBlocked;           // Invocato se il giocatore prova a scavare con la pala già piena.

        public bool IsLoaded => loadedLayer >= 0;

        [Header("Riferimenti")]
        [SerializeField] private StratifiedDigSite digSite;
        [SerializeField] private Transform tip;

        [Header("Scavo")]
        [Tooltip("Percentuale dell'altezza della zolla che la punta deve penetrare.")]
        [SerializeField, Range(1f, 50f)] private float penetrationPercent = 10f;

        private const float MinimumLoadedTime = 0.16f;        // Tempo minimo prima di poter scaricare la terra appena raccolta.
        private const float DumpAngle = 58f;                  // Inclinazione minima della lama rispetto alla verticale per scaricare.
        private const float MinimumTiltFromLoading = 22f;     // Rotazione minima rispetto alla posa di carico per evitare scarichi involontari.
        private const float FullBladeReminderDelay = 0.45f;
        private const float FullBladeReminderCooldown = 0.85f;

        private ShovelSoilEffects soilEffects;                // Gestisce il mucchietto sulla lama, particelle e cumulo a terra.
        private Vector3 bladeUpAtLoading;                     // Direzione "alto" della lama al momento dello scavo.
        private float loadedAt;                               // Istante in cui la pala è stata caricata.
        private float lastFullReminderAt;                     // Ultimo avviso "lama piena" inviato.
        private int loadedLayer = -1;                         // Strato di terra sulla lama (-1 = pala vuota).

        protected override Transform ToolTip => tip;
        protected override float EquipSettleTime => 0.22f;

        private Vector3 BladeUp => soilEffects ? soilEffects.BladeUp : transform.up;

        private void Reset() => tip = transform.Find("Shovel_Tip");

        protected override void OnToolAwake()
        {
            soilEffects = GetComponent<ShovelSoilEffects>();
            if (!soilEffects && transform.Find(ShovelSoilEffects.LoadAnchorName))
                soilEffects = gameObject.AddComponent<ShovelSoilEffects>();
        }

        protected override void OnToolEquipped()
        {
            lastFullReminderAt = float.NegativeInfinity;
        }

        protected override void OnToolReleased(SelectExitEventArgs args)
        {
            // Se il giocatore lascia la pala mentre è carica, scarica la terra nel punto attuale.
            if (!args.isCanceled && IsLoaded && tip)
                DumpLoad();
        }

        protected override void OnToolStoppedHolding() => ClearLoad();

        // A pala vuota controlla l'affondo verso il basso su una zolla scavabile;
        // a pala carica controlla l'inclinazione per scaricare la terra.
        protected override void OnToolTick(float deltaTime)
        {
            if (IsLoaded)
            {
                UpdateLoadedBlade();
                return;
            }

            if (TrySampleTipMotion(out _, out _, out var motion, out _) &&
                motion.y < 0f &&
                digSite &&
                digSite.TryFindDiggableClod(tip.position, penetrationPercent, out var hit) &&
                digSite.TryScoop(hit.collider, out int layer))
            {
                FillBlade(layer, hit);
            }
        }

        // Carica lo strato sulla lama, registra l'orientamento iniziale e avvia effetti visivi e aptici.
        private void FillBlade(int layer, RaycastHit hit)
        {
            loadedLayer = layer;
            loadedAt = Time.time;
            bladeUpAtLoading = BladeUp;
            ResetTipTracking();

            SendHaptic(0.22f, 0.045f);
            if (soilEffects)
            {
                soilEffects.ShowLoad(layer);
                soilEffects.EmitSoilBurst(layer, hit.point, hit.normal, 12, 1.05f);
            }

            Scooped?.Invoke(hit.point, layer);
        }

        // Svuota la pala quando viene inclinata oltre la soglia rispetto alla posa di carico;
        // se il giocatore prova a scavare ancora a lama piena, invia un breve promemoria.
        private void UpdateLoadedBlade()
        {
            float now = Time.time;
            var bladeUp = BladeUp;
            if (now - loadedAt >= MinimumLoadedTime &&
                Vector3.Angle(Vector3.up, bladeUp) >= DumpAngle &&
                Vector3.Angle(bladeUpAtLoading, bladeUp) >= MinimumTiltFromLoading)
            {
                SendHaptic(0.09f, 0.025f);
                DumpLoad();
                return;
            }

            if (now - loadedAt < FullBladeReminderDelay ||
                now - lastFullReminderAt < FullBladeReminderCooldown ||
                !digSite || !digSite.TryFindDiggableClod(tip.position, penetrationPercent, out _))
                return;

            lastFullReminderAt = now;
            SendHaptic(0.05f, 0.02f);
            FullBladeBlocked?.Invoke();
        }

        // Scarica la terra dalla lama, attiva particelle/cumulo a terra e libera la pala per lo scavo successivo.
        private void DumpLoad()
        {
            int layer = loadedLayer;
            Vector3 point = soilEffects ? soilEffects.Spill(layer, tip.position) : tip.position;
            ClearLoad();
            Dumped?.Invoke(point, layer);
        }

        private void ClearLoad()
        {
            if (soilEffects)
                soilEffects.HideLoad();
            loadedLayer = -1;
        }

        private void OnDrawGizmosSelected()
        {
            if (!tip)
                return;

            Gizmos.color = new Color(0.25f, 0.9f, 0.45f, 0.9f);
            Gizmos.DrawWireSphere(tip.position, 0.016f);
        }
    }
}
