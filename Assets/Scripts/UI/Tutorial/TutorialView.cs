using System;
using FossilAR.UI.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Tutorial
{
    /// <summary>Aggiorna il Canvas del tutorial in base allo stato ricevuto dal controller.</summary>
    [DisallowMultipleComponent]
    public sealed class TutorialView : MonoBehaviour
    {
        private static readonly Color PanelFillColor = new Color(0.114f, 0.086f, 0.071f, 0.97f);
        private static readonly Color PanelBorderColor = new Color(0.878f, 0.745f, 0.592f, 0.34f);
        private static readonly Color PanelBorderOkColor = new Color(0.557f, 0.600f, 0.275f, 0.58f);
        private static readonly Color DividerColor = new Color(0.878f, 0.745f, 0.592f, 0.18f);

        private static readonly Color CtaFillNormal = new Color(0.176f, 0.129f, 0.106f, 1f);
        private static readonly Color CtaBorderNormal = new Color(0.792f, 0.518f, 0.380f, 0.58f);
        private static readonly Color CtaFillOk = new Color(0.153f, 0.180f, 0.106f, 1f);
        private static readonly Color CtaBorderOk = new Color(0.557f, 0.600f, 0.275f, 0.65f);

        private static readonly Color PillBgColor = new Color(0.090f, 0.071f, 0.063f, 1f);
        private static readonly Color PillBorderNormal = new Color(0.878f, 0.745f, 0.592f, 0.36f);
        private static readonly Color PillBorderOk = new Color(0.557f, 0.600f, 0.275f, 0.55f);

        private static readonly Color BadgeInkColor = new Color(1f, 0.969f, 0.922f, 1f);
        private static readonly Color UpcomingDotColor = new Color(0.325f, 0.259f, 0.216f, 1f);
        private static readonly Color UpcomingLineColor = new Color(0.286f, 0.227f, 0.192f, 0.78f);

        [Header("Tema e Radice")]
        [SerializeField] private MuseumUITheme theme;
        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup visibility;

        [Header("Cornice e Header")]
        [SerializeField] private Image panelFill;
        [SerializeField] private Image panelBorder;
        [SerializeField] private Image brandVerticalAccent;
        [SerializeField] private TMP_Text brandTitleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private Image headerDivider;

        [Header("Card Passo (stile CTA)")]
        [SerializeField] private Image ctaCardFill;
        [SerializeField] private Image ctaCardBorder;
        [SerializeField] private Image stepCircleBackground;
        [SerializeField] private TMP_Text stepCircleLabel;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text bodyLabel;

        [Header("Pillola Comando Destra")]
        [SerializeField] private Image actionPillFill;
        [SerializeField] private Image actionPillBorder;
        [SerializeField] private TMP_Text actionVerbLabel;
        [SerializeField] private Image keyCapBackground;
        [SerializeField] private TMP_Text keyCapLabel;

        [Header("Avanzamento, Azioni e Footer")]
        [SerializeField] private Image[] stepDots = Array.Empty<Image>();
        [SerializeField] private Image[] stepConnectors = Array.Empty<Image>();
        [SerializeField] private Button skipButton;
        [SerializeField] private TMP_Text footerHintLabel;

        private Action skipHandler;

        internal void BindSkip(Action onSkip)
        {
            skipHandler = onSkip;
            if (!skipButton) return;

            skipButton.onClick.RemoveListener(HandleSkipClicked);
            skipButton.onClick.AddListener(HandleSkipClicked);
        }

        private void HandleSkipClicked() => skipHandler?.Invoke();

        internal void SetWorldCamera(Camera camera)
        {
            if (canvas)
                canvas.worldCamera = camera;
        }

        internal void SetAlpha(float alpha, bool allowInteraction)
        {
            if (!visibility) return;

            visibility.alpha = Mathf.Clamp01(alpha);
            // I raggi XR possono colpire il pulsante solo quando il banner è abbastanza visibile.
            bool interactive = allowInteraction && visibility.alpha > 0.5f;
            visibility.interactable = interactive;
            visibility.blocksRaycasts = interactive;
        }

        internal void RenderStep(TutorialStep data, int completedCount, int activeIndex, bool allDone, bool celebratingStep)
        {
            bool positiveState = allDone || celebratingStep;

            Color accentSand = theme ? theme.accentSand : new Color(0.878f, 0.745f, 0.592f, 1f);
            Color accentTerracotta = theme ? theme.accentTerracotta : new Color(0.792f, 0.518f, 0.380f, 1f);
            Color statusOk = theme ? theme.statusOk : new Color(0.557f, 0.600f, 0.275f, 1f);
            Color statusOkText = theme ? theme.statusOkText : new Color(0.784f, 0.831f, 0.486f, 1f);
            Color inkPrimary = theme ? theme.inkPrimary : new Color(0.961f, 0.925f, 0.878f, 1f);
            Color inkMuted = theme ? theme.inkMuted : new Color(0.725f, 0.651f, 0.580f, 1f);

            SetColor(panelFill, PanelFillColor);
            SetColor(panelBorder, positiveState ? PanelBorderOkColor : PanelBorderColor);
            SetColor(brandVerticalAccent, positiveState ? statusOk : accentSand);
            SetLabel(brandTitleLabel, "FOSSIL QUEST", inkPrimary);
            SetLabel(subtitleLabel, GetSubtitle(activeIndex + 1, allDone, celebratingStep), positiveState ? statusOkText : accentSand);
            SetColor(headerDivider, DividerColor);

            SetColor(ctaCardFill, positiveState ? CtaFillOk : CtaFillNormal);
            SetColor(ctaCardBorder, positiveState ? CtaBorderOk : CtaBorderNormal);
            SetColor(stepCircleBackground, positiveState ? statusOk : accentTerracotta);
            SetLabel(stepCircleLabel, positiveState ? "OK" : (activeIndex + 1).ToString(), BadgeInkColor);
            SetLabel(titleLabel, data.Title, inkPrimary);
            SetLabel(bodyLabel, data.Description, positiveState ? inkPrimary : inkMuted);

            SetColor(actionPillFill, PillBgColor);
            SetColor(actionPillBorder, positiveState ? PillBorderOk : PillBorderNormal);
            SetLabel(actionVerbLabel, celebratingStep ? "Fatto" : data.ActionVerb, positiveState ? statusOkText : accentSand);
            SetColor(keyCapBackground, positiveState ? statusOk : accentTerracotta);
            SetLabel(keyCapLabel, celebratingStep ? "OK" : data.KeyCap, BadgeInkColor);
            SetLabel(footerHintLabel, data.FooterHint, inkMuted);

            if (skipButton)
                skipButton.gameObject.SetActive(!allDone);

            UpdateProgressDots(completedCount, activeIndex, allDone, statusOk, accentTerracotta);
        }

        private static string GetSubtitle(int stepNumber, bool allDone, bool celebratingStep)
        {
            int total = TutorialCatalog.StepCount;
            if (allDone) return $"Guida completata  ·  {total} di {total}";
            if (celebratingStep) return $"Passo {stepNumber} completato";
            return $"Guida rapida  ·  {stepNumber} di {total}";
        }

        private void UpdateProgressDots(int completedCount, int activeIndex, bool allDone, Color statusOk, Color accentTerracotta)
        {
            if (stepDots != null)
            {
                for (int i = 0; i < stepDots.Length; i++)
                {
                    var dot = stepDots[i];
                    if (!dot) continue;

                    bool done = allDone || i < completedCount;
                    bool isCurrent = !done && i == activeIndex;
                    dot.color = done ? statusOk : (isCurrent ? accentTerracotta : UpcomingDotColor);
                    float scale = isCurrent ? 1.28f : 1f;
                    dot.rectTransform.localScale = new Vector3(scale, scale, 1f);
                }
            }

            // Un connettore si colora quando è completo il passo alla sua sinistra.
            if (stepConnectors != null)
            {
                for (int i = 0; i < stepConnectors.Length; i++)
                    SetColor(stepConnectors[i], allDone || i < completedCount ? statusOk : UpcomingLineColor);
            }
        }

        private static void SetColor(Graphic graphic, Color color)
        {
            if (graphic)
                graphic.color = color;
        }

        private static void SetLabel(TMP_Text label, string value, Color color)
        {
            if (!label) return;
            label.text = value;
            label.color = color;
        }

        private void OnDestroy()
        {
            if (skipButton)
                skipButton.onClick.RemoveListener(HandleSkipClicked);
        }
    }
}
