using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Configura una sola volta all'avvio i layer fisici delle buche di scavo:
    /// il giocatore cammina sulle rampe invisibili (PitLocomotion), mentre attrezzi e fossili
    /// si appoggiano sui collider reali di ripiani, fondo e pareti (PitGeometry).
    /// </summary>
    internal static class PitCollisionSetup
    {
        private const int IgnoreRaycastLayer = 2;

        internal static int Configure(Transform digSiteRoot, int grabbableLayer)
        {
            int pitLocomotionLayer = LayerMask.NameToLayer(StratifiedDigSite.PitLocomotionLayerName);
            int pitGeometryLayer = LayerMask.NameToLayer(StratifiedDigSite.PitGeometryLayerName);
            int grabbableBit = grabbableLayer >= 0 ? 1 << grabbableLayer : 0;
            int pitGeometryBit = pitGeometryLayer >= 0 ? 1 << pitGeometryLayer : 0;
            int ignoreRaycastBit = 1 << IgnoreRaycastLayer;

            // Gli oggetti afferrabili attraversano le rampe invisibili del giocatore, ma il rig ci cammina sopra.
            if (pitLocomotionLayer >= 0)
            {
                if (grabbableLayer >= 0)
                    Physics.IgnoreLayerCollision(pitLocomotionLayer, grabbableLayer, true);
                Physics.IgnoreLayerCollision(pitLocomotionLayer, IgnoreRaycastLayer, false);
            }

            // Assegna il layer PitGeometry ai ripiani, al fondo e alle pareti di sedimento.
            foreach (var meshCollider in digSiteRoot.GetComponentsInChildren<MeshCollider>(true))
            {
                if (!meshCollider.sharedMesh || (!IsPitStepFloor(meshCollider.name) && !IsPitWall(meshCollider.name)))
                    continue;

                meshCollider.convex = false;
                meshCollider.isTrigger = false;
                meshCollider.enabled = true;
                if (pitGeometryLayer >= 0)
                    meshCollider.gameObject.layer = pitGeometryLayer;
            }

            // Assegna il layer PitLocomotion ai collider invisibili di camminamento delle buche.
            foreach (var collider in UnityEngine.Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!collider || !IsPitLocomotion(collider.name))
                    continue;

                if (pitLocomotionLayer >= 0)
                    collider.gameObject.layer = pitLocomotionLayer;

                collider.excludeLayers = (collider.excludeLayers.value | grabbableBit) & ~ignoreRaycastBit;
            }

            // Il CharacterController e la gravità del rig usano PitLocomotion e ignorano PitGeometry.
            if (pitGeometryLayer >= 0)
            {
                foreach (var controller in UnityEngine.Object.FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (controller)
                        controller.excludeLayers |= pitGeometryBit;
            }

            foreach (var gravity in UnityEngine.Object.FindObjectsByType<GravityProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!gravity)
                    continue;

                int mask = gravity.sphereCastLayerMask.value;
                if (pitLocomotionLayer >= 0)
                    mask |= 1 << pitLocomotionLayer;
                if (pitGeometryLayer >= 0)
                    mask &= ~pitGeometryBit;
                gravity.sphereCastLayerMask = mask;
            }

            return pitGeometryBit;
        }

        private static bool IsPitStepFloor(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_Ripiani_e_fondo", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsPitWall(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_Pareti_di_sedimento", StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool IsPitLocomotion(string name) =>
            !string.IsNullOrEmpty(name) && name.IndexOf("_COL_Locomozione_", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
