using System;
using UnityEngine;
using UnityEngine.Events;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class TriceratopsAssemblyStation : MonoBehaviour
    {
        [Serializable] public sealed class AssemblyProgressEvent:UnityEvent<int,int>{}
        public event Action<Vector3, int, int> PieceSnapped;
        [SerializeField] TriceratopsAssemblySocket[] sockets=Array.Empty<TriceratopsAssemblySocket>();
        [SerializeField] TriceratopsRewardSequence reward;
        [SerializeField,Min(0)] float rewardDelay=.75f;
        [SerializeField] AssemblyProgressEvent onPiecePlaced=new AssemblyProgressEvent();
        [SerializeField] UnityEvent onAssemblyCompleted=new UnityEvent();
        bool initialized,completionRaised,rewardStarted;
        float rewardAt;
        public int PlacedCount {get;private set;}
        public int TotalCount=>sockets.Length;
        public bool IsComplete=>completionRaised;
        public TriceratopsAssemblySocket[] Sockets=>sockets;
        public TriceratopsRewardSequence Reward=>reward;
        public AssemblyProgressEvent PiecePlaced=>onPiecePlaced;
        public UnityEvent Completed=>onAssemblyCompleted;

        void Awake()=>Initialize();

        void OnEnable()
        {
            Initialize();
            if (!initialized || rewardStarted) return;
            foreach (var socket in sockets)
                socket.ShowGuide(true);
        }

        public void Initialize()
        {
            if(initialized)return;
            if(sockets.Length!=8){Debug.LogError("Triceratops: servono otto posizioni configurate.",this);enabled=false;return;}
            var ids=new bool[8];
            foreach(var socket in sockets)
            {
                if(socket==null || socket.Anchor==null || socket.AssembledModel==null || ids[(int)socket.PartId])
                {Debug.LogError("Triceratops: ancore mancanti o identità duplicate.",this);enabled=false;return;}
                ids[(int)socket.PartId]=true;
            }
            initialized=true;
            foreach(var socket in sockets)socket.Initialize();
            reward?.Prepare();
        }
        void LateUpdate()
        {
            Initialize();if(!initialized)return;
            float now=Time.time;
            var pieces=FossilAssemblyPiece.ActivePieces;
            // CommitPlacement removes its piece from the active registry. Iterate
            // backwards so a successful placement cannot skip another hand's piece.
            for(int i=pieces.Count-1;i>=0;i--)
            {
                if(i>=pieces.Count)continue;
                var piece=pieces[i];if(piece==null)continue;
                TryPlace(piece,now);
            }
            TickReward(now);
        }
        public bool TryPlace(FossilAssemblyPiece piece,float now)
        {
            Initialize();if(!initialized || completionRaised)return false;
            foreach(var socket in sockets)
            {
                if(!socket.TryPlace(piece,now))continue;
                PlacedCount++;
                PieceSnapped?.Invoke(socket.Anchor.position, PlacedCount, sockets.Length);
                onPiecePlaced.Invoke(PlacedCount,sockets.Length);
                Debug.Log("Triceratops: "+socket.PartId+" montato — "+PlacedCount+"/"+sockets.Length,this);
                if(PlacedCount==sockets.Length)
                {
                    completionRaised=true;rewardAt=now+rewardDelay;onAssemblyCompleted.Invoke();
                    Debug.Log("TRICERATOPS_ASSEMBLED: otto fossili completati.",this);
                }
                return true;
            }
            return false;
        }
        public void TickReward(float now)
        {
            if(!completionRaised || rewardStarted || now<rewardAt || reward==null)return;
            // Keep the assembled skeleton if animation cannot start.
            if(!reward.Begin())return;
            rewardStarted=true;foreach(var socket in sockets)socket.HideForReward();
        }
        void OnDisable()
        {if(initialized && !rewardStarted)foreach(var socket in sockets)if(socket!=null)socket.ShowGuide(false);}
    }
}
