using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>Native uGUI pointer/drag input, including tracked XR pointers.</summary>
public sealed class FossilModelViewport : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public Action<Vector2> Rotate;
    readonly HashSet<int> pointers = new HashSet<int>();
    int dragging = int.MinValue;
    Vector2 lastPoint;
    public bool IsHovered => pointers.Count > 0;
    public void OnPointerEnter(PointerEventData data) { pointers.Add(data.pointerId); }
    public void OnPointerExit(PointerEventData data) { pointers.Remove(data.pointerId); }
    public void OnBeginDrag(PointerEventData data)
    {
        if (dragging != int.MinValue || !LocalPoint(data, out lastPoint)) return;
        dragging = data.pointerId;
    }
    public void OnDrag(PointerEventData data)
    {
        if (dragging != data.pointerId || !LocalPoint(data, out var point)) return;
        var delta = point - lastPoint; lastPoint = point;
        Rotate?.Invoke(new Vector2(-delta.x, -delta.y) * .25f);
    }
    public void OnEndDrag(PointerEventData data) { if (dragging == data.pointerId) dragging = int.MinValue; }
    bool LocalPoint(PointerEventData data, out Vector2 point)
        => RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, data.position, data.pressEventCamera, out point);
    public void ResetPointer() { pointers.Clear(); dragging = int.MinValue; }
    void OnDisable() { ResetPointer(); }
}
