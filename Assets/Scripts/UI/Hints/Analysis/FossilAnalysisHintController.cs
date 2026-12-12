using System;
using FossilAR.Analysis;
using FossilAR.Locomotion;
using FossilAR.UI.Analysis;
using FossilAR.UI.Shared;
using UnityEngine;
using UnityEngine.XR;

namespace FossilAR.UI.Hints
{
    internal sealed class FossilAnalysisHintController : IDisposable
    {
        private const string UnanalyzedHighlightSource = "fossil_analysis_ready";

        private readonly FossilAnalysisController scanner;
        private FossilAnalysisHintView hint;
        private IFossilAnalysisTarget lastHintTarget;
        private bool lastHintAnalysed;
        private float hintTargetHeldSince;
        private bool isHighlightingAnalyzeButton;

        internal FossilAnalysisHintController(FossilAnalysisController scanner) => this.scanner = scanner;

        // Mostra il suggerimento adatto al reperto in mano e illumina A quando serve analizzarlo.
        internal void Update()
        {
            var presentation = scanner.presentation;
            var eye = scanner.resultUI.centerEye;
            var target = scanner.FindHeld(out var hand);
            if (target != null)
            {
                bool analysed = target.Dialogue.HasIntroduction;
                if (!ReferenceEquals(lastHintTarget, target) || lastHintAnalysed != analysed)
                {
                    lastHintTarget = target;
                    lastHintAnalysed = analysed;
                    hintTargetHeldSince = Time.unscaledTime;
                }

                UpdateAnalyzeButtonHighlight(!analysed);

                float heldSeconds = Time.unscaledTime - hintTargetHeldSince;
                if (HintManager.EvaluateFossilAnalysisHint(
                        analysed,
                        heldSeconds,
                        presentation.analyseHint,
                        presentation.reviewedHint,
                        out var labelText,
                        out var maxAlpha))
                {
                    hint ??= new FossilAnalysisHintView(presentation);
                    HintManager.SubmitFossilHint(
                        hint,
                        ContextualHintPriority.FossilAnalysis,
                        hand.transform,
                        eye,
                        isDirty: false,
                        analysed: analysed,
                        cleanProgress: 1f,
                        labelText: labelText,
                        maxAlpha: maxAlpha);
                }
            }
            else
            {
                lastHintTarget = null;
                ClearAnalyzeButtonHighlight();

                var dirty = scanner.FindHeldDirty(out var dirtyHand);
                if (dirty != null)
                {
                    hint ??= new FossilAnalysisHintView(presentation);
                    HintManager.GetDirtyFossilHintStyle(out var dirtyLabel, out var dirtyAlpha);
                    HintManager.SubmitFossilHint(
                        hint,
                        ContextualHintPriority.FossilCleaning,
                        dirtyHand.transform,
                        eye,
                        isDirty: true,
                        analysed: false,
                        cleanProgress: dirty.CleanProgress,
                        labelText: dirtyLabel,
                        maxAlpha: dirtyAlpha);
                }
            }
        }

        private void UpdateAnalyzeButtonHighlight(bool active)
        {
            if (active)
            {
                float intensity = HintManager.GetAnalyzeButtonHighlightIntensity();
                ControllerButtonHighlighter.SetHandHighlight(XRNode.RightHand, UnanalyzedHighlightSource, ControllerButtonMask.Primary, intensity);
                isHighlightingAnalyzeButton = true;
            }
            else
            {
                ClearAnalyzeButtonHighlight();
            }
        }

        private void ClearAnalyzeButtonHighlight()
        {
            if (!isHighlightingAnalyzeButton) return;
            ControllerButtonHighlighter.SetHandHighlight(XRNode.RightHand, UnanalyzedHighlightSource, ControllerButtonMask.None);
            isHighlightingAnalyzeButton = false;
        }

        // Nasconde gli aiuti del reperto mentre il pannello è aperto.
        internal void Hide()
        {
            ClearAnalyzeButtonHighlight();
            lastHintTarget = null;
            HintManager.ClearFossilHint(hint);
        }

        public void Dispose()
        {
            Hide();
            hint?.Dispose();
            hint = null;
        }
    }
}
