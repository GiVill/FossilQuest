using System.Collections.Generic;
using FossilAR.Analysis;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Triceratops
{
    public enum FossilPartId
    {
        Head,
        Torso,
        Pelvis,
        Tail,
        Foreleg_L,
        Foreleg_R,
        Hindleg_L,
        Hindleg_R
    }

    /// <summary>
    /// Singolo pezzo osseo del Triceratopo (8 in totale). Gestisce la presa XR centrata,
    /// la disponibilità per l'analisi IA (solo quando è pulito) e la breve finestra di rilascio
    /// entro cui TriceratopsStation può agganciarlo al suo TriceratopsSocket.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class FossilAssemblyPiece : MonoBehaviour, IFossilAnalysisTarget
    {
        private const float ReleaseSettleTime = .08f; // Attesa minima dopo il rilascio XR prima di valutare l'aggancio.
        private const float ReleaseWindow = .8f;      // Durata massima dopo il rilascio entro cui il pezzo può agganciarsi.
        private static readonly List<FossilAssemblyPiece> activePieces = new(); // Elenco dei pezzi attivi controllati dalla stazione.

        [SerializeField] private FossilPartId partId;
        [SerializeField] private FossilAnalysisProfile analysisProfile;
        [Tooltip("Pivot del reperto importato, usato per misurare la distanza dall'alloggiamento.")]
        [SerializeField] private Transform assemblyPivot;

        private XRGrabInteractable grab;
        private Rigidbody body;
        private CleanableFossil cleanable;            // Se presente, impedisce analisi e montaggio finché resta sporco.
        private FossilDialogueHistory dialogue;       // Storico chat IA dedicato a questo singolo pezzo.
        private bool hasBeenHeld;                     // Evita agganci automatici all'avvio prima che il giocatore lo tocchi.
        private bool pendingRelease;                  // True dopo un rilascio valido da parte del giocatore.
        private bool analysisHeld;                    // True mentre il pezzo è custodito dal pannello Analisi.
        private float releasedAt;                     // Istante dell'ultimo rilascio XR.

        internal static IReadOnlyList<FossilAssemblyPiece> ActivePieces => activePieces;
        public FossilPartId PartId => partId;
        public XRGrabInteractable Grab => grab;
        public CleanableFossil Cleanable => cleanable;
        public bool IsClean => cleanable == null || cleanable.IsClean;
        public bool IsAvailableForAnalysis => this && isActiveAndEnabled && !IsPlaced && IsClean && grab && grab.isActiveAndEnabled;
        public string AnalysisPrompt => analysisProfile ? analysisProfile.prompt : null;
        public FossilAnalysisProfile AnalysisProfile => analysisProfile;
        public Transform AssemblyPivot => assemblyPivot;
        public bool IsPlaced { get; private set; }
        public FossilDialogueHistory Dialogue => dialogue ??= new FossilDialogueHistory();

        // Durante l'analisi il pannello può custodire il pezzo anche senza una selezione XR attiva.
        public void SetAnalysisHeld(bool value)
        {
            if (analysisHeld == value)
                return;
            analysisHeld = value;
            pendingRelease = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearRegistry() => activePieces.Clear();

        // Salva i componenti del pezzo e configura il punto di presa una volta.
        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            body = GetComponent<Rigidbody>();
            cleanable = GetComponent<CleanableFossil>();
            FossilGrabCenterAttach.Configure(grab, analysisProfile);
        }

        // La stazione cerca solo fra i pezzi attivi. Gli eventi XR seguono lo stesso ciclo di vita.
        private void OnEnable()
        {
            activePieces.Add(this);
            if (!grab)
                return;
            grab.selectEntered.AddListener(OnSelected);
            grab.selectExited.AddListener(OnReleased);
        }

        private void OnDisable()
        {
            activePieces.Remove(this);
            pendingRelease = false;
            if (!grab)
                return;
            grab.selectEntered.RemoveListener(OnSelected);
            grab.selectExited.RemoveListener(OnReleased);
        }

        private void OnSelected(SelectEnterEventArgs args)
        {
            hasBeenHeld = true;
            pendingRelease = false;
        }

        // Solo un rilascio effettivo dopo una presa apre la finestra di aggancio.
        private void OnReleased(SelectExitEventArgs args)
        {
            pendingRelease = hasBeenHeld && (args == null || !args.isCanceled);
            releasedAt = Time.time;
        }

        // Lascia a XR il tempo di staccare il pezzo e scarta i reperti caduti da troppo tempo.
        internal bool CanDock(float now)
        {
            if (!pendingRelease || IsPlaced || !isActiveAndEnabled || !IsClean ||
                !grab || !grab.enabled || grab.isSelected || analysisHeld)
                return false;

            return now >= releasedAt + ReleaseSettleTime && now <= releasedAt + ReleaseWindow;
        }

        // Disattiva la copia fisica. Il socket mostra il modello già allineato allo scheletro.
        internal void CommitPlacement(Transform owner)
        {
            if (IsPlaced)
                return;
            IsPlaced = true;
            pendingRelease = false;
            foreach (var collider in GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.useGravity = false;
                body.detectCollisions = false;
                body.isKinematic = true;
            }

            if (grab != null)
                grab.enabled = false;
            transform.SetParent(owner, true);
            gameObject.SetActive(false);
        }
    }
}
