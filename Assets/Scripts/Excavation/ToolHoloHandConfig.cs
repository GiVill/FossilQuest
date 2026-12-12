using UnityEngine;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Shared configuration for the 3D Touch Plus controller button highlighter material.
    /// Placed under Assets/Resources/Excavation so Unity includes the material in Quest builds.
    /// </summary>
    [CreateAssetMenu(menuName = "FossilAR/Tool Holo Hand Config", fileName = "ToolHoloHandConfig")]
    public sealed class ToolHoloHandConfig : ScriptableObject
    {
        public const string ResourcePath = "Excavation/ToolHoloHandConfig";

        [Header("Materiale evidenziazione tasti controller (URP Fresnel)")]
        [SerializeField] private Material buttonHighlightMaterial;

        private static ToolHoloHandConfig cached;

        public Material ButtonHighlightMaterial => buttonHighlightMaterial;

        public static ToolHoloHandConfig LoadDefault()
        {
            if (!cached)
                cached = Resources.Load<ToolHoloHandConfig>(ResourcePath);
            return cached;
        }
    }
}
