using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FossilAR.Exhibition
{
    // Proietta un fascio dall'alloggiamento della teca fino alle tre targhette.
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class MuseumLabelHologramBeam : MonoBehaviour
    {
        private const string MaterialResourcePath = "Exhibition/Mat_LabelHologramBeam";
        private const int IgnoreRaycastLayer = 2;
        private const float CardPlaneV = 0.90f;
        // Quattro pareti esterne, due superfici incrociate all'interno e una alla base.
        private const int MaxQuads = 7;
        private const int MaxVerts = MaxQuads * 4;
        private const int MaxIndices = MaxQuads * 6;

        private const float FadeInDuration = 0.45f;
        private const float FadeOutDuration = 0.42f;
        private const float FeedbackFlashDuration = 0.50f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int CardPlaneId = Shader.PropertyToID("_CardPlaneV");

        private static readonly Color CyanHologramColor = new Color(0.14f, 0.84f, 1.00f, 1.00f);
        private static readonly Color CorrectHologramColor = new Color(0.28f, 1.00f, 0.68f, 1.00f);
        private static readonly Color WrongHologramColor = new Color(1.00f, 0.34f, 0.26f, 1.00f);

        private Transform emitterMount;
        private readonly List<Transform> targetSpawns = new(3);
        private Bounds cardBounds;

        private MeshRenderer meshRenderer;
        private Mesh dynamicMesh;
        private Material ownedFallbackMaterial;
        private MaterialPropertyBlock propertyBlock;

        private readonly Vector3[] verts = new Vector3[MaxVerts];
        private readonly Vector3[] normals = new Vector3[MaxVerts];
        private readonly Vector3[] uvs = new Vector3[MaxVerts];
        private readonly Color32[] colors = new Color32[MaxVerts];
        private readonly int[] triangles = new int[MaxIndices];
        private int quadCount;

        private bool active;
        private float globalFade;
        private Color flashColor = CyanHologramColor;
        private float flashRemaining;

        // Crea l'effetto come figlio della teca quando compaiono le opzioni.
        public static MuseumLabelHologramBeam Create(Transform parent)
        {
            var go = new GameObject("LabelHologramBeam_Runtime");
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            return go.AddComponent<MuseumLabelHologramBeam>();
        }

        // Prepara mesh e materiale. Il renderer resta spento fino all'apertura del quiz.
        private void Awake()
        {
            gameObject.layer = IgnoreRaycastLayer;

            var meshFilter = gameObject.AddComponent<MeshFilter>();
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

            var mat = Resources.Load<Material>(MaterialResourcePath);
            if (!mat)
            {
                var shader = Shader.Find("FossilAR/HologramLaserBeam")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Unlit/Color");
                ownedFallbackMaterial = new Material(shader)
                {
                    name = "RuntimeLabelHologramBeam",
                    hideFlags = HideFlags.HideAndDontSave
                };
                mat = ownedFallbackMaterial;
            }
            meshRenderer.sharedMaterial = mat;

            dynamicMesh = new Mesh
            {
                name = "LabelHologramProjectionMesh",
                hideFlags = HideFlags.HideAndDontSave
            };

            for (int q = 0; q < MaxQuads; q++)
            {
                int vi = q * 4;
                int ti = q * 6;
                triangles[ti + 0] = vi + 0;
                triangles[ti + 1] = vi + 2;
                triangles[ti + 2] = vi + 1;
                triangles[ti + 3] = vi + 1;
                triangles[ti + 4] = vi + 2;
                triangles[ti + 5] = vi + 3;
            }

            meshFilter.sharedMesh = dynamicMesh;
            propertyBlock = new MaterialPropertyBlock();
            propertyBlock.SetFloat(CardPlaneId, CardPlaneV);
            meshRenderer.enabled = false;
        }

        // Calcola il fascio una volta, usando l'alloggiamento e l'ingombro delle targhette.
        public void Activate(Transform labelMount, IReadOnlyList<Transform> labelSpawns, BoxCollider labelShape)
        {
            emitterMount = labelMount;
            cardBounds = new Bounds(labelShape.center, labelShape.size);
            targetSpawns.Clear();
            if (labelSpawns != null)
            {
                for (int i = 0; i < labelSpawns.Count; i++)
                    if (labelSpawns[i])
                        targetSpawns.Add(labelSpawns[i]);
            }

            active = emitterMount && targetSpawns.Count > 0;
            flashRemaining = 0f;
            flashColor = CyanHologramColor;
            if (active)
            {
                RebuildProjectionVolume();
                meshRenderer.enabled = true;
            }
        }

        // Colora il fascio per un istante in base all'esito della risposta.
        public void FlashFeedback(bool correct)
        {
            flashColor = correct ? CorrectHologramColor : WrongHologramColor;
            flashRemaining = FeedbackFlashDuration;
        }

        // Avvia la dissolvenza dopo una risposta corretta.
        public void Deactivate() => active = false;

        // Nasconde subito l'effetto se viene disattivata la teca.
        public void HideImmediate()
        {
            active = false;
            globalFade = 0f;
            flashRemaining = 0f;
            targetSpawns.Clear();
            if (meshRenderer)
                meshRenderer.enabled = false;
        }

        // Aggiorna solo colore e dissolvenza sul materiale della mesh già costruita.
        private void LateUpdate()
        {
            if (!meshRenderer)
                return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float targetFade = active ? 1f : 0f;
            float duration = active ? FadeInDuration : FadeOutDuration;
            globalFade = Mathf.MoveTowards(globalFade, targetFade, dt / Mathf.Max(0.05f, duration));

            if (flashRemaining > 0f)
                flashRemaining = Mathf.Max(0f, flashRemaining - dt);

            if (globalFade <= 0.001f || !emitterMount)
            {
                meshRenderer.enabled = false;
                if (!active)
                    targetSpawns.Clear();
                return;
            }

            meshRenderer.enabled = true;

            float flashWeight = flashRemaining > 0f ? Mathf.SmoothStep(0f, 1f, flashRemaining / FeedbackFlashDuration) : 0f;
            Color currentColor = Color.Lerp(CyanHologramColor, flashColor, flashWeight);
            float smoothFade = globalFade * globalFade * (3f - 2f * globalFade);

            propertyBlock.SetColor(ColorId, currentColor);
            propertyBlock.SetFloat(FadeId, smoothFade);
            meshRenderer.SetPropertyBlock(propertyBlock);
        }

        // Unisce l'apertura alla base con un rettangolo che racchiude tutte le targhette.
        private void RebuildProjectionVolume()
        {
            quadCount = 0;

            // L'apertura rettangolare è sul piano XZ dell'alloggiamento.
            const float apertureHalfWidth = 0.115f;
            const float apertureHalfDepth = 0.026f;
            const float apertureOffset = 0.004f;
            Vector3 bFL = emitterMount.TransformPoint(-apertureHalfWidth, apertureOffset, apertureHalfDepth);
            Vector3 bFR = emitterMount.TransformPoint(apertureHalfWidth, apertureOffset, apertureHalfDepth);
            Vector3 bBL = emitterMount.TransformPoint(-apertureHalfWidth, apertureOffset, -apertureHalfDepth);
            Vector3 bBR = emitterMount.TransformPoint(apertureHalfWidth, apertureOffset, -apertureHalfDepth);

            Transform rowPose = targetSpawns[0];
            Vector3 rowRight = rowPose.right;
            Vector3 rowForward = rowPose.forward;
            if (Vector3.Dot(rowRight, emitterMount.right) < 0f)
                rowRight = -rowRight;
            if (Vector3.Dot(rowForward, emitterMount.forward) < 0f)
                rowForward = -rowForward;

            Vector3 rowCenter = Vector3.zero;
            for (int i = 0; i < targetSpawns.Count; i++)
                rowCenter += targetSpawns[i].position;
            rowCenter /= targetSpawns.Count;

            // Proietta gli angoli dei collider sugli assi della fila per calcolarne l'ingombro.
            Vector2 rowMin = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 rowMax = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            Vector3 cardMin = cardBounds.min;
            Vector3 cardMax = cardBounds.max;
            float cardCenterY = cardBounds.center.y;
            Quaternion worldToLocalRotation = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < targetSpawns.Count; i++)
            {
                // Le targhette prendono posizione e rotazione dallo spawn e scala dalla teca.
                Transform spawn = targetSpawns[i];
                Matrix4x4 cardToWorld = transform.localToWorldMatrix * Matrix4x4.TRS(
                    transform.InverseTransformPoint(spawn.position), worldToLocalRotation * spawn.rotation, Vector3.one);

                for (int x = 0; x < 2; x++)
                for (int z = 0; z < 2; z++)
                {
                    var corner = new Vector3(x == 0 ? cardMin.x : cardMax.x, cardCenterY, z == 0 ? cardMin.z : cardMax.z);
                    Vector3 offset = cardToWorld.MultiplyPoint3x4(corner) - rowCenter;
                    var projected = new Vector2(Vector3.Dot(offset, rowRight), Vector3.Dot(offset, rowForward));
                    rowMin = Vector2.Min(rowMin, projected);
                    rowMax = Vector2.Max(rowMax, projected);
                }
            }

            var edgePadding = new Vector2(0.035f, 0.008f);
            rowMin -= edgePadding;
            rowMax += edgePadding;
            Vector3 cFL = rowCenter + rowRight * rowMin.x + rowForward * rowMax.y;
            Vector3 cFR = rowCenter + rowRight * rowMax.x + rowForward * rowMax.y;
            Vector3 cBL = rowCenter + rowRight * rowMin.x + rowForward * rowMin.y;
            Vector3 cBR = rowCenter + rowRight * rowMax.x + rowForward * rowMin.y;

            // Il fascio prosegue appena oltre le targhette, dove lo shader sfuma il bordo.
            float endScale = 1f / CardPlaneV;
            Vector3 tFL = Vector3.LerpUnclamped(bFL, cFL, endScale);
            Vector3 tFR = Vector3.LerpUnclamped(bFR, cFR, endScale);
            Vector3 tBL = Vector3.LerpUnclamped(bBL, cBL, endScale);
            Vector3 tBR = Vector3.LerpUnclamped(bBR, cBR, endScale);

            Color frontWallTint = new Color(0.88f, 0.97f, 1f, 0.50f);
            Color backWallTint = new Color(0.74f, 0.94f, 1f, 0.56f);
            Color sideWallTint = new Color(0.82f, 0.96f, 1f, 0.46f);
            Color innerVeilTint = new Color(0.70f, 0.93f, 1f, 0.24f);
            Color emitterGlowTint = new Color(0.95f, 1f, 1f, 0.78f);

            // Le quattro pareti delimitano il fascio.
            AddQuadWorld(bFL, bFR, tFL, tFR, 0f, 1f, frontWallTint);
            AddQuadWorld(bBR, bBL, tBR, tBL, 0f, 1f, backWallTint);
            AddQuadWorld(bBL, bFL, tBL, tFL, 0f, 1f, sideWallTint);
            AddQuadWorld(bFR, bBR, tFR, tBR, 0f, 1f, sideWallTint);

            // I due piani incrociati e il bagliore alla base danno profondità al fascio.
            AddQuadWorld(bFL, bBR, tFL, tBR, 0f, 1f, innerVeilTint);
            AddQuadWorld(bBL, bFR, tBL, tFR, 0f, 1f, innerVeilTint);

            AddQuadWorld(bBL, bBR, bFL, bFR, 0.08f, 0.65f, emitterGlowTint);

            int activeVerts = quadCount * 4;
            int activeIndices = quadCount * 6;
            dynamicMesh.Clear();
            dynamicMesh.SetVertices(verts, 0, activeVerts);
            dynamicMesh.SetNormals(normals, 0, activeVerts);
            dynamicMesh.SetUVs(0, uvs, 0, activeVerts);
            dynamicMesh.SetColors(colors, 0, activeVerts);
            dynamicMesh.SetTriangles(triangles, 0, activeIndices, 0, calculateBounds: true);
        }

        // Scrive una faccia nella mesh. Lo shader usa la larghezza nei dati UV per sfumarne i bordi.
        private void AddQuadWorld(
            Vector3 bottomLeft,
            Vector3 bottomRight,
            Vector3 topLeft,
            Vector3 topRight,
            float vBottom,
            float vTop,
            Color tint)
        {
            if (quadCount >= MaxQuads)
                return;

            Vector3 bl = transform.InverseTransformPoint(bottomLeft);
            Vector3 br = transform.InverseTransformPoint(bottomRight);
            Vector3 tl = transform.InverseTransformPoint(topLeft);
            Vector3 tr = transform.InverseTransformPoint(topRight);

            Vector3 n = Vector3.Cross(tl - bl, br - bl);
            n = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.forward;

            int i = quadCount * 4;
            verts[i + 0] = bl;
            verts[i + 1] = br;
            verts[i + 2] = tl;
            verts[i + 3] = tr;

            normals[i + 0] = n;
            normals[i + 1] = n;
            normals[i + 2] = n;
            normals[i + 3] = n;

            float bottomWidth = Vector3.Distance(bottomLeft, bottomRight);
            float topWidth = Vector3.Distance(topLeft, topRight);
            uvs[i + 0] = new Vector3(0f, vBottom, bottomWidth);
            uvs[i + 1] = new Vector3(1f, vBottom, bottomWidth);
            uvs[i + 2] = new Vector3(0f, vTop, topWidth);
            uvs[i + 3] = new Vector3(1f, vTop, topWidth);

            Color32 c32 = tint;
            colors[i + 0] = c32;
            colors[i + 1] = c32;
            colors[i + 2] = c32;
            colors[i + 3] = c32;

            quadCount++;
        }

        // Libera le risorse create da questo effetto.
        private void OnDestroy()
        {
            if (dynamicMesh)
                Destroy(dynamicMesh);
            if (ownedFallbackMaterial)
                Destroy(ownedFallbackMaterial);
        }
    }
}
