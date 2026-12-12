using System;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent, RequireComponent(typeof(XRGrabInteractable))]
    public sealed class ShovelTool : MonoBehaviour
    {
        public event Action<Vector3, int> Scooped;
        public event Action<Vector3, int> Dumped;
        public event Action FullBladeBlocked;

        public bool IsLoaded => loadedLayer >= 0;

        [Header("Riferimenti")]
        [SerializeField] private StratifiedDigSite digSite;
        [SerializeField] private Transform tip;
        [SerializeField] private bool toggleEquip = true;

        [Header("Scavo")]
        [Tooltip("Percentuale dell'altezza della zolla che la punta deve penetrare.")]
        [SerializeField, Range(1f, 50f)] private float penetrationPercent = 10f;

        private const float EquipSettleTime = .22f;
        private const float MinimumLoadedTime = .16f;
        private const float DumpAngle = 58f;
        private const float MinimumTiltFromLoading = 22f;
        private const float FullBladeReminderDelay = .45f;
        private const float FullBladeReminderCooldown = .85f;

        private XRGrabInteractable grab;
        private XRBaseInputInteractor hand;
        private ToolEquipToggleSession equipSession;
        private ShovelSoilEffects soilEffects;
        private Transform rig;
        private Vector3 previousLocalTip;
        private Quaternion previousRigRotation;
        private Vector3 bladeUpAtLoading;
        private float canDigAt;
        private float loadedAt;
        private float lastFullReminderAt;
        private bool hasPrevious;
        private int loadedLayer = -1;

        private Vector3 BladeUp => soilEffects ? soilEffects.BladeUp : transform.up;

        private void Reset()
        {
            tip = transform.Find("Shovel_Tip");
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            ExcavationDropRecovery.IgnoreGrabbableCollisions(gameObject);
            if (TryGetComponent<Rigidbody>(out var body))
                ExcavationDropRecovery.Protect(body, grab);
            soilEffects = GetComponent<ShovelSoilEffects>();
            if (!soilEffects && transform.Find(ShovelSoilEffects.LoadAnchorName))
                soilEffects = gameObject.AddComponent<ShovelSoilEffects>();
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
            grab.selectEntered.RemoveListener(OnSelected);
            grab.selectExited.RemoveListener(OnReleased);
            StopHolding();
        }

        private void OnSelected(SelectEnterEventArgs args)
        {
            if (!hand && args.interactorObject is XRBaseInputInteractor input)
                BeginHolding(input);
        }

        private void BeginHolding(XRBaseInputInteractor input)
        {
            hand = input;
            var origin = input.GetComponentInParent<XROrigin>();
            rig = origin ? origin.transform : null;
            if (toggleEquip)
                equipSession = ToolEquipToggleSession.Acquire(input, grab);
            // Aspetta che la pala si assesti nella mano prima di leggere il gesto.
            canDigAt = Time.time + EquipSettleTime;
            lastFullReminderAt = float.NegativeInfinity;
            hasPrevious = false;
        }

        private void OnReleased(SelectExitEventArgs args)
        {
            if (!ReferenceEquals(args.interactorObject, hand))
                return;

            if (!args.isCanceled && IsLoaded && tip)
                DumpLoad();

            StopHolding();
        }

        private void StopHolding()
        {
            if (equipSession)
                equipSession.Release(grab);
            equipSession = null;
            hand = null;
            rig = null;
            hasPrevious = false;
            ClearLoad();
        }

        // A pala vuota cerca una zolla sotto la punta e scava appena raggiunge la profondità richiesta.
        // A pala carica controlla lo scarico, così il giocatore deve svuotarla prima di scavare ancora.
        private void LateUpdate()
        {
            if (!hand || !hand.isActiveAndEnabled || !grab.isSelected || !tip ||
                Time.time < canDigAt)
            {
                hasPrevious = false;
                return;
            }

            if (IsLoaded)
            {
                UpdateLoadedBlade();
                return;
            }

            // Il sito cambia la zolla. La pala si riempie solo se lo scavo riesce.
            if (TipMovedDown() && digSite &&
                digSite.TryFindDiggableClod(tip.position, penetrationPercent, out var hit) &&
                digSite.TryScoop(hit.collider, out int layer))
            {
                FillBlade(layer, hit);
            }
        }

        // Confronta la punta con la sua posizione nel frame precedente rispetto al rig.
        // Serve a distinguere l'affondo fatto con la mano dal movimento prodotto dallo stick.
        private bool TipMovedDown()
        {
            var position = tip.position;
            var previousWorld = rig ? rig.TransformPoint(previousLocalTip) : previousLocalTip;
            var rigRotation = rig ? rig.rotation : Quaternion.identity;
            var motion = position - previousWorld;
            float deltaTime = Time.deltaTime;
            // Scarta i salti di posizione e le rotazioni brusche del rig.
            bool valid = hasPrevious && deltaTime > 0f && deltaTime <= .15f &&
                motion.sqrMagnitude <= .25f && Quaternion.Angle(previousRigRotation, rigRotation) < 15f;

            previousLocalTip = rig ? rig.InverseTransformPoint(position) : position;
            previousRigRotation = rigRotation;
            hasPrevious = true;
            return valid && motion.y < 0f;
        }

        // Memorizza lo strato raccolto e l'orientamento della lama, usato poi per riconoscere lo scarico.
        // Mostra la terra sulla pala e segnala lo scavo riuscito a suoni e suggerimenti.
        private void FillBlade(int layer, RaycastHit hit)
        {
            loadedLayer = layer;
            loadedAt = Time.time;
            bladeUpAtLoading = BladeUp;
            hasPrevious = false;

            hand.SendHapticImpulse(.22f, .045f);
            if (soilEffects)
            {
                soilEffects.ShowLoad(layer);
                soilEffects.EmitSoilBurst(layer, hit.point, hit.normal, 12, 1.05f);
            }

            Scooped?.Invoke(hit.point, layer);
        }

        // Svuota la pala quando il giocatore la inclina rispetto alla posizione di carico.
        // Se prova invece a scavare con la lama piena, invia un breve avviso.
        private void UpdateLoadedBlade()
        {
            float now = Time.time;
            var bladeUp = BladeUp;
            if (now - loadedAt >= MinimumLoadedTime &&
                Vector3.Angle(Vector3.up, bladeUp) >= DumpAngle &&
                Vector3.Angle(bladeUpAtLoading, bladeUp) >= MinimumTiltFromLoading)
            {
                hand.SendHapticImpulse(.09f, .025f);
                DumpLoad();
                return;
            }

            if (now - loadedAt < FullBladeReminderDelay ||
                now - lastFullReminderAt < FullBladeReminderCooldown ||
                !digSite || !digSite.TryFindDiggableClod(tip.position, penetrationPercent, out _))
                return;

            lastFullReminderAt = now;
            hand.SendHapticImpulse(.05f, .02f);
            FullBladeBlocked?.Invoke();
        }

        // Scarica la terra dalla lama, libera la pala per il prossimo scavo e notifica lo scarico.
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

            Gizmos.color = new Color(.25f, .9f, .45f, .9f);
            Gizmos.DrawWireSphere(tip.position, .016f);
        }
    }
}
