using FossilAR.Analysis;
using FossilAR.UI.Analysis;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Centers the grab attachment point of a fossil/artifact on its visual geometric center
    /// and disables dynamic attach so the object snaps cleanly to the center of the hand
    /// instead of staying tilted/off-center from the initial grab angle.
    /// </summary>
    public static class FossilGrabCenterAttach
    {
        public const string AttachChildName = "GrabCenterAttach";

        public static void Configure(XRGrabInteractable grab, FossilAnalysisProfile profile = null)
        {
            if (!grab)
                return;

            grab.useDynamicAttach = false;

            if (grab.attachTransform != null)
                return;

            Transform root = grab.transform;
            Transform attach = root.Find(AttachChildName);
            if (!attach)
            {
                var go = new GameObject(AttachChildName);
                attach = go.transform;
                attach.SetParent(root, false);
            }

            attach.localPosition = ComputeLocalVisualCenter(root);
            attach.localRotation = ComputeLocalAttachRotation(profile);
            attach.localScale = Vector3.one;

            grab.attachTransform = attach;
        }

        public static Quaternion ComputeLocalAttachRotation(FossilAnalysisProfile profile)
        {
            // Many scanned artifacts (PRI/MET/Sketchfab) have arbitrary tilted local axes.
            // FossilAnalysisProfile.previewEulerRotation already stores the upright front-facing
            // orientation (front toward -Z, up toward +Y), which matches the hand's attach frame.
            // Because XRI solves R_obj * R_attachLocal = R_hand, setting R_attachLocal = Inverse(R_preview)
            // aligns the artifact upright and facing the user at the center of the hand.
            if (profile != null && profile.useCustomPreviewRotation)
                return Quaternion.Inverse(Quaternion.Euler(profile.previewEulerRotation));

            return Quaternion.identity;
        }

        public static Vector3 ComputeLocalVisualCenter(Transform root)
        {
            if (!root)
                return Vector3.zero;

            var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
            bool hasBounds = false;
            Bounds localBounds = default;

            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (!FossilAnalysisHologram.IsSourceMesh(renderer))
                    continue;

                if (!renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh)
                    continue;

                EncapsulateLocalMeshBounds(root, filter.transform, filter.sharedMesh.bounds, ref hasBounds, ref localBounds);
            }

            if (hasBounds)
                return localBounds.center;

            // Fallback to colliders if no visual mesh is present.
            var colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                var col = colliders[i];
                if (!col || col.isTrigger || col.GetComponentInParent<DirtClump>())
                    continue;

                Vector3 localPoint = root.InverseTransformPoint(col.bounds.center);
                if (!hasBounds)
                {
                    localBounds = new Bounds(localPoint, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(localPoint);
                }
            }

            return hasBounds ? localBounds.center : Vector3.zero;
        }

        private static void EncapsulateLocalMeshBounds(
            Transform root,
            Transform meshTransform,
            Bounds meshBounds,
            ref bool hasBounds,
            ref Bounds localBounds)
        {
            Vector3 c = meshBounds.center;
            Vector3 e = meshBounds.extents;

            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 meshLocalCorner = new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz);
                Vector3 worldCorner = meshTransform.TransformPoint(meshLocalCorner);
                Vector3 rootLocalCorner = root.InverseTransformPoint(worldCorner);

                if (!hasBounds)
                {
                    localBounds = new Bounds(rootLocalCorner, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(rootLocalCorner);
                }
            }
        }
    }
}
