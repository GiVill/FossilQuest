using FossilAR.UI.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Excavation
{
    /// <summary>
    /// Warm, rounded world-space contextual hints for excavation tools
    /// through HintVisuals:
    /// - Hover Card floating above a pointed/nearby tool, progressively simplifying with familiarity tier
    ///   (0 = full card, 1 = compact title + summary, 2 = minimal title + GRIP badge).
    /// - Compact Wrist Hint beside the holding hand (usage tip + drop cue, or alert cue), auto-fitted
    ///   at fixed TMP SDF font sizes with zero autoSizing.
    /// </summary>
    public sealed class ToolGuidanceHint : MonoBehaviour
    {
        private const float HoverMinEyeDistance = 0.50f;
        private const float HoverPaddingXMm = 22f;
        private const float HoverSafetyMarginMm = 28f;
        private const float HoverTier0MinWidthMm = 480f;
        private const float HoverTier0MaxWidthMm = 660f;
        private const float HoverTier1MinWidthMm = 420f;
        private const float HoverTier1MaxWidthMm = 620f;
        private const float WristTwoRowHeightMm = 92f;
        private const float WristMinWidthMm = 260f;
        private const float WristMaxWidthMm = 620f;

        private static ToolGuidanceHint hoverInstance;
        private static ToolGuidanceHint wristInstance;

        private RectTransform rootRect;
        private CanvasGroup canvasGroup;
        private Image borderImage;
        private Image fillImage;
        private Image badgeImage;
        private RectTransform badgeRect;
        private TextMeshProUGUI badgeText;
        private RectTransform titleRect;
        private TextMeshProUGUI titleText;
        private TextMeshProUGUI commandText;
        private RectTransform bodyRect;
        private TextMeshProUGUI bodyText;

        private object activeOwner;
        private Vector3 targetPosition;
        private Quaternion targetRotation = Quaternion.identity;
        private bool hasTarget;
        private bool targetVisible;
        private float currentAlpha;
        private float targetMaxAlpha = 1f;
        private int lastHoverTier = -1;
        private string lastPrimaryText;
        private string lastSecondaryText;
        private string lastBadgeText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            hoverInstance = null;
            wristInstance = null;
        }

        public static void ShowHover(
            object owner,
            Vector3 anchorWorldPosition,
            Transform eye,
            string toolName,
            string summary,
            int familiarityTier = 0,
            float maxAlpha = 1f)
        {
            if (owner == null || !eye)
                return;

            var card = EnsureHoverInstance();
            if (!card)
                return;

            card.activeOwner = owner;
            card.targetMaxAlpha = Mathf.Clamp(maxAlpha, 0.25f, 1f);

            string safeTitle = string.IsNullOrWhiteSpace(toolName) ? "Strumento" : toolName.Trim();
            string safeSummary = string.IsNullOrWhiteSpace(summary) ? string.Empty : summary.Trim();
            int clampedTier = Mathf.Clamp(familiarityTier, 0, 2);

            card.ApplyHoverLayout(safeTitle, safeSummary, clampedTier);
            card.SetWorldTarget(anchorWorldPosition, eye, HoverMinEyeDistance);
        }

        public static void HideHover(object owner)
        {
            if (hoverInstance && (owner == null || ReferenceEquals(hoverInstance.activeOwner, owner)))
                hoverInstance.targetVisible = false;
        }

        public static void ShowWrist(
            object owner,
            Vector3 anchorWorldPosition,
            Transform eye,
            string instruction,
            string secondaryCue,
            bool emphasizeAlert,
            float maxAlpha = 1f)
        {
            if (owner == null || !eye)
                return;

            var pill = EnsureWristInstance();
            if (!pill)
                return;

            pill.activeOwner = owner;
            pill.targetMaxAlpha = Mathf.Clamp(maxAlpha, 0.25f, 1f);

            HintVisuals.ResolveToneColors(
                emphasizeAlert ? ContextualHintTone.Alert : ContextualHintTone.Neutral,
                out var borderCol,
                out var badgeFillCol,
                out var badgeInkCol,
                out var textCol);

            pill.borderImage.color = borderCol;
            pill.badgeImage.color = badgeFillCol;
            pill.badgeText.color = badgeInkCol;
            pill.titleText.color = textCol;

            string badgeStr = emphasizeAlert ? "!" : "GRIP";
            string safePrimary = string.IsNullOrWhiteSpace(instruction) ? string.Empty : instruction.Trim();
            string safeSecondary = string.IsNullOrWhiteSpace(secondaryCue) ? string.Empty : secondaryCue.Trim();

            pill.ApplyWristLayout(badgeStr, safePrimary, safeSecondary);
            pill.SetWorldTarget(anchorWorldPosition, eye, HintVisuals.MinEyeDistance);
        }

        public static void HideWrist(object owner)
        {
            if (wristInstance && (owner == null || ReferenceEquals(wristInstance.activeOwner, owner)))
                wristInstance.targetVisible = false;
        }

        private void ApplyHoverLayout(string title, string summary, int tier)
        {
            if (lastHoverTier == tier &&
                string.Equals(lastPrimaryText, title, System.StringComparison.Ordinal) &&
                string.Equals(lastSecondaryText, summary, System.StringComparison.Ordinal))
                return;

            lastHoverTier = tier;
            lastPrimaryText = title;
            lastSecondaryText = summary;

            borderImage.color = HintVisuals.BorderSand;
            badgeImage.color = tier >= 2 ? HintVisuals.AccentSand : HintVisuals.AccentTerracotta;
            badgeText.color = tier >= 2 ? HintVisuals.BadgeDarkInk : HintVisuals.BadgeInk;
            badgeText.text = "GRIP";
            titleText.text = title;
            bodyText.text = summary;

            if (tier >= 2)
            {
                // Expert mode: minimal compact pill (Title + GRIP badge only)
                borderImage.sprite = HintVisuals.PillSprite;
                fillImage.sprite = HintVisuals.PillSprite;
                commandText.gameObject.SetActive(false);
                bodyText.gameObject.SetActive(false);

                titleText.fontSize = 24f;
                titleRect.anchorMin = new Vector2(0f, 0f);
                titleRect.anchorMax = new Vector2(1f, 1f);
                titleRect.pivot = new Vector2(0f, 0.5f);
                titleRect.offsetMin = new Vector2(22f, 4f);
                titleRect.offsetMax = new Vector2(-112f, -4f);

                badgeRect.anchorMin = new Vector2(1f, 0.5f);
                badgeRect.anchorMax = new Vector2(1f, 0.5f);
                badgeRect.pivot = new Vector2(1f, 0.5f);
                badgeRect.anchoredPosition = new Vector2(-14f, 0f);
                badgeRect.sizeDelta = new Vector2(82f, HintVisuals.BadgeHeightMm);
                badgeText.fontSize = HintVisuals.MultiCharBadgeFontSize;

                float titleW = titleText.GetPreferredValues(title).x;
                float compactW = Mathf.Clamp(Mathf.Ceil(HoverPaddingXMm + titleW + 20f + 82f + 16f + HoverSafetyMarginMm), 230f, 440f);
                rootRect.sizeDelta = new Vector2(compactW, HintVisuals.PillHeightMm);
                return;
            }

            borderImage.sprite = HintVisuals.CardSprite;
            fillImage.sprite = HintVisuals.CardSprite;

            titleText.fontSize = 28f;
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.offsetMin = new Vector2(HoverPaddingXMm, -52f);
            titleRect.offsetMax = new Vector2(-128f, -12f);

            badgeRect.anchorMin = new Vector2(1f, 1f);
            badgeRect.anchorMax = new Vector2(1f, 1f);
            badgeRect.pivot = new Vector2(1f, 1f);
            badgeRect.anchoredPosition = new Vector2(-18f, -14f);
            badgeRect.sizeDelta = new Vector2(92f, 36f);
            badgeText.fontSize = 20f;

            float headerNeededW = HoverPaddingXMm + titleText.GetPreferredValues(title).x + 24f + 92f + 18f;
            float summaryNeededW = !string.IsNullOrEmpty(summary)
                ? HoverPaddingXMm * 2f + bodyText.GetPreferredValues(summary).x
                : 0f;

            if (tier == 1)
            {
                // Familiar mode: compact card (Title + GRIP + Summary, omit verbose grip instruction line)
                commandText.gameObject.SetActive(false);
                bool hasSummary = !string.IsNullOrEmpty(summary);
                bodyText.gameObject.SetActive(hasSummary);
                bodyRect.anchorMin = new Vector2(0f, 0f);
                bodyRect.anchorMax = new Vector2(1f, 0f);
                bodyRect.pivot = new Vector2(0f, 0f);
                bodyRect.offsetMin = new Vector2(HoverPaddingXMm, 14f);
                bodyRect.offsetMax = new Vector2(-HoverPaddingXMm, 52f);
                float tier1W = Mathf.Clamp(
                    Mathf.Ceil(Mathf.Max(headerNeededW, summaryNeededW) + HoverSafetyMarginMm + HintVisuals.BorderThicknessMm * 2f),
                    HoverTier1MinWidthMm,
                    HoverTier1MaxWidthMm);
                rootRect.sizeDelta = new Vector2(tier1W, hasSummary ? 108f : 68f);
            }
            else
            {
                // Novel mode: full card auto-fitted so command & summary lines never truncate
                const string fullCommand = "Premi tasto laterale  ·  1 clic per impugnare";
                commandText.gameObject.SetActive(true);
                commandText.text = fullCommand;
                bodyText.gameObject.SetActive(!string.IsNullOrEmpty(summary));
                bodyRect.anchorMin = new Vector2(0f, 0f);
                bodyRect.anchorMax = new Vector2(1f, 0f);
                bodyRect.pivot = new Vector2(0f, 0f);
                bodyRect.offsetMin = new Vector2(HoverPaddingXMm, 14f);
                bodyRect.offsetMax = new Vector2(-HoverPaddingXMm, 54f);
                float cmdNeededW = HoverPaddingXMm * 2f + commandText.GetPreferredValues(fullCommand).x;
                float tier0W = Mathf.Clamp(
                    Mathf.Ceil(Mathf.Max(headerNeededW, Mathf.Max(cmdNeededW, summaryNeededW)) + HoverSafetyMarginMm + HintVisuals.BorderThicknessMm * 2f),
                    HoverTier0MinWidthMm,
                    HoverTier0MaxWidthMm);
                rootRect.sizeDelta = new Vector2(tier0W, 154f);
            }
        }

        private void ApplyWristLayout(string badgeStr, string primary, string secondary)
        {
            if (string.Equals(lastBadgeText, badgeStr, System.StringComparison.Ordinal) &&
                string.Equals(lastPrimaryText, primary, System.StringComparison.Ordinal) &&
                string.Equals(lastSecondaryText, secondary, System.StringComparison.Ordinal))
                return;

            lastBadgeText = badgeStr;
            lastPrimaryText = primary;
            lastSecondaryText = secondary;

            bool isCircle = badgeStr.Length <= 1;
            float badgeWidth = HintVisuals.ComputeBadgeWidthMm(badgeStr);
            badgeImage.sprite = isCircle ? HintVisuals.CircleSprite : HintVisuals.PillSprite;
            badgeImage.type = isCircle ? Image.Type.Simple : Image.Type.Sliced;
            badgeRect.sizeDelta = new Vector2(badgeWidth, HintVisuals.BadgeHeightMm);
            badgeText.fontSize = HintVisuals.ComputeBadgeFontSize(badgeStr);
            badgeText.text = badgeStr;

            float textLeft = HintVisuals.PillPadLeftMm + badgeWidth + HintVisuals.BadgeTextGapMm;
            bool hasSecondary = !string.IsNullOrEmpty(secondary);

            titleText.text = primary;
            bodyText.text = secondary;
            bodyText.gameObject.SetActive(hasSecondary);

            if (hasSecondary)
            {
                titleRect.anchorMin = new Vector2(0f, 0.5f);
                titleRect.anchorMax = new Vector2(1f, 1f);
                titleRect.offsetMin = new Vector2(textLeft, -2f);
                titleRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, -8f);

                bodyRect.anchorMin = new Vector2(0f, 0f);
                bodyRect.anchorMax = new Vector2(1f, 0.5f);
                bodyRect.offsetMin = new Vector2(textLeft, 8f);
                bodyRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, 2f);
            }
            else
            {
                titleRect.anchorMin = Vector2.zero;
                titleRect.anchorMax = Vector2.one;
                titleRect.offsetMin = new Vector2(textLeft, 4f);
                titleRect.offsetMax = new Vector2(-HintVisuals.PillPadRightMm, -4f);
            }

            float primaryW = titleText.GetPreferredValues(primary).x;
            float secondaryW = hasSecondary ? bodyText.GetPreferredValues(secondary).x : 0f;
            float neededW = textLeft + Mathf.Max(primaryW, secondaryW) + HintVisuals.PillPadRightMm +
                            HintVisuals.BorderThicknessMm * 2f + 26f;
            float width = Mathf.Clamp(Mathf.Ceil(neededW), WristMinWidthMm, WristMaxWidthMm);
            float height = hasSecondary ? WristTwoRowHeightMm : HintVisuals.PillHeightMm;
            rootRect.sizeDelta = new Vector2(width, height);
        }

        private void SetWorldTarget(Vector3 worldPos, Transform eye, float minDistance)
        {
            HintVisuals.ComputeFacingPose(worldPos, eye, minDistance, out var pos, out var rot);
            bool snap = !gameObject.activeSelf || currentAlpha <= 0.01f;
            targetPosition = pos;
            targetRotation = rot;
            hasTarget = true;
            targetVisible = true;

            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            if (snap)
                transform.SetPositionAndRotation(pos, rot);
        }

        private void LateUpdate()
        {
            if (!canvasGroup)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float goal = targetVisible ? targetMaxAlpha : 0f;
            float step = dt / Mathf.Max(0.02f, HintVisuals.FadeDuration);
            currentAlpha = Mathf.MoveTowards(currentAlpha, goal, step);
            canvasGroup.alpha = currentAlpha;

            float normalized = targetMaxAlpha > 0.01f ? Mathf.Clamp01(currentAlpha / targetMaxAlpha) : 0f;
            float eased = normalized * normalized * (3f - 2f * normalized);
            transform.localScale = Vector3.one * (HintVisuals.BaseScale * Mathf.Lerp(HintVisuals.ScaleFrom, 1f, eased));

            if (hasTarget && currentAlpha > 0.001f)
            {
                float t = 1f - Mathf.Exp(-HintVisuals.FollowSharpness * dt);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, targetPosition, t),
                    Quaternion.Slerp(transform.rotation, targetRotation, t));
            }

            if (!targetVisible && currentAlpha <= 0.001f)
            {
                activeOwner = null;
                gameObject.SetActive(false);
            }
        }

        private static ToolGuidanceHint EnsureHoverInstance()
        {
            if (hoverInstance)
                return hoverInstance;

            hoverInstance = CreateHoverCard();
            return hoverInstance;
        }

        private static ToolGuidanceHint EnsureWristInstance()
        {
            if (wristInstance)
                return wristInstance;

            wristInstance = CreateWristPill();
            return wristInstance;
        }

        private static ToolGuidanceHint CreateHoverCard()
        {
            var go = HintVisuals.CreateCanvasRoot("ToolHoverCard_Runtime", new Vector2(460f, 154f), sortingOrder: 52);
            var hint = go.AddComponent<ToolGuidanceHint>();
            hint.rootRect = go.GetComponent<RectTransform>();
            hint.canvasGroup = go.GetComponent<CanvasGroup>();

            var border = HintVisuals.CreateImage("Border", go.transform, HintVisuals.CardSprite, HintVisuals.BorderSand);
            hint.borderImage = border;
            HintVisuals.Stretch(border.rectTransform, 0f);

            var fill = HintVisuals.CreateImage("Fill", border.transform, HintVisuals.CardSprite, HintVisuals.BgFill);
            hint.fillImage = fill;
            HintVisuals.Stretch(fill.rectTransform, HintVisuals.BorderThicknessMm);

            hint.titleText = HintVisuals.CreateLabel("Title", fill.transform, 28f, FontStyles.Bold, HintVisuals.InkPrimary, TextAlignmentOptions.MidlineLeft);
            hint.titleRect = hint.titleText.rectTransform;

            var badge = HintVisuals.CreateImage("GripBadge", fill.transform, HintVisuals.PillSprite, HintVisuals.AccentTerracotta);
            hint.badgeImage = badge;
            hint.badgeRect = badge.rectTransform;

            hint.badgeText = HintVisuals.CreateLabel("BadgeCap", badge.transform, 20f, FontStyles.Bold, HintVisuals.BadgeInk, TextAlignmentOptions.Center);
            HintVisuals.Stretch(hint.badgeText.rectTransform, 0f);

            hint.commandText = HintVisuals.CreateLabel("Command", fill.transform, 20f, FontStyles.Bold, HintVisuals.AccentSand, TextAlignmentOptions.MidlineLeft);
            var cmdRect = hint.commandText.rectTransform;
            cmdRect.anchorMin = new Vector2(0f, 1f);
            cmdRect.anchorMax = new Vector2(1f, 1f);
            cmdRect.pivot = new Vector2(0f, 1f);
            cmdRect.offsetMin = new Vector2(HoverPaddingXMm, -92f);
            cmdRect.offsetMax = new Vector2(-HoverPaddingXMm, -58f);

            hint.bodyText = HintVisuals.CreateLabel("Summary", fill.transform, 20f, FontStyles.Normal, HintVisuals.InkMuted, TextAlignmentOptions.MidlineLeft);
            hint.bodyRect = hint.bodyText.rectTransform;

            go.SetActive(false);
            return hint;
        }

        private static ToolGuidanceHint CreateWristPill()
        {
            var go = HintVisuals.CreateCanvasRoot("ToolWristHint_Runtime", new Vector2(420f, WristTwoRowHeightMm), sortingOrder: 53);
            var hint = go.AddComponent<ToolGuidanceHint>();
            hint.rootRect = go.GetComponent<RectTransform>();
            hint.canvasGroup = go.GetComponent<CanvasGroup>();

            var border = HintVisuals.CreateImage("Border", go.transform, HintVisuals.PillSprite, HintVisuals.BorderSand);
            hint.borderImage = border;
            HintVisuals.Stretch(border.rectTransform, 0f);

            var fill = HintVisuals.CreateImage("Fill", border.transform, HintVisuals.PillSprite, HintVisuals.BgFill);
            hint.fillImage = fill;
            HintVisuals.Stretch(fill.rectTransform, HintVisuals.BorderThicknessMm);

            var badge = HintVisuals.CreateImage("KeyBadge", fill.transform, HintVisuals.PillSprite, HintVisuals.AccentSand);
            hint.badgeImage = badge;
            hint.badgeRect = badge.rectTransform;
            hint.badgeRect.anchorMin = new Vector2(0f, 0.5f);
            hint.badgeRect.anchorMax = new Vector2(0f, 0.5f);
            hint.badgeRect.pivot = new Vector2(0f, 0.5f);
            hint.badgeRect.anchoredPosition = new Vector2(HintVisuals.PillPadLeftMm, 0f);
            hint.badgeRect.sizeDelta = new Vector2(78f, HintVisuals.BadgeHeightMm);

            hint.badgeText = HintVisuals.CreateLabel("BadgeCap", badge.transform, HintVisuals.MultiCharBadgeFontSize, FontStyles.Bold, HintVisuals.BadgeDarkInk, TextAlignmentOptions.Center);
            HintVisuals.Stretch(hint.badgeText.rectTransform, 0f);

            hint.titleText = HintVisuals.CreateLabel("Instruction", fill.transform, HintVisuals.PrimaryLabelFontSize, FontStyles.Bold, HintVisuals.InkPrimary, TextAlignmentOptions.MidlineLeft);
            hint.titleRect = hint.titleText.rectTransform;

            hint.bodyText = HintVisuals.CreateLabel("SecondaryCue", fill.transform, 18f, FontStyles.Normal, HintVisuals.InkMuted, TextAlignmentOptions.MidlineLeft);
            hint.bodyRect = hint.bodyText.rectTransform;

            go.SetActive(false);
            return hint;
        }
    }
}
