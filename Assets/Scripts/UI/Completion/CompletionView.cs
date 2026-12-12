using System;
using FossilAR.UI.Shared;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Completion
{
    /// <summary>Aggiorna il Canvas 3D del pannello finale e costruisce le righe dei crediti.</summary>
    [DisallowMultipleComponent]
    public sealed class CompletionView : MonoBehaviour
    {
        [Header("Canvas & Tema")]
        public MuseumUITheme theme;
        public Canvas canvas;
        public CanvasGroup visibility;
        public RectTransform panelRoot;

        [Header("Header e Navigazione")]
        public TMP_Text titleLabel;
        public Button creditsButton;
        public TMP_Text creditsButtonLabel;

        [Header("Contenitore Principale")]
        public GameObject mainContentRoot;

        [Header("Azioni Principali")]
        public Button restartVisitButton;
        public TMP_Text restartVisitLabel;
        public Button backToTitleButton;
        public TMP_Text backToTitleLabel;

        [Header("Sezione Crediti")]
        public GameObject creditsContentRoot;
        public ScrollRect creditsScrollRect;
        public RectTransform creditsScrollContent;

        [Header("Footer Contestuale")]
        public Image footerBackground;
        public Image footerPillBg;
        public TMP_Text footerPillLabel;
        public TMP_Text footerFeedbackLabel;

        internal MuseumContextualFooter CreateFooter(string idleMessage) =>
            new(theme, footerBackground, footerPillBg, footerPillLabel, footerFeedbackLabel, idleMessage);

        public void SetPanelVisible(bool active)
        {
            if (panelRoot)
                panelRoot.gameObject.SetActive(active);
        }

        public void SetRevealState(float alpha, float scaleFactor, bool allowInteraction)
        {
            float clampedAlpha = Mathf.Clamp01(alpha);
            if (visibility)
            {
                visibility.alpha = clampedAlpha;
                bool interactive = allowInteraction && clampedAlpha > 0.5f;
                visibility.interactable = interactive;
                visibility.blocksRaycasts = interactive;
            }

            if (panelRoot)
            {
                float safeScale = Mathf.Max(0.01f, scaleFactor);
                panelRoot.localScale = new Vector3(safeScale, safeScale, 1f);
            }
        }

        public void SetActionsInteractable(bool interactable)
        {
            if (restartVisitButton) restartVisitButton.interactable = interactable;
            if (backToTitleButton) backToTitleButton.interactable = interactable;
            if (creditsButton) creditsButton.interactable = interactable;
        }

        public void SetCreditsVisible(bool showCredits)
        {
            if (mainContentRoot)
                mainContentRoot.SetActive(!showCredits);
            if (creditsContentRoot)
                creditsContentRoot.SetActive(showCredits);

            if (creditsButtonLabel)
                creditsButtonLabel.text = showCredits ? "Indietro" : "Crediti";

            if (creditsButton && theme)
                creditsButton.colors = showCredits ? theme.CreateSecondaryColors() : theme.CreateQuietHeaderColors();

            if (showCredits && creditsScrollRect)
            {
                Canvas.ForceUpdateCanvases();
                if (creditsScrollContent)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(creditsScrollContent);
                creditsScrollRect.StopMovement();
                creditsScrollRect.verticalNormalizedPosition = 1f;
            }
        }

        // Credits.txt accetta intestazioni [SEZIONE], elenchi e paragrafi. Le righe con # sono commenti.
        internal void RenderCreditsFromText(string rawText)
        {
            if (!creditsScrollContent)
                return;

            ClearCreditsRows();

            TMP_FontAsset font = theme && theme.font ? theme.font : (titleLabel ? titleLabel.font : null);
            Color accentSand = theme ? theme.accentSand : new Color(0.878f, 0.745f, 0.592f, 1f);
            Color inkPrimary = theme ? theme.inkPrimary : new Color(0.961f, 0.925f, 0.878f, 1f);

            string source = string.IsNullOrWhiteSpace(rawText)
                ? "Nessun credito configurato in Credits.txt."
                : rawText;

            string[] lines = source.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            int createdCount = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("#", StringComparison.Ordinal))
                    continue;

                if (line.Length >= 3 && line[0] == '[' && line[line.Length - 1] == ']')
                {
                    string heading = line.Substring(1, line.Length - 2).Trim();
                    if (!string.IsNullOrEmpty(heading))
                    {
                        CreateCreditsHeadingRow(heading, font, accentSand, addTopGap: createdCount > 0);
                        createdCount++;
                    }
                    continue;
                }

                if (TryStripBulletPrefix(line, out string bulletBody))
                {
                    if (!string.IsNullOrEmpty(bulletBody))
                    {
                        CreateCreditsBulletRow(bulletBody, font, accentSand, inkPrimary);
                        createdCount++;
                    }
                    continue;
                }

                CreateCreditsParagraphRow(line, font, inkPrimary);
                createdCount++;
            }

            if (createdCount == 0)
                CreateCreditsParagraphRow("Nessun credito configurato in Credits.txt.", font, inkPrimary);
        }

        private void ClearCreditsRows()
        {
            for (int i = creditsScrollContent.childCount - 1; i >= 0; i--)
            {
                var child = creditsScrollContent.GetChild(i).gameObject;
                if (Application.isPlaying)
                {
                    // Destroy agisce a fine frame. Escludi subito la vecchia riga dal layout.
                    child.SetActive(false);
                    Destroy(child);
                }
                else
                    DestroyImmediate(child);
            }
        }

        private static bool TryStripBulletPrefix(string line, out string body)
        {
            if (line.StartsWith("- ", StringComparison.Ordinal) ||
                line.StartsWith("* ", StringComparison.Ordinal) ||
                line.StartsWith("\u2022 ", StringComparison.Ordinal))
            {
                body = line.Substring(2).Trim();
                return true;
            }

            if (line.StartsWith("\u2022", StringComparison.Ordinal))
            {
                body = line.Substring(1).Trim();
                return true;
            }

            body = null;
            return false;
        }

        private void CreateCreditsHeadingRow(string text, TMP_FontAsset font, Color color, bool addTopGap)
        {
            var row = CreateUiRect("Section_" + text, creditsScrollContent);
            var vlg = row.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(0, 0, addTopGap ? 10 : 0, 2);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var tmp = CreateCreditsText("Heading", row, font, 18f, FontStyles.Bold, color, TextWrappingModes.NoWrap);
            tmp.characterSpacing = 2.2f;
            tmp.text = text;
        }

        private void CreateCreditsBulletRow(string text, TMP_FontAsset font, Color bulletColor, Color textColor)
        {
            var row = CreateUiRect("Item", creditsScrollContent);
            var hlg = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(6, 0, 0, 0);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.UpperLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var bullet = CreateCreditsText("Bullet", row, font, 22f, FontStyles.Bold, bulletColor, TextWrappingModes.NoWrap);
            bullet.text = "\u2022";
            var bulletLayout = bullet.gameObject.AddComponent<LayoutElement>();
            bulletLayout.minWidth = 14f;
            bulletLayout.preferredWidth = 14f;
            bulletLayout.flexibleWidth = 0f;

            var body = CreateCreditsText("Text", row, font, 22f, FontStyles.Normal, textColor, TextWrappingModes.Normal);
            body.lineSpacing = 4f;
            body.text = text;
            var bodyLayout = body.gameObject.AddComponent<LayoutElement>();
            bodyLayout.flexibleWidth = 1f;
        }

        private void CreateCreditsParagraphRow(string text, TMP_FontAsset font, Color textColor)
        {
            var body = CreateCreditsText("Paragraph", creditsScrollContent, font, 22f, FontStyles.Normal, textColor, TextWrappingModes.Normal);
            body.lineSpacing = 4f;
            body.text = text;
        }

        private static RectTransform CreateUiRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static TextMeshProUGUI CreateCreditsText(
            string name,
            Transform parent,
            TMP_FontAsset font,
            float size,
            FontStyles style,
            Color color,
            TextWrappingModes wrapping)
        {
            var rt = CreateUiRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font) tmp.font = font;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.enableAutoSizing = false;
            tmp.extraPadding = true;
            tmp.richText = false;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = wrapping;
            return tmp;
        }

        public void SetConfirmVisual(
            Button button,
            TMP_Text label,
            bool confirming,
            bool isPrimary,
            string normalText,
            string confirmText)
        {
            if (label)
                label.text = confirming ? confirmText : normalText;

            if (!theme)
                return;

            if (button)
            {
                button.colors = confirming
                    ? theme.CreateDangerColors()
                    : (isPrimary ? theme.CreatePrimaryColors() : theme.CreateSecondaryColors());
            }

            if (label)
                label.color = theme.inkPrimary;
        }
    }
}
