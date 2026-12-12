using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace FossilAR.VR
{
    /// <summary>
    /// Applica le impostazioni del display XR e della qualità visiva nella scena del museo.
    /// </summary>
    public class QuestGraphics : MonoBehaviour
    {
        [Header("Meta Quest 3 · Foveated Rendering (OpenXR)")]
        [Tooltip("0.0 = Off, 0.35-0.45 = Low/Medium (nitido su lenti pancake Quest 3), 0.5 = Medium")]
        [Range(0f, 1f)]
        public float foveatedRenderingLevel = 0.4f;

        [Tooltip("Limita la foveation massima a 0.45 per evitare sfocature periferiche su cartelloni e UI")]
        public bool capFoveationForSharpness = true;

        [Tooltip("Consenti foveation dinamica/gaze se supportata dal runtime")]
        public bool allowDynamicFoveation = true;

        [Header("Qualità Runtime & Nitidezza Cartelloni")]
        [Tooltip("Forza Anisotropic Filtering per mantenere nitidi cartelloni, sabbia e pavimento")]
        public bool forceAnisotropicFiltering = true;

        [Tooltip("Migliora la nitidezza dei cartelloni museali a distanza (Trilinear, Aniso 9, mipMapBias negativo)")]
        public bool sharpenMuseumPosters = true;

        [Range(-1f, 0f)]
        public float posterMipMapBias = -0.55f;

        [Tooltip("Disattiva il pass di post-processing se nella scena non c'è nessun effetto Volume attivo (risparmia un blit fullscreen su Quest 3)")]
        public bool skipEmptyPostProcessingPass = true;

        private bool foveationApplied;

        private void OnEnable()
        {
            ApplySettings();
        }

        private void Start()
        {
            // Il display OpenXR potrebbe non essere ancora attivo durante OnEnable.
            if (!foveationApplied)
                ApplySettings();
            if (sharpenMuseumPosters)
                SharpenPosterTextures();
            if (skipEmptyPostProcessingPass)
                OptimizeEmptyPostProcessing();
        }

        // Imposta la qualità globale e applica la foveazione ai display XR attivi.
        private void ApplySettings()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            if (forceAnisotropicFiltering)
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

            float effectiveFoveation = Mathf.Clamp01(foveatedRenderingLevel);
            if (capFoveationForSharpness)
                effectiveFoveation = Mathf.Min(effectiveFoveation, 0.45f);

            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            foreach (var display in displays)
            {
                if (display == null || !display.running)
                    continue;

                display.foveatedRenderingFlags = allowDynamicFoveation
                    ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed
                    : XRDisplaySubsystem.FoveatedRenderingFlags.None;
                display.foveatedRenderingLevel = effectiveFoveation;
                foveationApplied = true;
            }
        }

        // Individua i cartelloni per nome e regola il filtraggio delle loro texture.
        private void SharpenPosterTextures()
        {
            var renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            // Più materiali possono usare la stessa texture, che va aggiornata una volta sola.
            var visited = new HashSet<Texture>();

            foreach (var renderer in renderers)
            {
                if (!renderer) continue;

                var materials = renderer.sharedMaterials;
                if (materials == null) continue;

                foreach (var material in materials)
                {
                    if (!material) continue;

                    Texture texture = GetPrimaryTexture(material);
                    if (!texture || !visited.Add(texture))
                        continue;

                    bool isPoster = IsPosterName(texture.name) || IsPosterName(material.name) || IsPosterName(renderer.name);
                    if (isPoster)
                    {
                        texture.filterMode = FilterMode.Trilinear;
                        texture.anisoLevel = 9;
                        texture.mipMapBias = Mathf.Clamp(posterMipMapBias, -1f, 0f);
                    }
                    else if (forceAnisotropicFiltering && texture.anisoLevel < 4)
                    {
                        texture.anisoLevel = 4;
                    }
                }
            }
        }

        private static Texture GetPrimaryTexture(Material mat)
        {
            // I materiali importati da glTF e quelli URP usano nomi diversi per la texture colore.
            if (mat.HasProperty("baseColorTexture"))
            {
                var gltfTex = mat.GetTexture("baseColorTexture");
                if (gltfTex) return gltfTex;
            }
            if (mat.HasProperty("_BaseMap"))
            {
                var urpTex = mat.GetTexture("_BaseMap");
                if (urpTex) return urpTex;
            }
            if (mat.HasProperty("_MainTex"))
                return mat.GetTexture("_MainTex");
            return mat.mainTexture;
        }

        private static bool IsPosterName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Cartellone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Pannello", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Targa", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Insegna", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Risparmia un passaggio di rendering alla camera principale se la scena non usa effetti Volume.
        private static void OptimizeEmptyPostProcessing()
        {
            if (HasActiveVolumeEffect())
                return;

            var cam = Camera.main;
            if (!cam) return;
            var ucd = cam.GetUniversalAdditionalCameraData();
            if (ucd && ucd.renderPostProcessing)
                ucd.renderPostProcessing = false;
        }

        // Cerca almeno un effetto abilitato in un Volume attivo con peso effettivo.
        private static bool HasActiveVolumeEffect()
        {
            var volumes = FindObjectsByType<Volume>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            foreach (var volume in volumes)
            {
                if (!volume || !volume.isActiveAndEnabled || !volume.sharedProfile || volume.weight <= 0.001f)
                    continue;

                var components = volume.sharedProfile.components;
                if (components == null) continue;
                foreach (var component in components)
                {
                    if (component && component.active)
                        return true;
                }
            }

            return false;
        }
    }
}
