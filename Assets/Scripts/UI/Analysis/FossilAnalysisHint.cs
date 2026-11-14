using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>A small, non-interactive world-space hint; exists only for the scanner session.</summary>
public sealed class FossilAnalysisHint : IDisposable
{
    GameObject root;
    TextMeshProUGUI label;
    readonly FossilAnalysisSettings settings;
    public bool IsVisible => root && root.activeSelf;
    public FossilAnalysisHint(FossilAnalysisSettings settings)
    {
        this.settings = settings;
        root = new GameObject("AnalysisHint_Runtime", typeof(RectTransform), typeof(Canvas)); root.layer = 2;
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        root.transform.localScale = Vector3.one * .001f;
        var rect = root.GetComponent<RectTransform>(); rect.sizeDelta = settings.hintSize * 1000;
        var back = new GameObject("Background", typeof(RectTransform), typeof(Image)); back.layer = 2;
        back.transform.SetParent(root.transform, false);
        var background = back.GetComponent<Image>(); background.color = settings.hintBackground; background.raycastTarget = false;
        Stretch(back.GetComponent<RectTransform>(), 0);
        var text = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI)); text.layer = 2;
        text.transform.SetParent(root.transform, false); Stretch(text.GetComponent<RectTransform>(), 10);
        label = text.GetComponent<TextMeshProUGUI>(); label.font = settings.hintFont;
        label.fontSize = settings.hintFontSize; label.color = settings.hintTextColor;
        label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false; label.richText = false;
        root.SetActive(false);
    }
    static void Stretch(RectTransform rect, float padding)
    { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = Vector2.one * padding; rect.offsetMax = Vector2.one * -padding; }
    public void Show(Transform hand, Transform eye, bool analysed)
    {
        if (!hand || !eye) { Hide(); return; }
        var position = hand.position + eye.rotation * settings.hintOffset;
        var delta = position - eye.position;
        if (delta.magnitude < .4f) position = eye.position + (delta.sqrMagnitude > .001f ? delta.normalized : eye.forward) * .4f;
        root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(position - eye.position, Vector3.up));
        label.text = analysed ? settings.reviewedHint : settings.analyseHint; root.SetActive(true);
    }
    public void Hide() { if (root) root.SetActive(false); }
    public void Dispose() { if (root) { root.SetActive(false); UnityEngine.Object.Destroy(root); } root = null; }
}
