using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Collega all'avvio gli attrezzi da scavo ai rispettivi slot sul rastrello tramite ExcavationDropRecovery,
    /// così rilasciandoli vicino al supporto tornano agganciati al proprio posto.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExcavationToolRack : MonoBehaviour
    {
        [Serializable]
        private struct Slot
        {
            public XRGrabInteractable tool;
            public Transform pose;
            public Vector3 contactInToolSpace;
        }

        [SerializeField] private Slot[] slots = Array.Empty<Slot>();
        [SerializeField, Min(.01f)] private float placementRadius = .24f;

        // All'avvio associa ogni attrezzo al suo posto sul rastrello, dopo che è stato registrato per il recupero.
        private void Start()
        {
            foreach (var slot in slots)
            {
                if (slot.tool && slot.pose && slot.tool.TryGetComponent<ExcavationDropRecovery>(out var recovery))
                    recovery.BindDock(slot.pose, slot.contactInToolSpace, placementRadius);
            }
        }
    }
}
