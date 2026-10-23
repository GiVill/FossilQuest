using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class TriceratopsAssemblySocket : MonoBehaviour
    {
        [SerializeField] FossilPartId partId;
        [SerializeField] Transform anchor;
        [SerializeField] Transform assembledModel;
        [SerializeField] Material guideMaterial;
        [SerializeField,Min(.05f)] float snapDistance=.35f;
        [SerializeField,Min(.05f)] float guideDistance=.8f;
        Renderer[] visuals;
        Material[][] materials;
        ShadowCastingMode[] shadows;
        bool[] receiveShadows;
        int visualState=-1;
        public FossilPartId PartId=>partId;
        public Transform Anchor=>anchor;
        public Transform AssembledModel=>assembledModel;
        public float SnapDistance=>snapDistance;
        public bool IsFilled {get;private set;}

        public void Initialize()
        {
            if(visuals!=null)return;
            visuals=assembledModel==null ? new Renderer[0] : assembledModel.GetComponentsInChildren<Renderer>(true);
            materials=new Material[visuals.Length][];shadows=new ShadowCastingMode[visuals.Length];receiveShadows=new bool[visuals.Length];
            for(int i=0;i<visuals.Length;i++)
            {materials[i]=visuals[i].sharedMaterials;shadows[i]=visuals[i].shadowCastingMode;receiveShadows[i]=visuals[i].receiveShadows;}
            SetVisualState(0);
        }
        public bool Matches(FossilAssemblyPiece piece)=>piece!=null && piece.PartId==partId;
        public bool InRange(FossilAssemblyPiece piece,float radius)
        {
            return Matches(piece) && anchor!=null && piece.AssemblyPivot!=null &&
                   (piece.AssemblyPivot.position-anchor.position).sqrMagnitude<=radius*radius;
        }
        public bool WantsGuide(FossilAssemblyPiece piece)=>!IsFilled && guideMaterial!=null && piece!=null &&
            piece.CanShowGuide && InRange(piece,guideDistance);
        public bool CanAccept(FossilAssemblyPiece piece,float now)=>!IsFilled && assembledModel!=null &&
            InRange(piece,snapDistance) && piece.CanDock(now);
        public bool TryPlace(FossilAssemblyPiece piece,float now)
        {
            Initialize();
            if(!CanAccept(piece,now))return false;
            IsFilled=true;piece.CommitPlacement(transform);SetVisualState(2);return true;
        }
        public void ShowGuide(bool show)
        {Initialize();SetVisualState(IsFilled?2:(show?1:0));}
        public void HideForReward() {Initialize();SetVisualState(0);}
        void SetVisualState(int state)
        {
            if(visualState==state)return;visualState=state;
            for(int i=0;i<visuals.Length;i++)
            {
                var renderer=visuals[i];if(renderer==null)continue;
                renderer.enabled=state!=0;
                if(state==0)continue;
                if(state==1)
                {
                    var guides=new Material[materials[i].Length];for(int j=0;j<guides.Length;j++)guides[j]=guideMaterial;
                    renderer.sharedMaterials=guides;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                }
                else {renderer.sharedMaterials=materials[i];renderer.shadowCastingMode=shadows[i];renderer.receiveShadows=receiveShadows[i];}
            }
        }
        void OnDrawGizmosSelected()
        {if(anchor!=null){Gizmos.color=Color.cyan;Gizmos.DrawWireSphere(anchor.position,snapDistance);}}
    }
}
