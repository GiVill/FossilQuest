using System;
using UnityEngine;

namespace FossilAR.UI.Shared
{
    internal enum VisitAction
    {
        Restart,
        ReturnToTitle
    }

    /// <summary>Conferma una sola azione alla volta con due pressioni entro quattro secondi.</summary>
    internal sealed class VisitActionConfirmation
    {
        private const float TimeoutSeconds = 4f;
        private readonly Action<VisitAction, bool> updateButton;
        private readonly MuseumContextualFooter footer;
        private VisitAction? pendingAction;
        private float expiresAt;

        public VisitActionConfirmation(Action<VisitAction, bool> updateButton, MuseumContextualFooter footer)
        {
            this.updateButton = updateButton;
            this.footer = footer;
            updateButton(VisitAction.Restart, false);
            updateButton(VisitAction.ReturnToTitle, false);
        }

        public bool TryConfirm(VisitAction action)
        {
            float now = Time.unscaledTime;
            bool confirmed = pendingAction == action && now < expiresAt;
            Clear();
            if (confirmed) return true;

            pendingAction = action;
            expiresAt = now + TimeoutSeconds;
            updateButton(action, true);
            MuseumUIAudio.PlayError();
            footer?.ShowFeedback(action == VisitAction.Restart
                ? "Premi di nuovo per ricominciare la visita da zero."
                : "Premi di nuovo per tornare alla schermata iniziale.", isWarning: true, duration: TimeoutSeconds);
            return false;
        }

        public void Update(float now)
        {
            if (pendingAction.HasValue && now >= expiresAt) Clear();
        }

        public void Clear()
        {
            if (!pendingAction.HasValue) return;
            updateButton(pendingAction.Value, false);
            pendingAction = null;
        }
    }
}
