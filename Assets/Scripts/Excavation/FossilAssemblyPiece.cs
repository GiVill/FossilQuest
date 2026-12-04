using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    public enum FossilPartId { Head, Torso, Pelvis, Tail, Foreleg_L, Foreleg_R, Hindleg_L, Hindleg_R }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody),typeof(XRGrabInteractable))]
    public sealed class FossilAssemblyPiece : MonoBehaviour, IFossilAnalysisTarget
    {
        [SerializeField] FossilPartId partId;
        [SerializeField] FossilAnalysisProfile analysisProfile;
        [Tooltip("Pivot del Piece_* importato, non il punto di presa della mano.")]
        [SerializeField] Transform assemblyPivot;
        static readonly List<FossilAssemblyPiece> activePieces=new List<FossilAssemblyPiece>();
        XRGrabInteractable grab;
        Rigidbody body;
        bool listeners, held, hasBeenHeld, pendingRelease, analysisHeld;
        float releasedAt;
        public FossilPartId PartId=>partId;
        public XRGrabInteractable Grab=>grab;
        public bool IsAvailableForAnalysis=>this && isActiveAndEnabled && !IsPlaced && grab && grab.isActiveAndEnabled;
        public string AnalysisDisplayName=>GetDisplayName(partId);
        public FossilAnalysisProfile AnalysisProfile=>analysisProfile;
        public Transform AssemblyPivot=>assemblyPivot;
        public bool IsPlaced {get;private set;}
        [System.NonSerialized] FossilDialogueSession dialogue;
        public FossilDialogueSession Dialogue => dialogue ??= new FossilDialogueSession();
        public bool IsAnalyzed => Dialogue.HasIntroduction;
        public string AnalysisSummary => Dialogue.Introduction;
        public bool IsHeld=>analysisHeld || held || (grab!=null && grab.isSelected);
        public void SetAnalysisHeld(bool value)
        {
            if(analysisHeld==value)return;
            analysisHeld=value;pendingRelease=false;
        }
        internal static List<FossilAssemblyPiece> ActivePieces=>activePieces;

        internal static string GetDisplayName(FossilPartId part) => part switch
        {
            FossilPartId.Head => "Cranio", FossilPartId.Torso => "Torace",
            FossilPartId.Pelvis => "Bacino", FossilPartId.Tail => "Coda",
            FossilPartId.Foreleg_L => "Zampa anteriore sinistra", FossilPartId.Foreleg_R => "Zampa anteriore destra",
            FossilPartId.Hindleg_L => "Zampa posteriore sinistra", FossilPartId.Hindleg_R => "Zampa posteriore destra",
            _ => "Reperto"
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearRegistry()=>activePieces.Clear();
        void Awake()=>Initialize();
        void OnEnable()
        { Initialize(); if(!activePieces.Contains(this)) activePieces.Add(this); }
        void OnDisable()
        {
            activePieces.Remove(this); held=false;pendingRelease=false;
            if(grab!=null && listeners)
            {grab.selectEntered.RemoveListener(Selected);grab.selectExited.RemoveListener(Released);listeners=false;}
        }
        public void Initialize()
        {
            if(grab==null)grab=GetComponent<XRGrabInteractable>();
            if(body==null)body=GetComponent<Rigidbody>();
            if(grab!=null && !listeners)
            {grab.selectEntered.AddListener(Selected);grab.selectExited.AddListener(Released);listeners=true;}
        }
        void Selected(SelectEnterEventArgs args)
        {held=true;hasBeenHeld=true;pendingRelease=false;}
        void Released(SelectExitEventArgs args)
        {
            held=false;
            if(args!=null && args.isCanceled) {pendingRelease=false;return;}
            releasedAt=Time.time;pendingRelease=hasBeenHeld;
        }
        public bool CanDock(float now)
        {
            Initialize();
            // Wait for XRI's detach/throw update, and never attract an old dropped
            // fossil that later rolls past the base or is still emerging underground.
            return !IsPlaced && isActiveAndEnabled && assemblyPivot!=null && grab!=null && grab.enabled &&
                   !IsHeld && hasBeenHeld && pendingRelease && now>=releasedAt+.08f && now<=releasedAt+.8f;
        }
        public void CommitPlacement(Transform owner)
        {
            if(IsPlaced)return;
            IsPlaced=true;pendingRelease=false;
            // The canonical Piece_* already has the exact exported assembly pose.
            // Consume this loose copy; the socket displays that canonical geometry.
            // This also removes the expensive compound collision after placement.
            foreach(var collider in GetComponentsInChildren<Collider>(true))collider.enabled=false;
            if(body!=null)
            {
                if(!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
                body.useGravity=false;body.detectCollisions=false;body.isKinematic=true;
            }
            if(grab!=null)grab.enabled=false;
            transform.SetParent(owner,true);
            gameObject.SetActive(false);
        }
    }
}
