using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Tutorial
{
    /// <summary>
    /// Pure uGUI World Space view for the compact single-step guided tutorial banner.
    /// Styled directly after the FossilMuseum main analysis screen and Docs/Gameplay/UIStyleGuide.md:
    /// deep umber panel (#1D1612) with thin sand outline, vertical sand brand accent bar, thin header
    /// divider, outline quiet Skip button, terracotta-bordered CTA card with circular step emblem and
    /// right-hand keycap pill, and subtle footer command legend.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MuseumTutorialView : MonoBehaviour
    {
        private static readonly Color PanelFillColor = new Color(0.114f, 0.086f, 0.071f, 0.97f);          // #1D1612 (FossilMuseum .card)
        private static readonly Color PanelBorderColor = new Color(0.878f, 0.745f, 0.592f, 0.34f);        // rgba(224,190,151,0.34)
        private static readonly Color PanelBorderOkColor = new Color(0.557f, 0.600f, 0.275f, 0.58f);      // rgba(142,153,70,0.58)
        private static readonly Color DividerColor = new Color(0.878f, 0.745f, 0.592f, 0.18f);            // rgba(224,190,151,0.18)

        private static readonly Color CtaFillNormal = new Color(0.176f, 0.129f, 0.106f, 1f);              // #2D211B (FossilMuseum .voice-cta)
        private static readonly Color CtaBorderNormal = new Color(0.792f, 0.518f, 0.380f, 0.58f);         // rgba(202,132,97,0.58)
        private static readonly Color CtaFillOk = new Color(0.153f, 0.180f, 0.106f, 1f);                  // #272E1B (StatusOkBg)
        private static readonly Color CtaBorderOk = new Color(0.557f, 0.600f, 0.275f, 0.65f);             // rgba(142,153,70,0.65)

        private static readonly Color PillBgColor = new Color(0.090f, 0.071f, 0.063f, 1f);                // #171210 (.voice-key-badge)
        private static readonly Color PillBorderNormal = new Color(0.878f, 0.745f, 0.592f, 0.36f);        // rgba(224,190,151,0.36)
        private static readonly Color PillBorderOk = new Color(0.557f, 0.600f, 0.275f, 0.55f);

        private static readonly Color BadgeInkColor = new Color(1f, 0.969f, 0.922f, 1f);                  // #FFF7EB
        private static readonly Color UpcomingDotColor = new Color(0.325f, 0.259f, 0.216f, 1f);           // #534237
        private static readonly Color UpcomingLineColor = new Color(0.286f, 0.227f, 0.192f, 0.78f);

        [Header("Tema e Radice")]
        public MuseumUITheme theme;
        public Canvas canvas;
        public CanvasGroup visibility;

        [Header("Cornice e Header")]
        public Image panelFill;
        public Image panelBorder;
        public Image brandVerticalAccent;
        public TMP_Text brandTitleLabel;
        public TMP_Text subtitleLabel;
        public Image headerDivider;

        [Header("Card Passo (stile CTA)")]
        public Image ctaCardFill;
        public Image ctaCardBorder;
        public Image stepCircleBackground;
        public TMP_Text stepCircleLabel;
        public TMP_Text titleLabel;
        public TMP_Text bodyLabel;

        [Header("Pillola Comando Destra")]
        public Image actionPillFill;
        public Image actionPillBorder;
        public TMP_Text actionVerbLabel;
        public Image keyCapBackground;
        public TMP_Text keyCapLabel;

        [Header("Avanzamento, Azioni e Footer")]
        public Image[] stepDots = Array.Empty<Image>();
        public Image[] stepConnectors = Array.Empty<Image>();
        public Button skipButton;
        public TMP_Text skipButtonLabel;
        public TMP_Text footerHintLabel;

        private Action skipHandler;

        public void BindSkip(Action onSkip)
        {
            skipHandler = onSkip;
            if (!skipButton) return;
            skipButton.onClick.RemoveListener(HandleSkipClicked);
            skipButton.onClick.AddListener(HandleSkipClicked);
        }

        private void HandleSkipClicked()
        {
            skipHandler?.Invoke();
        }

        public void SetAlpha(float alpha, bool allowInteraction)
        {
            if (!visibility) return;
            float clamped = Mathf.Clamp01(alpha);
            visibility.alpha = clamped;
            bool interactive = allowInteraction && clamped > 0.5f;
            visibility.interactable = interactive;
            visibility.blocksRaycasts = interactive;
        }

        public void RenderStep(TutorialStepData data, bool[] completedSteps, int activeIndex, bool allDone, bool celebratingStep)
        {
            bool positiveState = allDone || celebratingStep;

            Color accentSand = theme ? theme.accentSand : new Color(0.878f, 0.745f, 0.592f, 1f);
            Color accentTerracotta = theme ? theme.accentTerracotta : new Color(0.792f, 0.518f, 0.380f, 1f);
            Color statusOk = theme ? theme.statusOk : new Color(0.557f, 0.600f, 0.275f, 1f);
            Color statusOkText = theme ? theme.statusOkText : new Color(0.784f, 0.831f, 0.486f, 1f);
            Color inkPrimary = theme ? theme.inkPrimary : new Color(0.961f, 0.925f, 0.878f, 1f);
            Color inkMuted = theme ? theme.inkMuted : new Color(0.725f, 0.651f, 0.580f, 1f);

            if (panelFill)
                panelFill.color = PanelFillColor;

            if (panelBorder)
                panelBorder.color = positiveState ? PanelBorderOkColor : PanelBorderColor;

            if (brandVerticalAccent)
                brandVerticalAccent.color = positiveState ? statusOk : accentSand;

            if (brandTitleLabel)
            {
                brandTitleLabel.text = MuseumTutorialCatalog.BrandTitle;
                brandTitleLabel.color = inkPrimary;
            }

            if (subtitleLabel)
            {
                subtitleLabel.text = celebratingStep && !allDone
                    ? $"Passo {activeIndex + 1} completato"
                    : data.Subtitle;
                subtitleLabel.color = positiveState ? statusOkText : accentSand;
            }

            if (headerDivider)
                headerDivider.color = DividerColor;

            if (ctaCardFill)
                ctaCardFill.color = positiveState ? CtaFillOk : CtaFillNormal;

            if (ctaCardBorder)
                ctaCardBorder.color = positiveState ? CtaBorderOk : CtaBorderNormal;

            if (stepCircleBackground)
                stepCircleBackground.color = positiveState ? statusOk : accentTerracotta;

            if (stepCircleLabel)
            {
                stepCircleLabel.text = positiveState ? "OK" : data.StepBadge;
                stepCircleLabel.color = BadgeInkColor;
            }

            if (titleLabel)
            {
                titleLabel.text = data.Title;
                titleLabel.color = inkPrimary;
            }

            if (bodyLabel)
            {
                bodyLabel.text = data.Description;
                bodyLabel.color = positiveState ? inkPrimary : inkMuted;
            }

            if (actionPillFill)
                actionPillFill.color = PillBgColor;

            if (actionPillBorder)
                actionPillBorder.color = positiveState ? PillBorderOk : PillBorderNormal;

            if (actionVerbLabel)
            {
                actionVerbLabel.text = positiveState ? "Fatto" : data.ActionVerb;
                actionVerbLabel.color = positiveState ? statusOkText : accentSand;
            }

            if (keyCapBackground)
                keyCapBackground.color = positiveState ? statusOk : accentTerracotta;

            if (keyCapLabel)
            {
                keyCapLabel.text = positiveState ? "OK" : data.KeyCap;
                keyCapLabel.color = BadgeInkColor;
            }

            if (footerHintLabel)
            {
                footerHintLabel.text = data.FooterHint;
                footerHintLabel.color = inkMuted;
            }

            if (skipButton)
                skipButton.gameObject.SetActive(!allDone);

            UpdateProgressDots(completedSteps, activeIndex, allDone, celebratingStep, statusOk, accentTerracotta);
        }

        private void UpdateProgressDots(bool[] completedSteps, int activeIndex, bool allDone, bool celebratingStep,
            Color statusOk, Color accentTerracotta)
        {
            if (stepDots != null)
            {
                for (int i = 0; i < stepDots.Length; i++)
                {
                    var dot = stepDots[i];
                    if (!dot) continue;

                    bool done = allDone || (completedSteps != null && i < completedSteps.Length && completedSteps[i]) ||
                                (celebratingStep && i == activeIndex);
                    bool isCurrent = !allDone && !celebratingStep && i == activeIndex;

                    dot.color = done ? statusOk : (isCurrent ? accentTerracotta : UpcomingDotColor);
                    float scale = isCurrent ? 1.28f : 1f;
                    dot.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
            }

            if (stepConnectors != null)
            {
                for (int i = 0; i < stepConnectors.Length; i++)
                {
                    var line = stepConnectors[i];
                    if (!line) continue;

                    bool leftDone = allDone || (completedSteps != null && i < completedSteps.Length && completedSteps[i]) ||
                                    (celebratingStep && i == activeIndex);
                    line.color = leftDone ? statusOk : UpcomingLineColor;
                }
            }
        }

        private void OnDestroy()
        {
            if (skipButton)
                skipButton.onClick.RemoveListener(HandleSkipClicked);
        }
    }
}
