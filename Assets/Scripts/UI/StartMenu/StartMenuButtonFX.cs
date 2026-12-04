using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace FossilAR.UI.StartMenu
{
    /// <summary>
    /// Smooth hover/press scale and glow feedback for spatial uGUI pill buttons interacted with via XRI rays or mouse.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartMenuButtonFX : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField] private float hoverScale = 1.055f;
        [SerializeField] private float pressScale = 0.965f;
        [SerializeField] private float responseSpeed = 14f;
        [SerializeField] private Graphic glowGraphic;
        [SerializeField, Range(0f, 1f)] private float idleGlowAlpha = 0.55f;
        [SerializeField, Range(0f, 1f)] private float hoverGlowAlpha = 1f;
        [SerializeField] private bool useSharedUIAudio = true;
        [SerializeField] private AudioSource feedbackSource;
        [SerializeField] private AudioClip hoverClip;
        [SerializeField] private AudioClip clickClip;
        [SerializeField, Range(0f, 1f)] private float hoverVolume = 0.22f;
        [SerializeField, Range(0f, 1f)] private float clickVolume = 0.45f;

        private Vector3 baseScale = Vector3.one;
        private bool isHovered;
        private bool isPressed;
        private float currentScaleFactor = 1f;
        private float currentGlowAlpha;
        private Selectable selectable;

        public void Configure(Graphic glow, float idleAlpha, float activeAlpha, float hover = 1.055f)
        {
            glowGraphic = glow;
            idleGlowAlpha = idleAlpha;
            hoverGlowAlpha = activeAlpha;
            hoverScale = hover;
        }

        public void ConfigureAudio(AudioSource source, AudioClip onHover, AudioClip onClick)
        {
            feedbackSource = source;
            hoverClip = onHover;
            clickClip = onClick;
        }

        private void Awake()
        {
            baseScale = transform.localScale;
            selectable = GetComponent<Selectable>();
            currentGlowAlpha = idleGlowAlpha;
            ApplyGlow(currentGlowAlpha);
        }

        private void OnDisable()
        {
            isHovered = false;
            isPressed = false;
            currentScaleFactor = 1f;
            transform.localScale = baseScale;
            ApplyGlow(idleGlowAlpha);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (selectable && !selectable.interactable) return;
            isHovered = true;
            if (useSharedUIAudio)
                MuseumUIAudio.PlayHover();
            else
                PlayOneShot(hoverClip, hoverVolume, 1.15f);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isHovered = false;
            isPressed = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (selectable && !selectable.interactable) return;
            isPressed = true;
            if (useSharedUIAudio)
                MuseumUIAudio.PlayConfirm();
            else
                PlayOneShot(clickClip, clickVolume, 1.0f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            isPressed = false;
        }

        private void Update()
        {
            float targetScale = isPressed ? pressScale : (isHovered ? hoverScale : 1f);
            float step = 1f - Mathf.Exp(-responseSpeed * Time.unscaledDeltaTime);
            currentScaleFactor = Mathf.Lerp(currentScaleFactor, targetScale, step);
            transform.localScale = baseScale * currentScaleFactor;

            if (glowGraphic)
            {
                float targetAlpha = isHovered || isPressed ? hoverGlowAlpha : idleGlowAlpha;
                currentGlowAlpha = Mathf.Lerp(currentGlowAlpha, targetAlpha, step);
                ApplyGlow(currentGlowAlpha);
            }
        }

        private void ApplyGlow(float alpha)
        {
            if (!glowGraphic) return;
            var c = glowGraphic.color;
            c.a = alpha;
            glowGraphic.color = c;
        }

        private void PlayOneShot(AudioClip clip, float volume, float pitch)
        {
            if (!feedbackSource || !clip) return;
            feedbackSource.pitch = pitch;
            feedbackSource.PlayOneShot(clip, volume);
        }
    }
}
