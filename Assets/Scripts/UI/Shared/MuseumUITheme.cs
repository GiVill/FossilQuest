using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI
{
    /// <summary>
    /// Shared visual tokens for Fossil Quest in-museum uGUI interfaces (Settings wall, Analysis panel, HUD hints).
    /// Values follow Docs/Gameplay/UIStyleGuide.md.
    /// </summary>
    [CreateAssetMenu(menuName = "FossilAR/Museum UI Theme", fileName = "MuseumUITheme")]
    public sealed class MuseumUITheme : ScriptableObject
    {
        [Header("Tipografia")]
        public TMP_FontAsset font;

        [Header("Sprite 9-sliced condivisi")]
        public Sprite panelCardSprite;
        public Sprite buttonSprite;
        public Sprite pillBadgeSprite;
        public Sprite sliderBarSprite;
        public Sprite circleHandleSprite;

        [Header("Superfici calde (Museo / HUD)")]
        public Color background = new Color(0.090f, 0.071f, 0.063f, 0.98f);     // #171210
        public Color surfaceCard = new Color(0.137f, 0.106f, 0.090f, 0.98f);    // #231B17
        public Color surfaceInset = new Color(0.071f, 0.055f, 0.047f, 0.98f);   // #120E0C
        public Color borderSubtle = new Color(0.431f, 0.353f, 0.286f, 0.45f);   // #6E5A49

        [Header("Accenti e Testi")]
        public Color accentSand = new Color(0.878f, 0.745f, 0.592f, 1f);        // #E0BE97
        public Color accentTerracotta = new Color(0.792f, 0.518f, 0.380f, 1f);  // #CA8461
        public Color accentTerracottaHover = new Color(0.855f, 0.588f, 0.447f, 1f); // #DA9672
        public Color inkPrimary = new Color(0.961f, 0.925f, 0.878f, 1f);        // #F5ECE0
        public Color inkMuted = new Color(0.725f, 0.651f, 0.580f, 1f);          // #B9A694

        [Header("Pulsanti")]
        public Color buttonNormal = new Color(0.200f, 0.149f, 0.125f, 1f);      // #332620
        public Color buttonHover = new Color(0.282f, 0.212f, 0.176f, 1f);       // #48362D
        public Color buttonPressed = new Color(0.349f, 0.259f, 0.212f, 1f);     // #594236
        public Color buttonDisabled = new Color(0.110f, 0.082f, 0.071f, 0.85f); // #1C1512

        [Header("Stati semantici")]
        public Color statusOk = new Color(0.557f, 0.600f, 0.275f, 1f);          // #8E9946
        public Color statusOkBg = new Color(0.153f, 0.180f, 0.106f, 1f);        // #272E1B
        public Color statusOkText = new Color(0.784f, 0.831f, 0.486f, 1f);      // #C8D47C
        public Color statusWarn = new Color(0.840f, 0.640f, 0.340f, 1f);
        public Color statusWarnBg = new Color(0.240f, 0.185f, 0.105f, 1f);
        public Color statusError = new Color(0.722f, 0.290f, 0.224f, 1f);       // #B84A39
        public Color statusErrorBg = new Color(0.227f, 0.106f, 0.090f, 1f);     // #3A1B17

        public ColorBlock CreateQuietHeaderColors() => new ColorBlock
        {
            normalColor = new Color(0.200f, 0.149f, 0.125f, 0.46f),
            highlightedColor = new Color(0.282f, 0.212f, 0.176f, 0.88f),
            pressedColor = buttonPressed,
            selectedColor = new Color(0.200f, 0.149f, 0.125f, 0.46f),
            disabledColor = buttonDisabled,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };

        public ColorBlock CreateSecondaryColors() => new ColorBlock
        {
            normalColor = buttonNormal,
            highlightedColor = buttonHover,
            pressedColor = buttonPressed,
            selectedColor = buttonNormal,
            disabledColor = buttonDisabled,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };

        public ColorBlock CreatePrimaryColors() => new ColorBlock
        {
            normalColor = accentTerracotta,
            highlightedColor = accentTerracottaHover,
            pressedColor = new Color(0.66f, 0.40f, 0.28f, 1f),
            selectedColor = accentTerracotta,
            disabledColor = buttonDisabled,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };

        public ColorBlock CreateActiveToggleColors() => new ColorBlock
        {
            normalColor = statusOkBg,
            highlightedColor = new Color(0.21f, 0.25f, 0.14f, 1f),
            pressedColor = new Color(0.25f, 0.30f, 0.16f, 1f),
            selectedColor = statusOkBg,
            disabledColor = buttonDisabled,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };

        public ColorBlock CreateDangerColors() => new ColorBlock
        {
            normalColor = statusErrorBg,
            highlightedColor = new Color(0.36f, 0.16f, 0.13f, 1f),
            pressedColor = statusError,
            selectedColor = statusErrorBg,
            disabledColor = buttonDisabled,
            colorMultiplier = 1f,
            fadeDuration = 0.08f
        };
    }
}
