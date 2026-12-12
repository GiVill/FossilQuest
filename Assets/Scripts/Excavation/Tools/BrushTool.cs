using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Pennello da archeologo per rimuovere la terra (DirtClump) dai fossili.
    /// Funziona sia col fossile appoggiato nella buca/tavolo sia tenuto nell'altra mano.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class BrushTool : MonoBehaviour
    {
        public event Action<Vector3, BrushHitOutcome> Brushed;

        private static readonly Color BrushDustColor = new Color(0.38f, 0.25f, 0.16f, 1f);
        private const float EquipSettleTime = 0.18f;
        private const float MinimumBrushSpeed = 0.06f;
        private const float MaxFrameTravel = 0.35f;

        [Header("Riferimenti")]
        [SerializeField] private Transform tip;
        [Tooltip("Premi Grip per equipaggiare; premi di nuovo Grip per lasciare andare il pennello.")]
        [SerializeField] private bool toggleEquip = true;

        [Header("Pulizia")]
        [Tooltip("Raggio in metri della sfera di terra scavata attorno alla punta.")]
        [SerializeField, Min(0.02f)] private float brushRadius = 0.115f;
        [Tooltip("Percentuale di terra da rimuovere prima che spariscano i residui.")]
        [SerializeField, Range(1, 100)] private int autoCleanPercent = 90;

        [Header("Feedback")]
        [SerializeField] private bool enableHaptics = true;

        private XRGrabInteractable grab;
        private XRBaseInputInteractor hand;
        private ToolEquipToggleSession equipSession;
        private Transform trackingFrame;
        private DigSoilParticles dustParticles;

        private Pose? previousSample;
        private float canBrushAt;
        private float nextParticleAt;
        private float nextHapticAt;

        private void Reset()
        {
            tip = FindBrushTip();
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            if (!tip)
                tip = FindBrushTip();

            ExcavationDropRecovery.IgnoreGrabbableCollisions(gameObject);
            if (TryGetComponent<Rigidbody>(out var body))
                ExcavationDropRecovery.Protect(body, grab);
        }

        private void OnEnable()
        {
            grab.selectEntered.AddListener(OnSelected);
            grab.selectExited.AddListener(OnReleased);

            foreach (var selector in grab.interactorsSelecting)
            {
                if (selector is XRBaseInputInteractor input)
                {
                    BeginHolding(input);
                    break;
                }
            }
        }

        private void OnDisable()
        {
            if (grab)
            {
                grab.selectEntered.RemoveListener(OnSelected);
                grab.selectExited.RemoveListener(OnReleased);
            }
            StopHolding();
        }

        private void OnDestroy() => dustParticles?.Dispose();

        private void OnSelected(SelectEnterEventArgs args)
        {
            if (!hand && args.interactorObject is XRBaseInputInteractor input)
                BeginHolding(input);
        }

        private void OnReleased(SelectExitEventArgs args)
        {
            if (ReferenceEquals(args.interactorObject, hand))
                StopHolding();
        }

        // Salva la mano che impugna il pennello e il rig usato per misurare la punta.
        // Aspetta che finisca lo scatto iniziale del modello verso la mano prima di contare le passate.
        private void BeginHolding(XRBaseInputInteractor input)
        {
            hand = input;
            var origin = input.GetComponentInParent<XROrigin>();
            trackingFrame = origin ? origin.transform : null;
            if (toggleEquip)
                equipSession = ToolEquipToggleSession.Acquire(input, grab);
            canBrushAt = Time.time + EquipSettleTime;
            previousSample = null;
        }

        // Ripristina la presa XR e scarta l'ultimo campione, così il rilascio non conta come passata.
        private void StopHolding()
        {
            ReleaseEquipSession();
            hand = null;
            trackingFrame = null;
            previousSample = null;
        }

        private void ReleaseEquipSession()
        {
            if (equipSession)
                equipSession.Release(grab);
            equipSession = null;
        }

        // Ogni frame verifica la presa, legge il gesto e prova a scavare attorno alla punta.
        // Riproduce il feedback solo quando una parte della terra è stata rimossa.
        private void LateUpdate()
        {
            if (!toggleEquip && equipSession)
                ReleaseEquipSession();

            if (!hand || !hand.isActiveAndEnabled || !grab || !grab.isSelected || !tip ||
                Time.time < canBrushAt)
            {
                previousSample = null;
                return;
            }

            if (!TryGetBrushStroke(out var brushTip))
                return;

            var outcome = ApplyStroke(brushTip);
            if (outcome != BrushHitOutcome.None)
                PlayStrokeFeedback(outcome, brushTip);
        }

        // Confronta la punta di questo frame con quella del precedente nello spazio del rig.
        // Così il movimento con lo stick, gli scatti di tracking e le rotazioni brusche non contano come passate.
        private bool TryGetBrushStroke(out Vector3 brushTip)
        {
            brushTip = tip.position;
            var currentLocal = trackingFrame ? trackingFrame.InverseTransformPoint(brushTip) : brushTip;
            var frameRot = trackingFrame ? trackingFrame.rotation : Quaternion.identity;
            var previous = previousSample;
            previousSample = new Pose(currentLocal, frameRot);
            if (!previous.HasValue)
                return false;

            var sample = previous.Value;
            var fromWorld = trackingFrame ? trackingFrame.TransformPoint(sample.position) : sample.position;
            float travel = (brushTip - fromWorld).magnitude;
            float dt = Time.deltaTime;
            return dt > 0f && dt <= 0.15f && travel <= MaxFrameTravel &&
                Quaternion.Angle(sample.rotation, frameRot) < 15f && travel / dt >= MinimumBrushSpeed;
        }

        // Passa il raggio e la soglia dell'Inspector ai blocchi di terra attivi.
        // Se una passata completa la pulizia di un blocco, usa il feedback di completamento.
        private BrushHitOutcome ApplyStroke(Vector3 brushTip)
        {
            var clumps = DirtClump.ActiveClumps;
            float cleanFraction = autoCleanPercent / 100f;
            var result = BrushHitOutcome.None;

            // Pulisce dall'ultimo al primo perché i blocchi rimossi escono dall'elenco.
            for (int i = clumps.Count - 1; i >= 0; i--)
            {
                if (i >= clumps.Count)
                    continue;

                var clump = clumps[i];
                if (!clump)
                    continue;

                var outcome = clump.ApplyBrushStroke(brushTip, brushRadius, cleanFraction);
                if (outcome == BrushHitOutcome.Cleared || result == BrushHitOutcome.None)
                    result = outcome;
            }

            return result;
        }

        // Durante la passata distanzia gli impulsi di vibrazione e gli sbuffi di polvere.
        // Alla rimozione dell'ultimo residuo dà subito un segnale più forte.
        private void PlayStrokeFeedback(BrushHitOutcome outcome, Vector3 brushTip)
        {
            var towardHandle = transform.position - brushTip;
            var normal = towardHandle.sqrMagnitude > .00001f ? towardHandle.normalized : Vector3.up;
            float now = Time.time;
            bool cleared = outcome == BrushHitOutcome.Cleared;
            if (cleared || now >= nextParticleAt)
            {
                EmitDust(brushTip, normal, cleared ? 14 : 4, cleared ? .72f : .45f);
                nextParticleAt = now + (cleared ? .08f : .06f);
            }

            if (cleared || now >= nextHapticAt)
            {
                if (enableHaptics && hand)
                    hand.SendHapticImpulse(cleared ? .2f : .065f, cleared ? .045f : .022f);
                nextHapticAt = now + (cleared ? .08f : .055f);
            }

            Brushed?.Invoke(brushTip, outcome);
        }

        // Crea l'emettitore alla prima passata che tocca la terra e lo riusa per le successive.
        private void EmitDust(Vector3 point, Vector3 normal, int count, float speedScale)
        {
            if (dustParticles == null)
            {
                var material = Resources.Load<Material>("Excavation/DigSoil");
                if (!material)
                    return;

                var surfaces = LayerMask.GetMask("Walkable", "Default", StratifiedDigSite.PitGeometryLayerName);
                dustParticles = new DigSoilParticles(transform, material, surfaces);
            }
            dustParticles.EmitBurst(point, normal, BrushDustColor, count, speedScale);
        }

        private Transform FindBrushTip()
        {
            var direct = transform.Find("Brush_Tip");
            if (direct)
                return direct;

            foreach (var child in GetComponentsInChildren<Transform>(true))
                if (child.name == "Brush_Tip")
                    return child;

            return null;
        }

        private void OnDrawGizmosSelected()
        {
            if (!tip)
                tip = FindBrushTip();
            if (!tip)
                return;

            Gizmos.color = new Color(0.95f, 0.78f, 0.35f, 0.85f);
            Gizmos.DrawWireSphere(tip.position, brushRadius);
        }
    }
}
