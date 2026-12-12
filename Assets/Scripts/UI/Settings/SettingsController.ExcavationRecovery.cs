using System.Collections.Generic;
using FossilAR.Analysis;
using FossilAR.Excavation;
using FossilAR.Triceratops;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FossilAR.UI.Settings
{
    public sealed partial class SettingsController
    {
        private readonly Dictionary<Transform, Pose> fallbackToolPoses = new();

        private static IEnumerable<GameObject> FindSceneTools()
        {
            foreach (var pickaxe in FindObjectsByType<PickaxeTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (pickaxe) yield return pickaxe.gameObject;
            foreach (var shovel in FindObjectsByType<ShovelTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (shovel) yield return shovel.gameObject;
            foreach (var brush in FindObjectsByType<BrushTool>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (brush) yield return brush.gameObject;
        }

        private void CaptureFallbackToolPoses()
        {
            // La posa iniziale serve agli strumenti privi del componente di recupero.
            foreach (var tool in FindSceneTools())
                fallbackToolPoses[tool.transform] = new Pose(tool.transform.position, tool.transform.rotation);
        }

        private void OnResetTools()
        {
            int recovered = 0;
            foreach (var tool in FindSceneTools())
                if (RecoverToolObject(tool)) recovered++;

            if (recovered > 0)
                ShowActionFeedback($"Strumenti ripristinati nella postazione di scavo ({recovered}).");
            else
                ShowActionFeedback("Nessuno strumento di scavo trovato nella scena.", isWarning: true);
        }

        private bool RecoverToolObject(GameObject tool)
        {
            if (!tool || !tool.activeInHierarchy) return false;
            if (tool.TryGetComponent<ExcavationDropRecovery>(out var recovery))
                return recovery.TryReturnHome(forceReleaseIfHeld: true);
            if (!fallbackToolPoses.TryGetValue(tool.transform, out var pose))
                return false;

            if (tool.TryGetComponent<XRGrabInteractable>(out var grab) && grab.isSelected && grab.interactionManager)
                grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);

            if (tool.TryGetComponent<Rigidbody>(out var body) && !body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            tool.transform.SetPositionAndRotation(pose.position, pose.rotation);
            return true;
        }

        private void OnRecoverSpecimens()
        {
            int recovered = 0;
            int skippedHeld = 0;
            var recoveries = FindObjectsByType<ExcavationDropRecovery>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            foreach (var recovery in recoveries)
            {
                if (!recovery || !IsRecoverableSpecimen(recovery.gameObject)) continue;
                // Una presa XR o un'analisi aperta mantiene il reperto dove si trova.
                if (recovery.IsHeld || recovery.IsInAnalysisCustody)
                {
                    skippedHeld++;
                    continue;
                }

                if (recovery.TryReturnHome(forceReleaseIfHeld: false)) recovered++;
            }

            if (recovered > 0)
                ShowActionFeedback($"Recuperati {recovered} reperti estratti (progressi e chat conservati).");
            else if (skippedHeld > 0)
                ShowActionFeedback("I reperti estratti sono già in mano o in analisi.", isWarning: true);
            else
                ShowActionFeedback("Nessun reperto estratto da recuperare: scava per trovarne di nuovi.");
        }

        private static bool IsRecoverableSpecimen(GameObject specimen)
        {
            if (specimen.GetComponent<PickaxeTool>() || specimen.GetComponent<ShovelTool>() || specimen.GetComponent<BrushTool>())
                return false;
            if (specimen.TryGetComponent<FossilAssemblyPiece>(out var piece))
                return !piece.IsPlaced;
            if (specimen.TryGetComponent<AnalyzableSpecimen>(out var analyzable))
                return analyzable.IsAvailableForAnalysis;
            return specimen.TryGetComponent<BreakableExcavationRock>(out var rock) && !rock.IsBroken;
        }
    }
}
