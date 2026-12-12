using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Shared
{
    public enum ContextualHintTone
    {
        Accent,     // Terracotta badge + warm sand border (new actions, e.g. (A) Analizza)
        Positive,   // Olive StatusOk badge + ok border (analysed / ready to mount)
        Neutral,    // Sand badge with dark ink + sand border (routine Grip / guidance)
        Warn,       // Warm amber badge + subtle amber border (discreet wrong-case hint)
        Alert       // Terracotta badge + terracotta border (blockers & alerts)
    }

    /// <summary>
    /// Shared visual tokens, canonical 0.001 World Space Canvas scale (1 px = 1 mm),
    /// procedural 9-sliced rounded sprites, and TMP SDF helpers for all contextual VR hints.
    /// </summary>
    public static class HintVisuals
    {
        public const int IgnoreRaycastLayer = 2;
        public const float PixelsPerMeter = 1000f;      // 1 Canvas unit = 1 mm
        public const float BaseScale = 1f / PixelsPerMeter;
        public const float MinEyeDistance = 0.45f;
        public const float FadeDuration = 0.15f;
        public const float FollowSharpness = 14f;
        public const float ScaleFrom = 0.94f;

        // Shared single-row pill layout metrics (mm at 0.001 scale)
        public const float PillHeightMm = 64f;
        public const float BorderThicknessMm = 2.5f;
        public const float BadgeHeightMm = 42f;
        public const float PillPadLeftMm = 12f;
        public const float PillPadRightMm = 22f;
        public const float BadgeTextGapMm = 14f;
        public const float PrimaryLabelFontSize = 22f;
        public const float SingleCharBadgeFontSize = 21f;
        public const float MultiCharBadgeFontSize = 18f;

        // Official Museum / HUD palette
        public static readonly Color BgFill = new Color(0.090f, 0.071f, 0.063f, 0.94f);           // #171210
        public static readonly Color BorderSand = new Color(0.878f, 0.745f, 0.592f, 0.52f);       // #E0BE97
        public static readonly Color BorderTerracotta = new Color(0.792f, 0.518f, 0.380f, 0.80f); // #CA8461
        public static readonly Color BorderOk = new Color(0.557f, 0.600f, 0.275f, 0.68f);         // #8E9946
        public static readonly Color BorderWarn = new Color(0.840f, 0.640f, 0.340f, 0.68f);       // Warm amber
        public static readonly Color AccentSand = new Color(0.878f, 0.745f, 0.592f, 1.00f);       // #E0BE97
        public static readonly Color AccentTerracotta = new Color(0.792f, 0.518f, 0.380f, 1.00f); // #CA8461
        public static readonly Color StatusOk = new Color(0.557f, 0.600f, 0.275f, 1.00f);         // #8E9946
        public static readonly Color StatusWarn = new Color(0.840f, 0.640f, 0.340f, 1.00f);
        public static readonly Color InkPrimary = new Color(0.961f, 0.925f, 0.878f, 1.00f);       // #F5ECE0
        public static readonly Color InkMuted = new Color(0.725f, 0.651f, 0.580f, 1.00f);         // #B9A694
        public static readonly Color BadgeInk = new Color(1.000f, 0.969f, 0.922f, 1.00f);         // #FFF7EB
        public static readonly Color BadgeDarkInk = new Color(0.090f, 0.071f, 0.063f, 1.00f);     // #171210

        private static Sprite cachedCardSprite;
        private static Sprite cachedPillSprite;
        private static Sprite cachedCircleSprite;
        private static TMP_FontAsset cachedFont;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            cachedCardSprite = null;
            cachedPillSprite = null;
            cachedCircleSprite = null;
            cachedFont = null;
        }

        public static TMP_FontAsset DefaultFont
        {
            get
            {
                if (!cachedFont)
                    cachedFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
                return cachedFont;
            }
        }

        public static Sprite CardSprite
        {
            get
            {
                if (!cachedCardSprite)
                    cachedCardSprite = CreateRoundedSprite(128, 128, 22f, new Vector4(26f, 26f, 26f, 26f), "HintCard_Runtime");
                return cachedCardSprite;
            }
        }

        public static Sprite PillSprite
        {
            get
            {
                if (!cachedPillSprite)
                    cachedPillSprite = CreateRoundedSprite(128, 64, 31f, new Vector4(32f, 0f, 32f, 0f), "HintPill_Runtime");
                return cachedPillSprite;
            }
        }

        public static Sprite CircleSprite
        {
            get
            {
                if (!cachedCircleSprite)
                    cachedCircleSprite = CreateRoundedSprite(64, 64, 31f, Vector4.zero, "HintCircle_Runtime");
                return cachedCircleSprite;
            }
        }

        public static void ResolveToneColors(
            ContextualHintTone tone,
            out Color borderColor,
            out Color badgeFillColor,
            out Color badgeInkColor,
            out Color textColor)
        {
            switch (tone)
            {
                case ContextualHintTone.Positive:
                    borderColor = BorderOk;
                    badgeFillColor = StatusOk;
                    badgeInkColor = BadgeInk;
                    textColor = InkPrimary;
                    break;
                case ContextualHintTone.Neutral:
                    borderColor = BorderSand;
                    badgeFillColor = AccentSand;
                    badgeInkColor = BadgeDarkInk;
                    textColor = InkPrimary;
                    break;
                case ContextualHintTone.Warn:
                    borderColor = BorderWarn;
                    badgeFillColor = StatusWarn;
                    badgeInkColor = BadgeDarkInk;
                    textColor = InkPrimary;
                    break;
                case ContextualHintTone.Alert:
                    borderColor = BorderTerracotta;
                    badgeFillColor = AccentTerracotta;
                    badgeInkColor = BadgeInk;
                    textColor = InkPrimary;
                    break;
                case ContextualHintTone.Accent:
                default:
                    borderColor = BorderSand;
                    badgeFillColor = AccentTerracotta;
                    badgeInkColor = BadgeInk;
                    textColor = InkPrimary;
                    break;
            }
        }

        public static float ComputeBadgeWidthMm(string badgeText)
        {
            if (string.IsNullOrEmpty(badgeText))
                return 0f;

            int len = badgeText.Length;
            if (len <= 1) return BadgeHeightMm;
            if (len == 2) return 54f;
            if (len == 3) return 66f;
            return 78f;
        }

        public static float ComputeBadgeFontSize(string badgeText)
        {
            if (string.IsNullOrEmpty(badgeText) || badgeText.Length <= 1)
                return SingleCharBadgeFontSize;
            return MultiCharBadgeFontSize;
        }

        public static GameObject CreateCanvasRoot(string name, Vector2 sizeMm, int sortingOrder)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup))
            {
                layer = IgnoreRaycastLayer
            };

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = sortingOrder;
            canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 10f;

            var group = go.GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = sizeMm;
            go.transform.localScale = Vector3.one * BaseScale;
            return go;
        }

        public static Image CreateImage(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)) { layer = IgnoreRaycastLayer };
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.type = sprite ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static TextMeshProUGUI CreateLabel(
            string name,
            Transform parent,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment,
            TMP_FontAsset fontOverride = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)) { layer = IgnoreRaycastLayer };
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            var font = fontOverride ? fontOverride : DefaultFont;
            if (font)
                tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.enableAutoSizing = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.extraPadding = true;
            tmp.raycastTarget = false;
            tmp.richText = false;
            return tmp;
        }

        public static void Stretch(RectTransform rect, float padding)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.one * padding;
            rect.offsetMax = Vector2.one * -padding;
        }

        public static void ComputeFacingPose(
            Vector3 desiredWorldPos,
            Transform eye,
            float minDistance,
            out Vector3 clampedPos,
            out Quaternion rotation)
        {
            float safeMin = Mathf.Max(MinEyeDistance, minDistance);
            Vector3 delta = desiredWorldPos - eye.position;
            float dist = delta.magnitude;
            clampedPos = dist < safeMin
                ? eye.position + (dist > 0.001f ? delta / dist : eye.forward) * safeMin
                : desiredWorldPos;

            Vector3 look = clampedPos - eye.position;
            rotation = look.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(look.normalized, Vector3.up)
                : Quaternion.LookRotation(eye.forward, Vector3.up);
        }

        public static float AngularSeparationDegrees(Transform eye, Vector3 posA, Vector3 posB)
        {
            if (!eye) return 180f;
            Vector3 dirA = posA - eye.position;
            Vector3 dirB = posB - eye.position;
            if (dirA.sqrMagnitude < 0.0001f || dirB.sqrMagnitude < 0.0001f)
                return 0f;
            return Vector3.Angle(dirA, dirB);
        }

        public static Transform ResolveEye(ref Transform cached, Transform hintSource = null)
        {
            if (cached && cached.gameObject.activeInHierarchy)
                return cached;

            if (hintSource)
            {
                var origin = hintSource.GetComponentInParent<XROrigin>();
                if (origin && origin.Camera)
                {
                    cached = origin.Camera.transform;
                    return cached;
                }
            }

            if (Camera.main)
            {
                cached = Camera.main.transform;
                return cached;
            }

            var anyOrigin = Object.FindFirstObjectByType<XROrigin>(FindObjectsInactive.Include);
            if (anyOrigin && anyOrigin.Camera)
                cached = anyOrigin.Camera.transform;

            return cached;
        }

        private static Sprite CreateRoundedSprite(int width, int height, float radius, Vector4 border, string textureName)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = textureName,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[width * height];
            float halfW = (width - 1) * 0.5f;
            float halfH = (height - 1) * 0.5f;
            float innerW = Mathf.Max(0f, halfW - radius);
            float innerH = Mathf.Max(0f, halfH - radius);

            for (int y = 0; y < height; y++)
            {
                float dy = Mathf.Max(0f, Mathf.Abs(y - halfH) - innerH);
                for (int x = 0; x < width; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - halfW) - innerW);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - dist) * 255f);
                    pixels[y * width + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            var sprite = Sprite.Create(tex, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0u,
                SpriteMeshType.FullRect, border);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
