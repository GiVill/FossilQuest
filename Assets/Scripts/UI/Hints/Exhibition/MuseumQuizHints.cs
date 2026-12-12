using System.Collections.Generic;
using FossilAR.Analysis;
using FossilAR.Exhibition;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.UI.Hints
{
    // Sceglie il messaggio da mostrare accanto alla teca in base allo stato del quiz.
    internal sealed class MuseumQuizHints
    {
        private const float SpecimenHintRadius = 0.36f;
        private const float SpecimenHintVerticalOffset = 0.24f;
        private const float LabelHintVerticalOffset = 0.19f;
        private const float LabelCardHoverVerticalOffset = 0.14f;
        private const float LabelSlotHintVerticalOffset = 0.16f;

        private readonly MuseumLabelQuiz quiz;
        private readonly FossilAnalysisController scanner;
        private readonly Transform specimenMount;
        private readonly Transform labelMount;
        private readonly Transform[] labelSpawns;
        private readonly IReadOnlyList<MuseumLabelCard> cards;
        private float labelHintHideAt;
        private string labelHintText;
        private float labelHintAlpha = 1f;
        private bool labelHintCounted;
        private MuseumLabelCard hoveredLabelCard;
        private Transform cachedEye;

        internal MuseumQuizHints(MuseumLabelQuiz quiz, FossilAnalysisController scanner, Transform specimenMount, Transform labelMount,
            Transform[] labelSpawns, IReadOnlyList<MuseumLabelCard> cards)
        {
            this.quiz = quiz;
            this.scanner = scanner;
            this.specimenMount = specimenMount;
            this.labelMount = labelMount;
            this.labelSpawns = labelSpawns;
            this.cards = cards;
        }

        internal void BeginLabelHover(MuseumLabelCard card) => hoveredLabelCard = card;

        internal void EndLabelHover(MuseumLabelCard card)
        {
            if (ReferenceEquals(hoveredLabelCard, card))
                hoveredLabelCard = null;
        }

        internal void ClearLabelHover() => hoveredLabelCard = null;

        internal void Reset()
        {
            labelHintHideAt = 0f;
            ClearLabelHover();
        }

        // Mostra l'invito a scegliere solo dopo che sono comparse le targhette.
        internal void StartLabelChoice()
        {
            if (HintManager.TryGetLabelQuizHint(out var hintText, out var hintDuration, out var hintAlpha))
            {
                labelHintText = hintText;
                labelHintAlpha = hintAlpha;
                labelHintHideAt = Time.unscaledTime + hintDuration;
                labelHintCounted = false;
            }
            else
            {
                labelHintHideAt = 0f;
            }
        }

        // Prima del deposito guida il reperto verso la teca, poi aiuta a scegliere e inserire la targhetta.
        internal void Update(bool specimenDeposited, bool completed, XRGrabInteractable previewOwner)
        {
            if (!scanner || !scanner.resultUI || scanner.resultUI.IsVisible || HintManager.IsAnalysisPanelOpen || completed)
                return;

            var eye = ResolveEye();
            if (!eye)
                return;

            if (specimenDeposited)
                UpdateLabelInteractionHints(eye);
            else
                UpdateSpecimenApproachHint(eye, previewOwner);
        }

        private void UpdateSpecimenApproachHint(Transform eye, XRGrabInteractable previewOwner)
        {
            if (!specimenMount || (quiz.Progress && quiz.Progress.IsExhibited(quiz.SocketId)))
                return;

            Vector3 mountPos = specimenMount.position;

            // Il reperto è già in posizione nella teca. Invita a rilasciarlo.
            if (previewOwner && previewOwner.isSelected)
            {
                HintManager.GetExhibitPlaceCue(out var placeText, out var placeAlpha);
                HintManager.SubmitStationHint(
                    quiz,
                    ContextualHintPriority.StationAction,
                    mountPos + Vector3.up * SpecimenHintVerticalOffset,
                    eye,
                    badge: "GRIP",
                    message: placeText,
                    tone: ContextualHintTone.Positive,
                    maxAlpha: placeAlpha,
                    gripReleaseInteractor: previewOwner.interactorsSelecting[0]);
                return;
            }

            float maxDistSq = SpecimenHintRadius * SpecimenHintRadius;

            var hands = quiz.PlayerHands;
            for (int h = 0; h < hands.Count; h++)
            {
                var hand = hands[h];
                if (!hand || !hand.hasSelection)
                    continue;

                var selected = hand.interactablesSelected;
                for (int s = 0; s < selected.Count; s++)
                {
                    if (selected[s] is not XRGrabInteractable grab || !grab)
                        continue;

                    if (DistanceSqToGrab(grab, mountPos) > maxDistSq)
                        continue;

                    var issue = quiz.GetSpecimenIssue(grab);
                    if (issue != MuseumLabelQuiz.SpecimenIssue.NeedsAnalysis &&
                        issue != MuseumLabelQuiz.SpecimenIssue.WrongCase)
                        continue;

                    bool needsAnalysis = issue == MuseumLabelQuiz.SpecimenIssue.NeedsAnalysis;
                    HintManager.SubmitStationHint(
                        quiz,
                        ContextualHintPriority.StationBlocker,
                        mountPos + Vector3.up * SpecimenHintVerticalOffset,
                        eye,
                        badge: needsAnalysis ? "A" : "!",
                        message: needsAnalysis ? "Analizza prima il reperto" : "Questa teca è per un altro reperto",
                        tone: needsAnalysis ? ContextualHintTone.Accent : ContextualHintTone.Warn,
                        maxAlpha: needsAnalysis ? 1f : .90f);
                    return;
                }
            }
        }

        private void UpdateLabelInteractionHints(Transform eye)
        {
            // Se la targhetta è sopra l'alloggiamento, invita a rilasciarla.
            if (hoveredLabelCard && hoveredLabelCard.IsReady && hoveredLabelCard.IsSelected)
            {
                labelHintHideAt = 0f;
                HintManager.GetLabelReleaseCue(out var releaseText, out var releaseAlpha);
                Vector3 slotAnchor = (labelMount ? labelMount.position : quiz.transform.position) + Vector3.up * LabelSlotHintVerticalOffset;
                HintManager.SubmitStationHint(
                    quiz,
                    ContextualHintPriority.StationAction,
                    slotAnchor,
                    eye,
                    badge: "GRIP",
                    message: releaseText,
                    tone: ContextualHintTone.Positive,
                    maxAlpha: releaseAlpha,
                    gripReleaseInteractor: hoveredLabelCard.SelectingInteractor);
                return;
            }

            // Con una targhetta in mano, sostituisce l'invito a scegliere con la guida verso la teca.
            MuseumLabelCard heldCard = null;
            MuseumLabelCard hoveredCard = null;
            for (int i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                if (!card) continue;
                if (card.IsSelected)
                {
                    heldCard = card;
                    break;
                }
                if (!hoveredCard && card.IsHoveredByPlayer)
                    hoveredCard = card;
            }

            if (heldCard)
            {
                labelHintHideAt = 0f;
                if (HintManager.ShouldShowLabelCarryGuidance())
                {
                    Vector3 slotAnchor = (labelMount ? labelMount.position : quiz.transform.position) + Vector3.up * LabelSlotHintVerticalOffset;
                    HintManager.SubmitStationHint(
                        quiz,
                        ContextualHintPriority.StationGuidance,
                        slotAnchor,
                        eye,
                        badge: "GRIP",
                        message: "Avvicina alla teca e rilascia",
                        tone: ContextualHintTone.Neutral,
                        maxAlpha: 0.90f,
                        suppressWhenTutorialLabelQuiz: true);
                }
                return;
            }

            // Indica come prendere la targhetta che il giocatore sta puntando.
            if (hoveredCard)
            {
                HintManager.GetLabelGrabCue(out var grabText, out var grabAlpha);
                Vector3 cardAnchor = hoveredCard.transform.position + Vector3.up * LabelCardHoverVerticalOffset;
                HintManager.SubmitStationHint(
                    quiz,
                    ContextualHintPriority.StationAction,
                    cardAnchor,
                    eye,
                    badge: "GRIP",
                    message: grabText,
                    tone: ContextualHintTone.Accent,
                    maxAlpha: grabAlpha);
                return;
            }

            // Mostra l'invito iniziale finché il giocatore non interagisce con le targhette.
            if (labelHintHideAt > 0f)
                UpdateLabelChoiceHint(eye);
        }

        private void UpdateLabelChoiceHint(Transform eye)
        {
            if (Time.unscaledTime >= labelHintHideAt)
            {
                labelHintHideAt = 0f;
                return;
            }

            Vector3 anchor = ComputeLabelHintAnchor();
            HintManager.SubmitStationHint(
                quiz,
                ContextualHintPriority.StationGuidance,
                anchor,
                eye,
                badge: "GRIP",
                message: labelHintText,
                tone: ContextualHintTone.Neutral,
                maxAlpha: labelHintAlpha,
                suppressWhenTutorialLabelQuiz: true,
                onShown: HandleLabelHintShown);
        }

        private void HandleLabelHintShown()
        {
            if (labelHintCounted)
                return;
            labelHintCounted = true;
            HintManager.RecordLabelQuizHintShown();
        }

        private Vector3 ComputeLabelHintAnchor()
        {
            if (labelSpawns != null && labelSpawns.Length > 0)
            {
                Vector3 sum = Vector3.zero;
                int count = 0;
                for (int i = 0; i < labelSpawns.Length; i++)
                {
                    if (!labelSpawns[i]) continue;
                    sum += labelSpawns[i].position;
                    count++;
                }
                if (count > 0)
                    return (sum / count) + Vector3.up * LabelHintVerticalOffset;
            }

            return (labelMount ? labelMount.position : quiz.transform.position) + Vector3.up * LabelHintVerticalOffset;
        }

        private Transform ResolveEye()
        {
            if (scanner && scanner.resultUI && scanner.resultUI.centerEye)
                return scanner.resultUI.centerEye;
            return HintVisuals.ResolveEye(ref cachedEye);
        }

        private static float DistanceSqToGrab(XRGrabInteractable grab, Vector3 point)
        {
            float bestSq = float.PositiveInfinity;
            var colliders = grab.colliders;
            for (int i = 0; i < colliders.Count; i++)
            {
                var col = colliders[i];
                if (!col || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy)
                    continue;

                Vector3 closest = SupportsExactClosestPoint(col) ? col.ClosestPoint(point) : col.bounds.ClosestPoint(point);
                float sq = (closest - point).sqrMagnitude;
                if (sq < bestSq)
                    bestSq = sq;
            }

            if (float.IsPositiveInfinity(bestSq))
                bestSq = (grab.transform.position - point).sqrMagnitude;

            return bestSq;
        }

        private static bool SupportsExactClosestPoint(Collider col) =>
            col is BoxCollider or SphereCollider or CapsuleCollider ||
            (col is MeshCollider mesh && mesh.convex);
    }
}
