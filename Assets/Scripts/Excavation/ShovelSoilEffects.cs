using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Excavation
{
    [DisallowMultipleComponent]
    public sealed class ShovelSoilEffects : MonoBehaviour
    {
        internal const string LoadAnchorName = "Shovel_LoadAnchor";
        private const float FillDuration = .12f;
        private const float MaximumFallTime = 1.25f;
        private const float SettleDuration = .19f;
        private const float SinkDuration = .36f;
        private const float MinimumGroundNormal = .22f;
        private const float GroundProbeHeight = .2f;
        private const float GroundProbeDepth = 2.5f;
        private static readonly Color[] SoilColors =
        {
            new(.61f, .43f, .24f),
            new(.62f, .28f, .15f),
            new(.35f, .22f, .15f)
        };

        [SerializeField] private Transform loadAnchor;
        [Tooltip("Surface, terracotta, dark soil. Empty slots use the named FX_Palata_lama children of the anchor.")]
        [SerializeField] private MeshRenderer[] bladeSoil = new MeshRenderer[3];
        [SerializeField] private Material particleMaterial;
        [Tooltip("Ground pile models for surface, terracotta and dark soil.")]
        [SerializeField] private GameObject[] pileModels = new GameObject[3];
        [SerializeField, Min(0)] private float pileDuration = 1.45f;

        private readonly MeshRenderer[] variants = new MeshRenderer[3];
        private readonly HashSet<GameObject> activePiles = new();
        private MeshRenderer visibleSoil;
        private Vector3 originalScale;
        private float fillStarted;
        private DigSoilParticles spillParticles;
        private LayerMask landingSurfaces;

        internal Vector3 BladeUp => loadAnchor ? loadAnchor.up : transform.up;
        internal Transform LoadAnchor => loadAnchor;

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
                Debug.LogWarning("ShovelSoilEffects: assign the transform on the blade where the soil rests.", this);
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
                    Debug.LogWarning($"ShovelSoilEffects: blade soil for layer {i + 1} is missing.", this);
            }
        }

        internal bool TryShowLoad(int layer)
        {
            if (!isActiveAndEnabled || !loadAnchor || layer < 0 || layer >= variants.Length ||
                !variants[layer] || !variants[layer].gameObject.activeInHierarchy)
                return false;

            HideLoad();
            visibleSoil = variants[layer];
            var visual = visibleSoil.transform;
            originalScale = visual.localScale;
            visual.localScale = Vector3.Scale(originalScale, new Vector3(.78f, .25f, .78f));
            visibleSoil.enabled = true;
            fillStarted = Time.time;
            return true;
        }

        private void Update()
        {
            if (!visibleSoil)
                return;

            float t = Mathf.Clamp01((Time.time - fillStarted) / FillDuration);
            if (t < 1 || visibleSoil.transform.localScale != originalScale)
            {
                float fill = Mathf.SmoothStep(0, 1, t);
                float width = Mathf.Lerp(.78f, 1f, fill);
                visibleSoil.transform.localScale = Vector3.Scale(originalScale, new Vector3(width, Mathf.Lerp(.25f, 1f, fill), width));
            }
        }

        internal void EmitSoilBurst(int layer, Vector3 point, Vector3 normal, int count, float speedScale = 1f)
        {
            if (!isActiveAndEnabled || count <= 0)
                return;

            if (!particleMaterial)
                particleMaterial = Resources.Load<Material>("Excavation/DigSoil");
            if (!particleMaterial)
                return;

            var color = layer >= 0 && layer < SoilColors.Length ? SoilColors[layer] : SoilColors[0];
            spillParticles ??= new DigSoilParticles(transform, particleMaterial, landingSurfaces);
            spillParticles.EmitBurst(point, normal, color, count, speedScale);
        }

        internal bool TrySpill(int layer, Vector3 bladeTip, out Vector3 spillPoint)
        {
            spillPoint = bladeTip;
            if (!isActiveAndEnabled || !loadAnchor || !visibleSoil || layer < 0 || layer >= SoilColors.Length)
                return false;

            var up = BladeUp;
            var downhill = Vector3.ProjectOnPlane(Vector3.down, up);
            var towardTip = Vector3.ProjectOnPlane(bladeTip - loadAnchor.position, up);
            var direction = downhill.sqrMagnitude > .01f ? downhill.normalized : towardTip.normalized;
            float distanceToLip = Mathf.Clamp(towardTip.magnitude * .72f, .045f, .105f);
            var lip = loadAnchor.position + direction * distanceToLip + up * .019f;
            spillPoint = lip;
            var velocity = direction * .49f + Vector3.down * .21f;
            HideLoad();

            if (!particleMaterial)
                particleMaterial = Resources.Load<Material>("Excavation/DigSoil");
            if (particleMaterial)
            {
                spillParticles ??= new DigSoilParticles(transform, particleMaterial, landingSurfaces);
                spillParticles.EmitSpill(lip, velocity, SoilColors[layer]);
            }

            var model = layer < pileModels.Length ? pileModels[layer] : null;
            var source = model ? model.GetComponentInChildren<MeshFilter>(true) : null;
            if (!source || !source.sharedMesh || !source.TryGetComponent<MeshRenderer>(out var renderer))
            {
                Debug.LogWarning($"ShovelSoilEffects: assign a ground pile model in Pile Models, element {layer}.", this);
                return true;
            }

            StartCoroutine(LandPile(lip, velocity, source.sharedMesh, renderer.sharedMaterials));
            return true;
        }

        private IEnumerator LandPile(Vector3 lip, Vector3 velocity, Mesh mesh, Material[] materials)
        {
            var gravity = Physics.gravity * DigSoilParticles.SpillGravity;
            var previous = lip;
            float elapsed = 0;
            while (elapsed < MaximumFallTime)
            {
                yield return null;
                elapsed = Mathf.Min(elapsed + Time.deltaTime, MaximumFallTime);
                var current = lip + velocity * elapsed + gravity * (.5f * elapsed * elapsed);
                var segment = current - previous;
                if (Physics.Raycast(previous, segment.normalized, out var hit, segment.magnitude,
                        landingSurfaces, QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y >= MinimumGroundNormal ||
                        TryGroundBelow(hit.point + hit.normal * .025f, out hit))
                    {
                        yield return ShowPile(hit, velocity, mesh, materials);
                        yield break;
                    }

                    break;
                }

                previous = current;
            }

            // A release very close to the ground can start inside its collider.
            if (TryGroundBelow(lip, out var ground))
                yield return ShowPile(ground, velocity, mesh, materials);
            else
                Debug.LogWarning("ShovelSoilEffects: no solid ground found for the soil pile.", this);
        }

        private bool TryGroundBelow(Vector3 position, out RaycastHit hit)
        {
            return Physics.Raycast(position + Vector3.up * GroundProbeHeight, Vector3.down, out hit,
                GroundProbeHeight + GroundProbeDepth, landingSurfaces, QueryTriggerInteraction.Ignore) &&
                hit.normal.y >= MinimumGroundNormal;
        }

        private IEnumerator ShowPile(RaycastHit hit, Vector3 velocity, Mesh mesh, Material[] materials)
        {
            var pile = new GameObject("Cumulo di terra", typeof(MeshFilter), typeof(MeshRenderer));
            activePiles.Add(pile);
            pile.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = pile.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var surfaceDirection = Vector3.ProjectOnPlane(velocity, hit.normal);
            var rotation = surfaceDirection.sqrMagnitude > .001f
                ? Quaternion.LookRotation(surfaceDirection, hit.normal) * Quaternion.Euler(0, 90f, 0)
                : Quaternion.FromToRotation(Vector3.up, hit.normal);
            var contact = hit.point + hit.normal * .003f;
            var visual = pile.transform;
            visual.SetPositionAndRotation(contact, rotation);

            for (float elapsed = 0; elapsed < SettleDuration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0, 1, elapsed / SettleDuration);
                float width = Mathf.Lerp(.78f, 1f, t);
                visual.localScale = new Vector3(width, Mathf.Lerp(.20f, 1f, t), width);
                yield return null;
            }

            visual.localScale = Vector3.one;
            yield return new WaitForSeconds(pileDuration);

            for (float elapsed = 0; elapsed < SinkDuration; elapsed += Time.deltaTime)
            {
                float t = Mathf.SmoothStep(0, 1, elapsed / SinkDuration);
                visual.position = contact - hit.normal * (.025f * t);
                visual.localScale = new Vector3(1f, Mathf.Lerp(1f, .14f, t), 1f);
                yield return null;
            }

            activePiles.Remove(pile);
            Destroy(pile);
        }

        internal void HideLoad()
        {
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
