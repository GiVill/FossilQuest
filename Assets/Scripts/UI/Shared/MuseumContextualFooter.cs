using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FossilAR.UI.Shared
{
    /// <summary>Mostra l'aiuto del controllo puntato e dà la precedenza ai messaggi delle azioni.</summary>
    internal sealed class MuseumContextualFooter
    {
        private enum Mode { Idle, HoverHelp, Confirm, Warning }

        public const float DefaultFeedbackSeconds = 2.6f;

        private readonly MuseumUITheme theme;
        private readonly Image background;
        private readonly Image badgeBackground;
        private readonly TMP_Text badgeLabel;
        private readonly TMP_Text messageLabel;
        private readonly HashSet<UIHoverHelp> hoverHelpers = new();
        private string idleMessage;
        private UIHoverHelp activeHover;
        private string hoverMessage;
        private float? feedbackUntil;

        public MuseumContextualFooter(MuseumUITheme theme, Image background, Image badgeBackground,
            TMP_Text badgeLabel, TMP_Text messageLabel, string idleMessage)
        {
            this.theme = theme;
            this.background = background;
            this.badgeBackground = badgeBackground;
            this.badgeLabel = badgeLabel;
            this.messageLabel = messageLabel;
            this.idleMessage = idleMessage;
        }

        public void Bind(Transform root)
        {
            foreach (var helper in root.GetComponentsInChildren<UIHoverHelp>(true))
                Register(helper);
        }

        public void Register(UIHoverHelp helper)
        {
            if (!helper || !hoverHelpers.Add(helper)) return;
            helper.HoverEntered += OnHoverEntered;
            helper.HoverExited += OnHoverExited;
        }

        public void Unregister(UIHoverHelp helper)
        {
            if (!helper || !hoverHelpers.Remove(helper)) return;
            helper.HoverEntered -= OnHoverEntered;
            helper.HoverExited -= OnHoverExited;
            OnHoverExited(helper);
        }

        public void Unbind()
        {
            foreach (var helper in hoverHelpers)
            {
                if (!helper) continue;
                helper.HoverEntered -= OnHoverEntered;
                helper.HoverExited -= OnHoverExited;
            }
            hoverHelpers.Clear();
            Reset(idleMessage);
        }

        public void Reset(string message)
        {
            idleMessage = message;
            activeHover = null;
            hoverMessage = null;
            feedbackUntil = null;
            RenderContext();
        }

        public void ShowFeedback(string message, bool isWarning = false, float duration = DefaultFeedbackSeconds)
        {
            feedbackUntil = Time.unscaledTime + duration;
            Render(isWarning ? Mode.Warning : Mode.Confirm, message);
        }

        public void Update(float now)
        {
            if (!feedbackUntil.HasValue || now < feedbackUntil.Value) return;
            feedbackUntil = null;
            RenderContext();
        }

        private void OnHoverEntered(UIHoverHelp source, string message)
        {
            activeHover = source;
            hoverMessage = message;
            if (!feedbackUntil.HasValue) RenderContext();
        }

        private void OnHoverExited(UIHoverHelp source)
        {
            if (activeHover != source) return;
            activeHover = null;
            hoverMessage = null;
            if (!feedbackUntil.HasValue) RenderContext();
        }

        private void RenderContext()
        {
            if (string.IsNullOrWhiteSpace(hoverMessage))
                Render(Mode.Idle, idleMessage);
            else
                Render(Mode.HoverHelp, hoverMessage);
        }

        private void Render(Mode mode, string message)
        {
            if (messageLabel) messageLabel.text = message ?? string.Empty;
            if (!theme) return;

            (string Badge, Color Background, Color BadgeBackground, Color BadgeText, Color MessageText) style = mode switch
            {
                Mode.HoverHelp => ("INFO", new Color(.118f, .086f, .071f, .98f),
                    new Color(.32f, .21f, .16f, 1f), theme.accentTerracottaHover, theme.inkPrimary),
                Mode.Confirm => ("OK", new Color(.095f, .114f, .071f, .98f),
                    theme.statusOkBg, theme.statusOkText, theme.statusOkText),
                Mode.Warning => ("AVVISO", new Color(.180f, .095f, .080f, .98f),
                    theme.statusErrorBg, theme.accentTerracottaHover, theme.accentTerracottaHover),
                _ => ("PRONTO", theme.surfaceInset, new Color(.18f, .14f, .11f, 1f),
                    theme.accentSand, theme.accentSand)
            };

            if (background) background.color = style.Background;
            if (badgeBackground) badgeBackground.color = style.BadgeBackground;
            if (badgeLabel)
            {
                badgeLabel.text = style.Badge;
                badgeLabel.color = style.BadgeText;
            }
            if (messageLabel) messageLabel.color = style.MessageText;
        }
    }
}
