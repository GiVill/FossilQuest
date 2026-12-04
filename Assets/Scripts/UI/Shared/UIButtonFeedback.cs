using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FossilAR.UI
{
    /// <summary>
    /// Subtle hover/press scale and optional UI click audio feedback shared across museum World Space buttons.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIButtonFeedback : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private float hoverScale = 1.025f;
        [SerializeField] private float pressScale = 0.975f;
        [SerializeField] private float responseSpeed = 16f;
        [SerializeField] private bool useSharedUIAudio = true;
        [SerializeField] private bool useToggleSound;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip clickClip;
        [SerializeField, Range(0f, 1f)] private float clickVolume = 0.35f;

        private Vector3 baseScale = Vector3.one;
        private Selectable selectable;
        private bool hovered;
        private bool pressed;
        private float factor = 1f;

        public void ConfigureAudio(AudioSource source, AudioClip onClick, float volume = 0.35f, bool isToggle = false)
        {
            audioSource = source;
            clickClip = onClick;
            clickVolume = volume;
            useToggleSound = isToggle;
        }

        public void SetToggleStyle(bool isToggle) => useToggleSound = isToggle;

        private void Awake()
        {
            baseScale = transform.localScale;
            selectable = GetComponent<Selectable>();
        }

        private void OnDisable()
        {
            hovered = false;
            pressed = false;
            factor = 1f;
            transform.localScale = baseScale;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (selectable && !selectable.interactable) return;
            hovered = true;
            if (useSharedUIAudio)
                MuseumUIAudio.PlayHover();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            pressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (selectable && !selectable.interactable) return;
            pressed = true;
            if (useSharedUIAudio)
            {
                if (useToggleSound)
                    MuseumUIAudio.PlayToggle();
                else
                    MuseumUIAudio.PlayClick();
            }
            else if (audioSource && clickClip)
            {
                audioSource.PlayOneShot(clickClip, clickVolume);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            pressed = false;
        }

        private void Update()
        {
            float target = pressed ? pressScale : (hovered ? hoverScale : 1f);
            if (Mathf.Abs(factor - target) < 0.0005f) return;
            factor = Mathf.Lerp(factor, target, 1f - Mathf.Exp(-responseSpeed * Time.unscaledDeltaTime));
            transform.localScale = baseScale * factor;
        }
    }
}
