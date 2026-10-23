using UnityEngine;
using UnityEngine.Events;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class TriceratopsRewardSequence:MonoBehaviour
    {
        [SerializeField] GameObject animatedModel;
        [SerializeField] Animator animator;
        [Tooltip("Facoltativo: l'animazione non include una registrazione audio del ruggito.")]
        [SerializeField] AudioClip roarSound;
        [SerializeField] AudioSource audioSource;
        [SerializeField] UnityEvent onRoarStarted=new UnityEvent();
        [SerializeField] UnityEvent onRewardFinished=new UnityEvent();
        static readonly int Rise=Animator.StringToHash("Base Layer.RiseUp"), Roar=Animator.StringToHash("Base Layer.Roar");
        bool began,roarStarted,finished,invalidReported;
        public GameObject AnimatedModel=>animatedModel;
        public Animator Animator=>animator;
        public bool HasStarted=>began;

        public void Prepare()
        {if(!began && animatedModel!=null)animatedModel.SetActive(false);}
        public bool Begin()
        {
            if(began)return true;
            if(animatedModel==null || animator==null || animator.runtimeAnimatorController==null)
            {
                if(!invalidReported){Debug.LogError("Triceratops: manca il modello animato o il controller del premio.",this);invalidReported=true;}
                return false;
            }
            began=true;animatedModel.SetActive(true);animator.enabled=true;animator.applyRootMotion=false;
            animator.speed=1;animator.Rebind();animator.Play(Rise,0,0);animator.Update(0);
            Debug.Log("Triceratops: premio RiseUp → Roar.",this);return true;
        }
        void Update()=>EvaluateSequence();
        public void EvaluateSequence()
        {
            if(!began || finished || animator==null || !animator.isActiveAndEnabled)return;
            var state=animator.GetCurrentAnimatorStateInfo(0);
            if(state.fullPathHash!=Roar)return;
            if(!roarStarted)
            {
                roarStarted=true;
                if(audioSource!=null && roarSound!=null)audioSource.PlayOneShot(roarSound);
                onRoarStarted.Invoke();
            }
            if(state.normalizedTime<1)return;
            // Hold the final standing pose even if the original imported clip loops.
            animator.Play(Roar,0,.99999f);animator.Update(0);animator.speed=0;finished=true;
            onRewardFinished.Invoke();
        }
    }
}
