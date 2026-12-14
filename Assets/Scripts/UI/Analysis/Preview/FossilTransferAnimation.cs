using System;
using FossilAR.Analysis;
using UnityEngine;

namespace FossilAR.UI.Analysis
{
    /// <summary>Anima una copia delle mesh dalla mano alla cornice del pannello.</summary>
    internal sealed class FossilTransferAnimation : IDisposable
    {
        const float LayoutWaitSeconds = 2f;
        readonly Transform copy;
        readonly Vector3 startPosition, startScale;
        readonly Quaternion startRotation;
        readonly FossilPreviewRenderer model;
        readonly FossilAnalysisSettings settings;
        readonly float createdAt;
        float startedAt = -1;

        public bool LayoutWaitExpired => Time.unscaledTime - createdAt >= LayoutWaitSeconds;

        public FossilTransferAnimation(FossilPreviewRenderer model, Transform source, FossilAnalysisSettings settings)
        {
            this.model = model;
            this.settings = settings;
            copy = model.CreateTransferCopy(source.gameObject.layer);
            startPosition = source.TransformPoint(model.SourceLocalCenter);
            startRotation = source.rotation;
            startScale = Vector3.one * model.SourceSize;
            copy.SetPositionAndRotation(startPosition, startRotation);
            copy.localScale = startScale;
            createdAt = Time.unscaledTime;
        }
        // Restituisce true quando la copia raggiunge la cornice.
        public bool AdvanceAnimation(Vector3 center, float side, Quaternion frameRotation, Vector3? eyePosition)
        {
            if (startedAt < 0) startedAt = Time.unscaledTime;
            float t = Mathf.Clamp01((Time.unscaledTime - startedAt) / Mathf.Max(.1f, settings.transferDuration));
            float eased = Mathf.Clamp01(settings.transferEase.Evaluate(t));
            float targetSize = side / (2 * model.OrthographicSize);
            // Tiene la copia davanti al pannello finché appare la texture dell'anteprima.
            float front = side * .42f + .015f;
            var target = center - (frameRotation * Vector3.forward) * front;
            if (eyePosition is Vector3 eye)
                targetSize *= Vector3.Distance(target, eye) / Mathf.Max(.1f, Vector3.Distance(center, eye));
            copy.position = Vector3.Lerp(startPosition, target, eased) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * settings.transferArc);
            copy.rotation = Quaternion.Slerp(startRotation, frameRotation * model.InitialRotation, eased);
            copy.localScale = Vector3.Lerp(startScale, Vector3.one * targetSize, eased);
            return t >= 1;
        }
        public void Dispose()
        {
            if (!copy) return;
            copy.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(copy.gameObject);
        }
    }
}
