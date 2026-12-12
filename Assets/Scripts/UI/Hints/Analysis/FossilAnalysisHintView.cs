using System;
using FossilAR.Analysis;
using FossilAR.UI.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Analysis
{
    /// <summary>
    /// Warm, rounded world-space pill HUD near the player's hand when holding a fossil.
    /// Uses HintVisuals (0.001 scale = 1 mm/px,
    /// fixed TMP SDF typography with enableAutoSizing = false, uniform padding, fade 0.15 s, scale 0.94 -> 1.0).
    /// </summary>
    public sealed class FossilAnalysisHintView : IDisposable
    {
        const float MinPillWidthMm = 180f;
        const float MaxPillWidthMm = 560f;

        readonly FossilAnalysisSettings settings;
        readonly float labelFontSize;
        GameObject root;
        RectTransform rootRect;
        Image borderImage;
        Image badgeImage;
        RectTransform badgeRect;
        TextMeshProUGUI keyText;
        RectTransform textRect;
        TextMeshProUGUI label;
        HintTicker ticker;

        string lastBadgeText;
        string lastLabelText;

        public Vector3 TargetWorldPosition => ticker ? ticker.TargetPosition : Vector3.zero;

        public FossilAnalysisHintView(FossilAnalysisSettings settings)
        {
            this.settings = settings;
            labelFontSize = settings
                ? Mathf.Clamp(settings.hintFontSize, 20f, 24f)
                : HintVisuals.PrimaryLabelFontSize;
            var font = settings && settings.hintFont ? settings.hintFont : HintVisuals.DefaultFont;

            float initialWidthMm = settings
                ? Mathf.Clamp(settings.hintSize.x * HintVisuals.PixelsPerMeter, MinPillWidthMm, MaxPillWidthMm)
                : 270f;

            root = HintVisuals.CreateCanvasRoot(
                "AnalysisHint_Runtime",
                new Vector2(initialWidthMm, HintVisuals.PillHeightMm),
                sortingOrder: 50);
            rootRect = root.GetComponent<RectTransform>();
            var group = root.GetComponent<CanvasGroup>();

            borderImage = HintVisuals.CreateImage(
                "PillBorder",
                root.transform,
                HintVisuals.PillSprite,
                HintVisuals.BorderSand);
            HintVisuals.Stretch(borderImage.rectTransform, 0f);

            var fillImage = HintVisuals.CreateImage(
                "PillFill",
                borderImage.transform,
                HintVisuals.PillSprite,
                HintVisuals.BgFill);
            HintVisuals.Stretch(fillImage.rectTransform, HintVisuals.BorderThicknessMm);

            badgeImage = HintVisuals.CreateImage(
                "KeyBadge",
                fillImage.transform,
                HintVisuals.CircleSprite,
                HintVisuals.AccentTerracotta);
            badgeImage.type = Image.Type.Simple;
            badgeRect = badgeImage.rectTransform;
            badgeRect.anchorMin = new Vector2(0f, 0.5f);
            badgeRect.anchorMax = new Vector2(0f, 0.5f);
            badgeRect.pivot = new Vector2(0f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(HintVisuals.PillPadLeftMm, 0f);
            badgeRect.sizeDelta = new Vector2(HintVisuals.BadgeHeightMm, HintVisuals.BadgeHeightMm);

            keyText = HintVisuals.CreateLabel(
                "KeyCap",
                badgeImage.transform,
                HintVisuals.SingleCharBadgeFontSize,
                FontStyles.Bold,
                HintVisuals.BadgeInk,
                TextAlignmentOptions.Center,
                font);
            keyText.text = "A";
            HintVisuals.Stretch(keyText.rectTransform, 0f);

            label = HintVisuals.CreateLabel(
                "HintLabel",
                fillImage.transform,
                labelFontSize,
                FontStyles.Bold,
                HintVisuals.InkPrimary,
                TextAlignmentOptions.MidlineLeft,
                font);
            textRect = label.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            float defaultTextLeft = HintVisuals.PillPadLeftMm + HintVisuals.BadgeHeightMm + HintVisuals.BadgeTextGapMm;
            textRect.offsetMin = new Vector2(defaultTextLeft, 4f);
            textRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, -4f);

            ticker = root.AddComponent<HintTicker>();
            ticker.Initialize(
                group,
                HintVisuals.BaseScale,
                HintVisuals.FadeDuration,
                HintVisuals.FollowSharpness,
                HintVisuals.ScaleFrom);
            root.SetActive(false);
        }

        public void Show(Transform hand, Transform eye, bool analysed, string labelText, float maxAlpha)
        {
            if (!root) return;
            if (!hand || !eye) { Hide(); return; }

            HintVisuals.ResolveToneColors(
                analysed ? ContextualHintTone.Positive : ContextualHintTone.Accent,
                out var borderCol,
                out var badgeFillCol,
                out var badgeInkCol,
                out _);

            borderImage.color = borderCol;
            badgeImage.color = badgeFillCol;
            keyText.color = badgeInkCol;
            label.color = analysed ? HintVisuals.AccentSand : HintVisuals.InkPrimary;

            ApplyBadgeAndLabel("A", labelText);
            PresentAtHand(hand, eye, maxAlpha);
        }

        public void ShowCleaningRequired(Transform hand, Transform eye, float progress01, string labelText, float maxAlpha)
        {
            if (!root) return;
            if (!hand || !eye) { Hide(); return; }

            HintVisuals.ResolveToneColors(
                ContextualHintTone.Accent,
                out var borderCol,
                out var badgeFillCol,
                out var badgeInkCol,
                out var textCol);

            borderImage.color = borderCol;
            badgeImage.color = badgeFillCol;
            keyText.color = badgeInkCol;
            label.color = textCol;

            int pct = Mathf.Clamp(Mathf.RoundToInt(progress01 * 100f), 0, 99);
            string badgeStr = $"{pct}%";
            ApplyBadgeAndLabel(badgeStr, labelText);
            PresentAtHand(hand, eye, maxAlpha);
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

        void ApplyBadgeAndLabel(string badgeStr, string labelStr)
        {
            if (string.Equals(lastBadgeText, badgeStr, StringComparison.Ordinal) &&
                string.Equals(lastLabelText, labelStr, StringComparison.Ordinal))
                return;

            lastBadgeText = badgeStr;
            lastLabelText = labelStr;

            bool isSingleChar = badgeStr.Length <= 1;
            float badgeWidth = HintVisuals.ComputeBadgeWidthMm(badgeStr);

            badgeImage.sprite = isSingleChar ? HintVisuals.CircleSprite : HintVisuals.PillSprite;
            badgeImage.type = isSingleChar ? Image.Type.Simple : Image.Type.Sliced;
            badgeRect.sizeDelta = new Vector2(badgeWidth, HintVisuals.BadgeHeightMm);

            // UIStyleGuide mandatory rule: fixed typography, never enableAutoSizing.
            keyText.enableAutoSizing = false;
            keyText.fontSize = HintVisuals.ComputeBadgeFontSize(badgeStr);
            keyText.text = badgeStr;

            float textLeft = HintVisuals.PillPadLeftMm + badgeWidth + HintVisuals.BadgeTextGapMm;
            textRect.offsetMin = new Vector2(textLeft, 4f);
            textRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, -4f);

            label.enableAutoSizing = false;
            label.fontSize = labelFontSize;
            label.text = labelStr;

            Vector2 preferred = label.GetPreferredValues(labelStr);
            float neededWidth = textLeft + preferred.x + HintVisuals.PillPadRightMm +
                                HintVisuals.BorderThicknessMm * 2f + 26f;
            float width = Mathf.Clamp(Mathf.Ceil(neededWidth), MinPillWidthMm, MaxPillWidthMm);
            rootRect.sizeDelta = new Vector2(width, HintVisuals.PillHeightMm);
        }

        void PresentAtHand(Transform hand, Transform eye, float maxAlpha)
        {
            Vector3 offset = settings ? settings.hintOffset : new Vector3(0f, 0.13f, 0.06f);
            Vector3 desiredPos = hand.position + eye.rotation * offset;
            HintVisuals.ComputeFacingPose(desiredPos, eye, HintVisuals.MinEyeDistance, out var pos, out var rot);

            bool snap = !root.activeSelf || ticker.Alpha <= 0.01f;
            if (!root.activeSelf) root.SetActive(true);
            ticker.SetTarget(pos, rot, visible: true, snap, Mathf.Clamp(maxAlpha, 0.25f, 1f));
        }

        sealed class HintTicker : MonoBehaviour
        {
            CanvasGroup group;
            float baseScale;
            float fadeSpeed;
            float followSharpness;
            float scaleFrom;
            Vector3 targetPos;
            Quaternion targetRot;
            bool hasTarget;
            float targetMaxAlpha = 1f;

            public bool TargetVisible { get; private set; }
            public float Alpha { get; private set; }
            public Vector3 TargetPosition => targetPos;

            public void Initialize(CanvasGroup canvasGroup, float scale, float fadeDuration, float sharpness, float minScale)
            {
                group = canvasGroup;
                baseScale = scale;
                fadeSpeed = 1f / Mathf.Max(0.02f, fadeDuration);
                followSharpness = sharpness;
                scaleFrom = minScale;
            }

            public void SetTarget(Vector3 position, Quaternion rotation, bool visible, bool snap, float maxAlpha)
            {
                targetPos = position;
                targetRot = rotation;
                TargetVisible = visible;
                targetMaxAlpha = maxAlpha;
                hasTarget = true;
                if (snap)
                    transform.SetPositionAndRotation(position, rotation);
            }

            public void SetVisible(bool visible) => TargetVisible = visible;

            void LateUpdate()
            {
                if (!group) return;
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float goal = TargetVisible ? targetMaxAlpha : 0f;
                Alpha = Mathf.MoveTowards(Alpha, goal, dt * fadeSpeed);
                group.alpha = Alpha;

                float normalized = targetMaxAlpha > 0.01f ? Mathf.Clamp01(Alpha / targetMaxAlpha) : 0f;
                float eased = normalized * normalized * (3f - 2f * normalized);
                transform.localScale = Vector3.one * (baseScale * Mathf.Lerp(scaleFrom, 1f, eased));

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
}
