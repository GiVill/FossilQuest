using FossilAR.UI.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Settings
{
    public enum ServiceBadgeState
    {
        Ready,
        OptionalMissing,
        Missing
    }

    /// <summary>Aggiorna etichette, indicatori e pulsanti della bacheca delle impostazioni.</summary>
    [DisallowMultipleComponent]
    public sealed class SettingsView : MonoBehaviour
    {
        [Header("Canvas & Tema")]
        public MuseumUITheme theme;
        public Canvas canvas;

        [Header("Header Sessione")]
        public Button restartVisitButton;
        public TMP_Text restartVisitLabel;
        public Button backToTitleButton;
        public TMP_Text backToTitleLabel;

        [Header("Sezione Audio")]
        public Slider masterVolumeSlider;
        public TMP_Text masterVolumeValue;
        public Button ambientToggleButton;
        public Image ambientToggleDot;
        public TMP_Text ambientToggleLabel;
        public Button voiceToggleButton;
        public Image voiceToggleDot;
        public TMP_Text voiceToggleLabel;

        [Header("Sezione Microfono & Test")]
        public TMP_Text micCountLabel;
        public Button micDropdownButton;
        public TMP_Text micDropdownLabel;
        public RectTransform micDropdownChevron;
        public Button micRefreshButton;
        public GameObject micDropdownOverlay;
        public Button micDropdownBackdrop;
        public RectTransform micDropdownListContent;
        public Button micOptionTemplate;
        public Button micTestButton;
        public Image micTestDot;
        public TMP_Text micTestLabel;
        public Image micVuFill;
        public TMP_Text micVuStatusLabel;
        public TMP_Text micVuDbLabel;

        [Header("Sezione Rotazione")]
        public Button snap30Button;
        public Button snap45Button;
        public Button snap60Button;

        [Header("Sezione Servizi IA (sola lettura)")]
        public Image groqBadgeBg;
        public Image groqBadgeDot;
        public TMP_Text groqBadgeLabel;
        public Image azureBadgeBg;
        public Image azureBadgeDot;
        public TMP_Text azureBadgeLabel;
        public Button testConnectionButton;
        public TMP_Text testConnectionLabel;
        public TMP_Text aiDiagnosticLabel;

        [Header("Sezione Assistenza Visita")]
        public Button resetToolsButton;
        public Button recoverSpecimensButton;
        public Button replayTutorialButton;

        [Header("Footer Contestuale")]
        public Image footerBackground;
        public Image footerPillBg;
        public TMP_Text footerPillLabel;
        public TMP_Text footerFeedbackLabel;

        internal MuseumContextualFooter CreateFooter(string idleMessage) =>
            new(theme, footerBackground, footerPillBg, footerPillLabel, footerFeedbackLabel, idleMessage);

        public void SetVolumeDisplay(float normalized)
        {
            if (masterVolumeSlider)
                masterVolumeSlider.SetValueWithoutNotify(Mathf.Clamp01(normalized));
            if (masterVolumeValue)
                masterVolumeValue.text = $"{Mathf.RoundToInt(Mathf.Clamp01(normalized) * 100f)}%";
        }

        public void SetToggleVisual(Button button, Image dot, TMP_Text label, bool active, string onText, string offText)
        {
            if (label) label.text = active ? onText : offText;
            if (!theme) return;

            if (button) button.colors = active ? theme.CreateActiveToggleColors() : theme.CreateSecondaryColors();
            if (dot) dot.color = active ? theme.statusOk : theme.inkMuted;
            if (label) label.color = active ? theme.statusOkText : theme.inkMuted;
        }

        public void SetChoiceVisual(Button button, bool selected)
        {
            if (!button || !theme) return;
            button.colors = selected ? theme.CreatePrimaryColors() : theme.CreateSecondaryColors();
            var tmp = button.GetComponentInChildren<TMP_Text>();
            if (tmp) tmp.color = selected ? theme.inkPrimary : theme.inkMuted;
        }

        public void SetServiceBadge(Image bg, Image dot, TMP_Text label, ServiceBadgeState state, string text)
        {
            if (label) label.text = text;
            if (!theme) return;

            switch (state)
            {
                case ServiceBadgeState.Ready:
                    if (bg) bg.color = theme.statusOkBg;
                    if (dot) dot.color = theme.statusOk;
                    if (label) label.color = theme.statusOkText;
                    break;
                case ServiceBadgeState.OptionalMissing:
                    if (bg) bg.color = theme.statusWarnBg;
                    if (dot) dot.color = theme.statusWarn;
                    if (label) label.color = theme.accentSand;
                    break;
                default:
                    if (bg) bg.color = theme.statusErrorBg;
                    if (dot) dot.color = theme.statusError;
                    if (label) label.color = theme.inkPrimary;
                    break;
            }
        }

        public void SetHeaderConfirmVisual(Button button, TMP_Text label, bool confirming, string normalText, string confirmText)
        {
            if (label) label.text = confirming ? confirmText : normalText;
            if (!button || !theme) return;
            button.colors = confirming ? theme.CreateDangerColors() : theme.CreateQuietHeaderColors();
        }

        public void SetMicDropdownOpen(bool open)
        {
            if (micDropdownOverlay)
                micDropdownOverlay.SetActive(open);
            if (micDropdownChevron)
                micDropdownChevron.localEulerAngles = new Vector3(0f, 0f, open ? 180f : 0f);
        }

        public void SetMicTestVisual(bool recording, float normalizedLevel, string statusText, string readoutText,
            bool isOk = false, bool isError = false)
        {
            if (micTestLabel)
                micTestLabel.text = recording ? "Stop test" : "Test microfono";
            if (micVuStatusLabel)
                micVuStatusLabel.text = statusText ?? string.Empty;
            if (micVuDbLabel)
                micVuDbLabel.text = readoutText ?? "--";

            if (micVuFill)
            {
                var rt = micVuFill.rectTransform;
                float clamped = Mathf.Clamp01(normalizedLevel);
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(clamped, 1f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                if (theme)
                {
                    micVuFill.color = clamped > 0.78f
                        ? theme.accentTerracotta
                        : (clamped > 0.45f ? theme.accentSand : theme.statusOk);
                }
            }

            if (!theme) return;

            if (micTestButton)
                micTestButton.colors = recording ? theme.CreateDangerColors() : theme.CreateSecondaryColors();
            if (micTestDot)
                micTestDot.color = recording ? new Color(1f, 0.42f, 0.34f, 1f) : theme.accentTerracotta;
            if (micVuStatusLabel)
            {
                micVuStatusLabel.color = isError
                    ? theme.statusError
                    : (isOk ? theme.statusOkText : (recording ? theme.accentSand : theme.inkMuted));
            }
        }

        public void SetDiagnosticText(string message, bool isError = false, bool isSuccess = false)
        {
            if (!aiDiagnosticLabel) return;
            aiDiagnosticLabel.text = message ?? string.Empty;
            if (!theme) return;
            aiDiagnosticLabel.color = isError ? theme.statusError : (isSuccess ? theme.statusOkText : theme.inkMuted);
        }
    }
}
