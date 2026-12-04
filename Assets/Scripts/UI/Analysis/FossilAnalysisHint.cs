using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Warm, rounded world-space pill HUD near the player's hand when holding an analyzable fossil.
/// Follows Docs/Gameplay/UIStyleGuide.md with circular (A) button badge, wrist smoothing, and fade transitions.
/// </summary>
public sealed class FossilAnalysisHint : IDisposable
{
    const float CanvasPixelsPerMeter = 2000f;
    const float BaseScale = 1f / CanvasPixelsPerMeter;
    const float MinEyeDistance = 0.45f;
    const float FadeDuration = 0.15f;
    const float FollowSharpness = 14f;

    static readonly Color WarmFill = new Color(0.114f, 0.086f, 0.071f, 0.95f);          // #1D1612
    static readonly Color UnanalysedBorder = new Color(0.878f, 0.745f, 0.592f, 0.48f);  // #E0BE97
    static readonly Color AnalysedBorder = new Color(0.557f, 0.600f, 0.275f, 0.62f);    // #8E9946
    static readonly Color UnanalysedBadge = new Color(0.792f, 0.518f, 0.380f, 1f);      // #CA8461
    static readonly Color AnalysedBadge = new Color(0.557f, 0.600f, 0.275f, 1f);        // #8E9946
    static readonly Color UnanalysedText = new Color(0.961f, 0.925f, 0.878f, 1f);       // #F5ECE0
    static readonly Color AnalysedText = new Color(0.878f, 0.745f, 0.592f, 1f);         // #E0BE97
    static readonly Color BadgeKeyInk = new Color(1f, 0.969f, 0.922f, 1f);              // #FFF7EB

    static Sprite cachedPillSprite;
    static Sprite cachedCircleSprite;

    readonly FossilAnalysisSettings settings;
    GameObject root;
    Image borderImage;
    Image fillImage;
    Image badgeImage;
    TextMeshProUGUI label;
    HintTicker ticker;

    public bool IsVisible => root && root.activeSelf && ticker && ticker.TargetVisible;

    public FossilAnalysisHint(FossilAnalysisSettings settings)
    {
        this.settings = settings;
        EnsureSprites();

        Vector2 sizeMeters = new Vector2(
            Mathf.Clamp(settings.hintSize.x, 0.22f, 0.36f),
            Mathf.Clamp(settings.hintSize.y, 0.052f, 0.075f));
        Vector2 canvasSize = sizeMeters * CanvasPixelsPerMeter;
        float height = canvasSize.y;

        root = new GameObject("AnalysisHint_Runtime", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        root.layer = 2;
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 50;

        var group = root.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        var rootRect = root.GetComponent<RectTransform>();
        rootRect.sizeDelta = canvasSize;
        root.transform.localScale = Vector3.one * BaseScale;

        // Outer pill border
        var borderGo = new GameObject("PillBorder", typeof(RectTransform), typeof(Image));
        borderGo.layer = 2;
        borderGo.transform.SetParent(root.transform, false);
        borderImage = borderGo.GetComponent<Image>();
        borderImage.sprite = cachedPillSprite;
        borderImage.type = Image.Type.Sliced;
        borderImage.color = UnanalysedBorder;
        borderImage.raycastTarget = false;
        Stretch(borderGo.GetComponent<RectTransform>(), 0f);

        // Inner warm surface fill
        var fillGo = new GameObject("PillFill", typeof(RectTransform), typeof(Image));
        fillGo.layer = 2;
        fillGo.transform.SetParent(borderGo.transform, false);
        fillImage = fillGo.GetComponent<Image>();
        fillImage.sprite = cachedPillSprite;
        fillImage.type = Image.Type.Sliced;
        fillImage.color = WarmFill;
        fillImage.raycastTarget = false;
        Stretch(fillGo.GetComponent<RectTransform>(), 3.5f);

        // Circular (A) button badge on the left
        float badgeDiameter = Mathf.Round(height * 0.64f);
        float leftPadding = Mathf.Round(height * 0.19f);
        var badgeGo = new GameObject("KeyBadge", typeof(RectTransform), typeof(Image));
        badgeGo.layer = 2;
        badgeGo.transform.SetParent(fillGo.transform, false);
        badgeImage = badgeGo.GetComponent<Image>();
        badgeImage.sprite = cachedCircleSprite;
        badgeImage.type = Image.Type.Simple;
        badgeImage.color = UnanalysedBadge;
        badgeImage.raycastTarget = false;
        var badgeRect = badgeGo.GetComponent<RectTransform>();
        badgeRect.anchorMin = new Vector2(0f, 0.5f);
        badgeRect.anchorMax = new Vector2(0f, 0.5f);
        badgeRect.pivot = new Vector2(0f, 0.5f);
        badgeRect.anchoredPosition = new Vector2(leftPadding, 0f);
        badgeRect.sizeDelta = new Vector2(badgeDiameter, badgeDiameter);

        var keyGo = new GameObject("KeyCap", typeof(RectTransform), typeof(TextMeshProUGUI));
        keyGo.layer = 2;
        keyGo.transform.SetParent(badgeGo.transform, false);
        Stretch(keyGo.GetComponent<RectTransform>(), 0f);
        var keyText = keyGo.GetComponent<TextMeshProUGUI>();
        keyText.font = settings.hintFont;
        keyText.text = "A";
        keyText.fontSize = Mathf.Round(badgeDiameter * 0.56f);
        keyText.fontStyle = FontStyles.Bold;
        keyText.color = BadgeKeyInk;
        keyText.alignment = TextAlignmentOptions.Center;
        keyText.enableAutoSizing = false;
        keyText.extraPadding = true;
        keyText.raycastTarget = false;
        keyText.richText = false;

        // Action label beside the (A) badge
        var textGo = new GameObject("HintLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.layer = 2;
        textGo.transform.SetParent(fillGo.transform, false);
        var textRect = textGo.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(leftPadding + badgeDiameter + 22f, 6f);
        textRect.offsetMax = new Vector2(-24f, -6f);
        label = textGo.GetComponent<TextMeshProUGUI>();
        label.font = settings.hintFont;
        label.fontSize = Mathf.Clamp(settings.hintFontSize * 1.72f, 34f, 48f);
        label.fontStyle = FontStyles.Bold;
        label.color = UnanalysedText;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.enableAutoSizing = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.extraPadding = true;
        label.raycastTarget = false;
        label.richText = false;

        ticker = root.AddComponent<HintTicker>();
        ticker.Initialize(group, BaseScale, FadeDuration, FollowSharpness);
        root.SetActive(false);
    }

    static void Stretch(RectTransform rect, float padding)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * padding;
        rect.offsetMax = Vector2.one * -padding;
    }

    public void Show(Transform hand, Transform eye, bool analysed)
    {
        if (!root) return;
        if (!hand || !eye) { Hide(); return; }

        Vector3 position = hand.position + eye.rotation * settings.hintOffset;
        Vector3 delta = position - eye.position;
        if (delta.magnitude < MinEyeDistance)
            position = eye.position + (delta.sqrMagnitude > 0.001f ? delta.normalized : eye.forward) * MinEyeDistance;
        Quaternion rotation = Quaternion.LookRotation(position - eye.position, Vector3.up);

        borderImage.color = analysed ? AnalysedBorder : UnanalysedBorder;
        badgeImage.color = analysed ? AnalysedBadge : UnanalysedBadge;
        label.color = analysed ? AnalysedText : UnanalysedText;
        label.text = FormatLabel(analysed ? settings.reviewedHint : settings.analyseHint, analysed);

        bool snap = !root.activeSelf || ticker.Alpha <= 0.01f;
        if (!root.activeSelf) root.SetActive(true);
        ticker.SetTarget(position, rotation, visible: true, snap);
    }

    public void Hide()
    {
        if (root && ticker) ticker.SetVisible(false);
    }

    public void Dispose()
    {
        if (root)
        {
            root.SetActive(false);
            UnityEngine.Object.Destroy(root);
        }
        root = null;
        ticker = null;
    }

    static string FormatLabel(string configured, bool analysed)
    {
        if (string.IsNullOrWhiteSpace(configured))
            return analysed ? "Rivedi analisi" : "Analizza reperto";
        // Avoid repeating "(A) Premi A per ..." when an older asset still holds the legacy sentence.
        if (configured.StartsWith("Premi A per ", StringComparison.OrdinalIgnoreCase))
            return analysed ? "Rivedi analisi" : "Analizza reperto";
        return configured.Trim();
    }

    static void EnsureSprites()
    {
        if (!cachedPillSprite)
            cachedPillSprite = CreateRoundedRectSprite(128, 64, 31f, new Vector4(32f, 0f, 32f, 0f));
        if (!cachedCircleSprite)
            cachedCircleSprite = CreateRoundedRectSprite(64, 64, 31f, Vector4.zero);
    }

    static Sprite CreateRoundedRectSprite(int width, int height, float radius, Vector4 border)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = border == Vector4.zero ? "FossilHintCircle_Runtime" : "FossilHintPill_Runtime",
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
                float alpha = Mathf.Clamp01(0.5f - dist);
                byte a = (byte)Mathf.RoundToInt(alpha * 255f);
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

    sealed class HintTicker : MonoBehaviour
    {
        CanvasGroup group;
        float baseScale;
        float fadeSpeed;
        float followSharpness;
        Vector3 targetPos;
        Quaternion targetRot;
        bool hasTarget;

        public bool TargetVisible { get; private set; }
        public float Alpha { get; private set; }

        public void Initialize(CanvasGroup canvasGroup, float scale, float fadeDuration, float sharpness)
        {
            group = canvasGroup;
            baseScale = scale;
            fadeSpeed = 1f / Mathf.Max(0.02f, fadeDuration);
            followSharpness = sharpness;
        }

        public void SetTarget(Vector3 position, Quaternion rotation, bool visible, bool snap)
        {
            targetPos = position;
            targetRot = rotation;
            TargetVisible = visible;
            hasTarget = true;
            if (snap)
                transform.SetPositionAndRotation(position, rotation);
        }

        public void SetVisible(bool visible) => TargetVisible = visible;

        void LateUpdate()
        {
            if (!group) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Alpha = Mathf.MoveTowards(Alpha, TargetVisible ? 1f : 0f, dt * fadeSpeed);
            group.alpha = Alpha;

            float eased = Alpha * Alpha * (3f - 2f * Alpha);
            transform.localScale = Vector3.one * (baseScale * Mathf.Lerp(0.92f, 1f, eased));

            if (hasTarget && Alpha > 0.001f)
            {
                float t = 1f - Mathf.Exp(-followSharpness * dt);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, targetPos, t),
                    Quaternion.Slerp(transform.rotation, targetRot, t));
            }

            if (!TargetVisible && Alpha <= 0.001f)
                gameObject.SetActive(false);
        }
    }
}
