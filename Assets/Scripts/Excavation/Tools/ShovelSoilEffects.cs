using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Effetti visivi della pala: mostra il mucchietto di terra sulla lama in base allo strato,
    /// emette granelli con DigSoilParticles e genera un cumulo temporaneo dove cade la terra scaricata.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShovelSoilEffects : MonoBehaviour
    {
        internal const string LoadAnchorName = "Shovel_LoadAnchor";
        private const float FillDuration = 0.12f;
        private const float MaximumFallTime = 1.25f;
        private const float SettleDuration = 0.19f;
        private const float SinkDuration = 0.36f;
        private const float MinimumGroundNormal = 0.22f;
        private const float GroundProbeHeight = 0.2f;
        private const float GroundProbeDepth = 2.5f;
        private static readonly Color[] SoilColors =
        {
            new(0.61f, 0.43f, 0.24f),
            new(0.62f, 0.28f, 0.15f),
            new(0.35f, 0.22f, 0.15f)
        };

        [SerializeField] private Transform loadAnchor;
        [Tooltip("Superficie, terracotta, terra scura. Gli slot vuoti usano i figli FX_Palata_lama dell'ancora.")]
        [SerializeField] private MeshRenderer[] bladeSoil = new MeshRenderer[3];
        [SerializeField] private Material particleMaterial;
        [Tooltip("Modelli dei cumuli temporanei a terra per i tre strati.")]
        [SerializeField] private GameObject[] pileModels = new GameObject[3];
        [SerializeField, Min(0f)] private float pileDuration = 1.45f;

        private readonly MeshRenderer[] variants = new MeshRenderer[3]; // I 3 mucchietti visivi sulla lama (uno per strato).
        private readonly HashSet<GameObject> activePiles = new();       // Cumuli temporanei attualmente a terra (da ripulire a OnDisable).
        private MeshRenderer visibleSoil;                               // Mucchietto attualmente mostrato sulla lama.
        private Vector3 originalScale;                                  // Scala originale del mucchietto (target dell'animazione di riempimento).
        private float fillStarted;                                      // Istante di inizio dell'animazione di comparsa sulla lama.
        private bool isAnimatingFill;                                   // True solo nei 0.12s di crescita del mucchietto.
        private DigSoilParticles spillParticles;                        // Emettitore riutilizzabile per spruzzi e scarico terra.
        private LayerMask landingSurfaces;                              // Superfici solide su cui possono atterrare particelle e cumuli.

        internal Vector3 BladeUp => loadAnchor ? loadAnchor.up : transform.up;

#if UNITY_EDITOR
        private void Reset()
        {
            loadAnchor = transform.Find(LoadAnchorName);
            pileModels = new GameObject[3];
            for (int i = 0; i < pileModels.Length; i++)
            {
                var path = $"Assets/Models/05_Effetti/FX_Cumulo_temporaneo_{i + 1:00}.glb";
                pileModels[i] = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
        }
#endif

        private void Awake()
        {
            landingSurfaces = LayerMask.GetMask("Walkable", "Default", StratifiedDigSite.PitGeometryLayerName);
            if (!loadAnchor)
                loadAnchor = transform.Find(LoadAnchorName);

            if (!loadAnchor)
            {
                Debug.LogWarning("ShovelSoilEffects: assegna l'ancora della terra sulla lama.", this);
                return;
            }

            for (int i = 0; i < variants.Length; i++)
            {
                if (i < bladeSoil.Length)
                    variants[i] = bladeSoil[i];
                if (!variants[i])
                {
                    var model = loadAnchor.Find($"FX_Palata_lama_{i + 1:00}");
                    if (model)
                        variants[i] = model.GetComponentInChildren<MeshRenderer>(true);
                }

                if (variants[i])
                    variants[i].enabled = false;
                else
                    Debug.LogWarning($"ShovelSoilEffects: manca la mesh di terra sulla lama per lo strato {i + 1}.", this);
            }
        }

        // Mostra sulla lama la variante di terra corrispondente allo strato scavato con breve animazione di crescita.
        internal void ShowLoad(int layer)
        {
            if (!isActiveAndEnabled || !loadAnchor || layer < 0 || layer >= variants.Length ||
                !variants[layer] || !variants[layer].gameObject.activeInHierarchy)
                return;

            HideLoad();
            visibleSoil = variants[layer];
            originalScale = visibleSoil.transform.localScale;
            visibleSoil.transform.localScale = Vector3.Scale(originalScale, new Vector3(0.78f, 0.25f, 0.78f));
            visibleSoil.enabled = true;
            fillStarted = Time.time;
            isAnimatingFill = true;
        }

        private void Update()
        {
            if (!isAnimatingFill || !visibleSoil)
                return;

            float t = Mathf.Clamp01((Time.time - fillStarted) / FillDuration);
            float fill = Mathf.SmoothStep(0f, 1f, t);
            float width = Mathf.Lerp(0.78f, 1f, fill);
            visibleSoil.transform.localScale = Vector3.Scale(originalScale, new Vector3(width, Mathf.Lerp(0.25f, 1f, fill), width));

            if (t >= 1f)
            {
                visibleSoil.transform.localScale = originalScale;
                isAnimatingFill = false;
            }
        }

        internal void EmitSoilBurst(int layer, Vector3 point, Vector3 normal, int count, float speedScale = 1f)
        {
            if (!isActiveAndEnabled || count <= 0)
                return;

            spillParticles ??= DigSoilParticles.Create(transform, particleMaterial);
            var color = layer >= 0 && layer < SoilColors.Length ? SoilColors[layer] : SoilColors[0];
            spillParticles?.EmitBurst(point, normal, color, count, speedScale);
        }

        // Scarica la terra dal bordo inclinato della pala e lancia la simulazione parabolica del cumulo a terra.
        internal Vector3 Spill(int layer, Vector3 bladeTip)
        {
            if (!isActiveAndEnabled || !loadAnchor || !visibleSoil || layer < 0 || layer >= SoilColors.Length)
                return bladeTip;

            var up = BladeUp;
            var downhill = Vector3.ProjectOnPlane(Vector3.down, up);
            var towardTip = Vector3.ProjectOnPlane(bladeTip - loadAnchor.position, up);
            var direction = downhill.sqrMagnitude > 0.01f ? downhill.normalized : towardTip.normalized;
            float distanceToLip = Mathf.Clamp(towardTip.magnitude * 0.72f, 0.045f, 0.105f);
            var lip = loadAnchor.position + direction * distanceToLip + up * 0.019f;
            var velocity = direction * 0.49f + Vector3.down * 0.21f;
            HideLoad();

            spillParticles ??= DigSoilParticles.Create(transform, particleMaterial);
            spillParticles?.EmitSpill(lip, velocity, SoilColors[layer]);

            var model = layer < pileModels.Length ? pileModels[layer] : null;
            var source = model ? model.GetComponentInChildren<MeshFilter>(true) : null;
            if (!source || !source.sharedMesh || !source.TryGetComponent<MeshRenderer>(out var renderer))
            {
                Debug.LogWarning($"ShovelSoilEffects: assegna un modello cumulo in Pile Models, elemento {layer}.", this);
                return lip;
            }

            StartCoroutine(LandPile(lip, velocity, source.sharedMesh, renderer.sharedMaterials));
            return lip;
        }

        // Segue la parabola di caduta della terra fino al contatto col suolo, poi mostra il cumulo temporaneo.
        private IEnumerator LandPile(Vector3 lip, Vector3 velocity, Mesh mesh, Material[] materials)
        {
            var gravity = Physics.gravity * DigSoilParticles.SpillGravity;
            var previous = lip;
            float elapsed = 0f;
            while (elapsed < MaximumFallTime)
            {
                yield return null;
                elapsed = Mathf.Min(elapsed + Time.deltaTime, MaximumFallTime);
                var current = lip + velocity * elapsed + gravity * (0.5f * elapsed * elapsed);
                var segment = current - previous;
                if (Physics.Raycast(previous, segment.normalized, out var hit, segment.magnitude,
                        landingSurfaces, QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y >= MinimumGroundNormal || TryGroundBelow(hit.point + hit.normal * 0.025f, out hit))
                    {
                        yield return ShowPile(hit, velocity, mesh, materials);
                        yield break;
                    }
                    break;
                }

                previous = current;
            }

            if (TryGroundBelow(lip, out var ground))
                yield return ShowPile(ground, velocity, mesh, materials);
        }

        private bool TryGroundBelow(Vector3 position, out RaycastHit hit) =>
            Physics.Raycast(position + Vector3.up * GroundProbeHeight, Vector3.down, out hit,
                GroundProbeHeight + GroundProbeDepth, landingSurfaces, QueryTriggerInteraction.Ignore) &&
            hit.normal.y >= MinimumGroundNormal;

        // Crea il cumulo temporaneo nel punto di impatto, lo fa assestare e dopo pileDuration lo fa sprofondare.
        private IEnumerator ShowPile(RaycastHit hit, Vector3 velocity, Mesh mesh, Material[] materials)
        {
            var pile = new GameObject("Cumulo di terra", typeof(MeshFilter), typeof(MeshRenderer));
            activePiles.Add(pile);
            pile.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = pile.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var surfaceDirection = Vector3.ProjectOnPlane(velocity, hit.normal);
            var rotation = surfaceDirection.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(surfaceDirection, hit.normal) * Quaternion.Euler(0f, 90f, 0f)
                : Quaternion.FromToRotation(Vector3.up, hit.normal);
            var contact = hit.point + hit.normal * 0.003f;
            var visual = pile.transform;
            visual.SetPositionAndRotation(contact, rotation);

            // Comparsa rapida del cumulo sul terreno.
            for (float elapsed = 0f; elapsed < SettleDuration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / SettleDuration);
                float width = Mathf.Lerp(0.78f, 1f, t);
                visual.localScale = new Vector3(width, Mathf.Lerp(0.20f, 1f, t), width);
                yield return null;
            }

            visual.localScale = Vector3.one;
            yield return new WaitForSeconds(pileDuration);

            // Riassorbimento graduale del cumulo nel terreno.
            for (float elapsed = 0f; elapsed < SinkDuration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / SinkDuration);
                visual.position = contact - hit.normal * (0.025f * t);
                visual.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.14f, t), 1f);
                yield return null;
            }

            activePiles.Remove(pile);
            Destroy(pile);
        }

        internal void HideLoad()
        {
            isAnimatingFill = false;
            if (!visibleSoil)
                return;

            visibleSoil.enabled = false;
            visibleSoil.transform.localScale = originalScale;
            visibleSoil = null;
        }

        private void OnDisable()
        {
            HideLoad();
            StopAllCoroutines();
            foreach (var pile in activePiles)
                if (pile)
                    Destroy(pile);
            activePiles.Clear();
        }

        private void OnDestroy() => spillParticles?.Dispose();
    }
}
