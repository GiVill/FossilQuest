using System;
using FossilAR.Analysis;
using UnityEngine;

namespace FossilAR.UI.Analysis
{
    /// <summary>Anima una copia delle mesh dalla mano alla cornice del pannello.</summary>
    public sealed class FossilTransferAnimation : IDisposable
    {
        readonly Transform copy;
        readonly Vector3 startPosition, startScale;
        readonly Quaternion startRotation;
        readonly FossilPreviewRenderer model;
        readonly FossilAnalysisSettings settings;
        readonly float createdAt;
        float startedAt = -1;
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
        public bool AdvanceAnimation(AnalysisPanel panel)
        {
            if (!panel.TryGetModelFrame(out var center, out float side))
            {
                if (Time.unscaledTime - createdAt > 2) throw new InvalidOperationException("Il pannello non ha completato il layout.");
                return false;
            }
            if (startedAt < 0) startedAt = Time.unscaledTime;
            float t = Mathf.Clamp01((Time.unscaledTime - startedAt) / Mathf.Max(.1f, settings.transferDuration));
            float eased = Mathf.Clamp01(settings.transferEase.Evaluate(t));
            float targetSize = side / (2 * model.OrthographicSize);
            // Tiene la copia davanti al pannello finché appare la texture dell'anteprima.
            float front = side * .42f + .015f;
            var target = center - panel.transform.forward * front;
            if (panel.centerEye)
                targetSize *= Vector3.Distance(target, panel.centerEye.position) / Mathf.Max(.1f, Vector3.Distance(center, panel.centerEye.position));
            copy.position = Vector3.Lerp(startPosition, target, eased) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * settings.transferArc);
            copy.rotation = Quaternion.Slerp(startRotation, panel.transform.rotation * model.InitialRotation, eased);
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
