using System;
using System.Collections.Generic;
using FossilAR.Excavation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FossilAR.Locomotion
{
    [Flags]
    public enum ControllerButtonMask
    {
        None = 0,
        Grip = 1 << 0,
        Thumbstick = 1 << 2,
        Primary = 1 << 3 // A (destra) / X (sinistra)
    }

    // Riunisce gli hint dei pulsanti e accende le relative mesh sul modello Touch Plus.
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class ControllerButtonHighlighter : MonoBehaviour
    {
        private const int IgnoreRaycastLayer = 2;
        private const float PulseSpeed = 5.4f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");

        private static readonly Color BaseGlowColor = new Color(1.00f, 0.52f, 0.18f, 0.80f);  // Vivid warm terracotta/amber
        private static readonly Color RimGlowColor = new Color(1.00f, 0.90f, 0.58f, 1.00f);   // Bright sand rim

        private static readonly ControllerButtonMask[] SingleButtons =
        {
            ControllerButtonMask.Grip,
            ControllerButtonMask.Thumbstick,
            ControllerButtonMask.Primary
        };

        private static readonly Dictionary<XRNode, ControllerButtonHighlighter> Registry = new();
        private static ControllerButtonHighlighter placementHand;

        private XRNode hand;
        private Transform visualRoot;
        private SkinnedMeshRenderer sourceRenderer;
        private Material highlightMaterial;
        private bool ownsMaterial;
        private MaterialPropertyBlock propertyBlock;

        private readonly Dictionary<string, HighlightEntry> sources = new();
        private readonly Dictionary<ControllerButtonMask, ButtonOverlay> overlays = new();
        private readonly float[] buttonIntensities = new float[SingleButtons.Length];
        private ControllerButtonMask activeMask;
        private bool suppressed;

        internal Transform VisualRoot => visualRoot;

        private readonly struct HighlightEntry
        {
            public readonly ControllerButtonMask Buttons;
            public readonly float Intensity;

            public HighlightEntry(ControllerButtonMask buttons, float intensity)
            {
                Buttons = buttons;
                Intensity = intensity;
            }
        }

        private sealed class ButtonOverlay
        {
            public GameObject Root;
            public Renderer Renderer;
            public Mesh GeneratedMesh;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            Registry.Clear();
            placementHand = null;
        }

        public static ControllerButtonHighlighter Attach(GameObject host, XRNode handNode, Transform visual)
        {
            if (!host || !visual)
                return null;

            var highlighter = host.GetComponent<ControllerButtonHighlighter>();
            if (!highlighter)
                highlighter = host.AddComponent<ControllerButtonHighlighter>();
            highlighter.Initialize(handNode, visual);
            return highlighter;
        }

        // Usa l'evidenziatore registrato o trova il modello se il rig deve ancora inizializzarsi.
        private static bool TryGet(XRNode handNode, out ControllerButtonHighlighter highlighter)
        {
            if (Registry.TryGetValue(handNode, out highlighter) && highlighter)
                return true;

            foreach (var anim in FindObjectsByType<TouchPlusControllerAnimation>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (anim && anim.Hand == handNode && anim.Visual)
                {
                    highlighter = Attach(anim.gameObject, anim.Hand, anim.Visual);
                    return highlighter != null;
                }
            }

            highlighter = null;
            return false;
        }

        public static ControllerButtonHighlighter ResolveForInteractor(IXRInteractor interactor)
        {
            if (interactor is not Component comp)
                return null;

            var handNode = ResolveHandNode(interactor, comp.transform);
            return TryGet(handNode, out var highlighter) ? highlighter : null;
        }

        public static void SetHandHighlight(XRNode handNode, string sourceKey, ControllerButtonMask buttons, float intensity = 1f)
        {
            if (TryGet(handNode, out var highlighter))
                highlighter.SetHighlight(sourceKey, buttons, intensity);
        }

        // Durante il posizionamento guida il rilascio con il Grip della mano che regge l'oggetto.
        internal static void SetPlacementGripHint(IXRSelectInteractor interactor)
        {
            var controller = ResolveForInteractor(interactor);
            if (controller && !controller.isActiveAndEnabled)
                controller = null;
            if (ReferenceEquals(placementHand, controller))
                return;

            placementHand = controller;
            foreach (var highlighter in Registry.Values)
                if (highlighter)
                    highlighter.RecomputeActiveMask();
        }

        public static void ClearSourceAllHands(string sourceKey)
        {
            if (string.IsNullOrEmpty(sourceKey))
                return;

            foreach (var pair in Registry)
                if (pair.Value)
                    pair.Value.SetHighlight(sourceKey, ControllerButtonMask.None);
        }

        private void Initialize(XRNode handNode, Transform visual)
        {
            hand = handNode;
            visualRoot = visual;
            sourceRenderer = FindControllerSkinnedMesh(visual);
            propertyBlock ??= new MaterialPropertyBlock();
            Registry[hand] = this;
        }

        private static SkinnedMeshRenderer FindControllerSkinnedMesh(Transform visual)
        {
            if (!visual)
                return null;

            SkinnedMeshRenderer best = null;
            int bestVerts = -1;
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!smr || !smr.sharedMesh)
                    continue;
                int verts = smr.sharedMesh.vertexCount;
                if (verts > bestVerts)
                {
                    bestVerts = verts;
                    best = smr;
                }
            }
            return best;
        }

        public void SetSuppressed(bool isSuppressed)
        {
            if (suppressed == isSuppressed)
                return;
            suppressed = isSuppressed;
            SyncOverlays();
        }

        // Ogni hint può aggiornare i suoi pulsanti senza spegnere quelli richiesti dagli altri.
        public void SetHighlight(string sourceKey, ControllerButtonMask buttons, float intensity = 1f)
        {
            if (string.IsNullOrEmpty(sourceKey))
                return;

            float clamped = Mathf.Clamp(intensity, 0.15f, 1f);
            if (buttons == ControllerButtonMask.None)
                sources.Remove(sourceKey);
            else
                sources[sourceKey] = new HighlightEntry(buttons, clamped);

            RecomputeActiveMask();
        }

        // Se più hint indicano lo stesso pulsante, usa l'intensità più alta.
        private void RecomputeActiveMask()
        {
            var combined = ControllerButtonMask.None;
            for (int i = 0; i < buttonIntensities.Length; i++)
                buttonIntensities[i] = 0f;

            foreach (var pair in sources)
            {
                var entry = pair.Value;
                combined |= entry.Buttons;
                for (int i = 0; i < SingleButtons.Length; i++)
                {
                    if ((entry.Buttons & SingleButtons[i]) != 0 && entry.Intensity > buttonIntensities[i])
                        buttonIntensities[i] = entry.Intensity;
                }
            }

            if (placementHand)
                combined = placementHand == this ? ControllerButtonMask.Grip : ControllerButtonMask.None;

            if (combined == activeMask)
                return;

            activeMask = combined;
            SyncOverlays();
        }

        private void SyncOverlays()
        {
            for (int i = 0; i < SingleButtons.Length; i++)
            {
                var button = SingleButtons[i];
                bool wantOn = !suppressed && (activeMask & button) != 0;

                if (wantOn)
                {
                    var overlay = GetOrCreateOverlay(button);
                    if (overlay != null && overlay.Root)
                        overlay.Root.SetActive(true);
                }
                else if (overlays.TryGetValue(button, out var existing) && existing != null && existing.Root)
                {
                    existing.Root.SetActive(false);
                }
            }
        }

        // Fa pulsare le mesh attive senza ricostruirle.
        private void LateUpdate()
        {
            if (suppressed || activeMask == ControllerButtonMask.None || !visualRoot || !visualRoot.gameObject.activeInHierarchy)
                return;

            float vividWave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * PulseSpeed);
            float subtleWave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * (PulseSpeed * 0.65f));

            for (int i = 0; i < SingleButtons.Length; i++)
            {
                var button = SingleButtons[i];
                if ((activeMask & button) == 0)
                    continue;

                if (!overlays.TryGetValue(button, out var overlay) || overlay?.Renderer == null || !overlay.Root.activeInHierarchy)
                    continue;

                float intensity = placementHand == this ? 1f : buttonIntensities[i];
                float wave = intensity < 0.95f ? subtleWave : vividWave;
                float baseAlpha = Mathf.Lerp(0.28f, BaseGlowColor.a, wave) * intensity;
                float rimAlpha = Mathf.Lerp(0.55f, RimGlowColor.a, wave) * Mathf.Lerp(0.45f, 1f, intensity);
                float boost = Mathf.Lerp(0.85f, 1.25f, wave) * Mathf.Lerp(0.78f, 1f, intensity);

                var baseCol = new Color(BaseGlowColor.r * boost, BaseGlowColor.g * boost, BaseGlowColor.b * boost, baseAlpha);
                var rimCol = new Color(RimGlowColor.r * boost, RimGlowColor.g * boost, RimGlowColor.b * boost, rimAlpha);

                propertyBlock.SetColor(BaseColorId, baseCol);
                propertyBlock.SetColor(RimColorId, rimCol);
                overlay.Renderer.SetPropertyBlock(propertyBlock);
            }
        }

        private ButtonOverlay GetOrCreateOverlay(ControllerButtonMask button)
        {
            if (overlays.TryGetValue(button, out var cached))
                return cached;

            if (!visualRoot)
                return null;

            if (!sourceRenderer)
                sourceRenderer = FindControllerSkinnedMesh(visualRoot);

            EnsureMaterial();

            string boneName = GetBoneName(hand, button);
            if (string.IsNullOrEmpty(boneName))
                return null;

            ButtonOverlay created = TryCreateSkinnedButtonOverlay(button, boneName)
                ?? TryCreateBoneMarkerFallback(button, boneName);

            overlays[button] = created;
            return created;
        }

        private ButtonOverlay TryCreateSkinnedButtonOverlay(ControllerButtonMask button, string boneName)
        {
            if (!sourceRenderer)
                return null;

            var sourceBones = sourceRenderer.bones;
            var overlayMesh = ControllerButtonMesh.Create(
                sourceRenderer.sharedMesh, sourceBones, boneName, $"ButtonGlow_{hand}_{button}");
            if (!overlayMesh)
                return null;

            // La mesh luminosa segue le ossa del controller senza entrare nella gerarchia animata.
            var go = new GameObject($"ButtonHighlight_{button}") { layer = IgnoreRaycastLayer };
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = overlayMesh;
            smr.bones = sourceBones;
            smr.rootBone = sourceRenderer.rootBone;
            smr.sharedMaterial = highlightMaterial;
            smr.shadowCastingMode = ShadowCastingMode.Off;
            smr.receiveShadows = false;
            smr.updateWhenOffscreen = true;

            go.SetActive(false);
            return new ButtonOverlay { Root = go, Renderer = smr, GeneratedMesh = overlayMesh };
        }

        private ButtonOverlay TryCreateBoneMarkerFallback(ControllerButtonMask button, string boneName)
        {
            Transform boneTransform = null;
            foreach (var t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, boneName, StringComparison.Ordinal))
                {
                    boneTransform = t;
                    break;
                }
            }

            if (!boneTransform)
                return null;

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"ButtonHighlightFallback_{button}";
            go.layer = IgnoreRaycastLayer;
            if (go.TryGetComponent<Collider>(out var col))
                Destroy(col);

            go.transform.SetParent(boneTransform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * 0.018f;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = highlightMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            go.SetActive(false);
            return new ButtonOverlay { Root = go, Renderer = renderer };
        }

        private void EnsureMaterial()
        {
            if (highlightMaterial)
                return;

            var config = ToolHoloHandConfig.LoadDefault();
            if (config && config.ButtonHighlightMaterial)
            {
                highlightMaterial = config.ButtonHighlightMaterial;
                ownsMaterial = false;
                return;
            }

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            highlightMaterial = new Material(shader)
            {
                name = "RuntimeButtonHighlight",
                hideFlags = HideFlags.HideAndDontSave
            };
            highlightMaterial.SetColor(BaseColorId, BaseGlowColor);
            ownsMaterial = true;
        }

        private static string GetBoneName(XRNode handNode, ControllerButtonMask button)
        {
            bool left = handNode == XRNode.LeftHand;
            switch (button)
            {
                case ControllerButtonMask.Grip:
                    return left ? "left_b_trigger_grip" : "right_b_trigger_grip";
                case ControllerButtonMask.Thumbstick:
                    return left ? "left_b_thumbstick" : "right_b_thumbstick";
                case ControllerButtonMask.Primary:
                    return left ? "b_button_x" : "b_button_a";
                default:
                    return null;
            }
        }

        private static XRNode ResolveHandNode(IXRInteractor interactor, Transform t)
        {
            if (interactor is XRBaseInputInteractor input)
            {
                if (input.handedness == InteractorHandedness.Left) return XRNode.LeftHand;
                if (input.handedness == InteractorHandedness.Right) return XRNode.RightHand;
            }

            for (var curr = t; curr != null; curr = curr.parent)
            {
                if (curr.name.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0)
                    return XRNode.LeftHand;
                if (curr.name.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0)
                    return XRNode.RightHand;
            }

            return XRNode.RightHand;
        }

        private void OnDisable()
        {
            sources.Clear();
            activeMask = ControllerButtonMask.None;
            SyncOverlays();
        }

        private void OnDestroy()
        {
            if (Registry.TryGetValue(hand, out var current) && current == this)
                Registry.Remove(hand);

            foreach (var pair in overlays)
            {
                if (pair.Value == null) continue;
                if (pair.Value.GeneratedMesh) Destroy(pair.Value.GeneratedMesh);
                if (pair.Value.Root) Destroy(pair.Value.Root);
            }
            overlays.Clear();

            if (ownsMaterial && highlightMaterial)
                Destroy(highlightMaterial);
            highlightMaterial = null;
        }
    }
}
