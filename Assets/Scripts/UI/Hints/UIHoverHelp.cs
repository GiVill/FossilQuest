using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FossilAR.UI.Shared
{
    /// <summary>
    /// Broadcasts contextual help text when pointed at by an XR ray or mouse cursor,
    /// enabling clean hover-to-footer descriptions on World Space panels.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIHoverHelp : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        [TextArea(1, 3)]
        [SerializeField] private string helpText;

        private bool isHovered;

        public string HelpText
        {
            get => helpText;
            set => helpText = value;
        }

        public event Action<UIHoverHelp, string> HoverEntered;
        public event Action<UIHoverHelp> HoverExited;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (string.IsNullOrWhiteSpace(helpText)) return;
            isHovered = true;
            HoverEntered?.Invoke(this, helpText);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!isHovered) return;
            isHovered = false;
            HoverExited?.Invoke(this);
        }

        private void OnDisable()
        {
            if (!isHovered) return;
            isHovered = false;
            HoverExited?.Invoke(this);
        }
    }
}
