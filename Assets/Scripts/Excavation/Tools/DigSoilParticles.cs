using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FossilAR.Excavation
{
    /// <summary>
    /// Emettitore particellare riutilizzabile per granelli di terra e polvere (pala e pennello).
    /// Evita di creare nuovi GameObject ad ogni colpo usando un'unica mesh cubica irregolare.
    /// </summary>
    public sealed class DigSoilParticles : IDisposable
    {
        internal const float SpillGravity = 0.92f;
        private const string DefaultMaterialPath = "Excavation/DigSoil";

        private readonly ParticleSystem particles;
        private readonly Mesh grainMesh;

        // Factory che carica il materiale predefinito in Resources e imposta i layer di atterraggio delle particelle.
        internal static DigSoilParticles Create(Transform owner, Material materialOverride = null)
        {
            var material = materialOverride ? materialOverride : Resources.Load<Material>(DefaultMaterialPath);
            if (!material)
                return null;

            var surfaces = LayerMask.GetMask("Walkable", "Default", StratifiedDigSite.PitGeometryLayerName);
            return new DigSoilParticles(owner, material, surfaces);
        }

        public DigSoilParticles(Transform owner, Material material, LayerMask landingSurfaces = default)
        {
            var effect = new GameObject("Dig_SoilParticles");
            effect.transform.SetParent(owner, false);
            particles = effect.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 64;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.3f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.035f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.38f, 0.24f, 0.12f, 1f), new Color(0.6f, 0.42f, 0.23f, 1f));
            main.gravityModifier = landingSurfaces.value != 0 ? SpillGravity : 0.45f;
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ =
                new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);

            if (landingSurfaces.value != 0)
            {
                var collision = particles.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.collidesWith = landingSurfaces;
                collision.bounce = 0.13f;
                collision.dampen = 0.72f;
                collision.lifetimeLoss = 0.38f;
                collision.radiusScale = 0.65f;
            }

            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            grainMesh = MakeGrainMesh();
            renderer.mesh = grainMesh;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        // Emette uno sbuffo direzionale di granelli (usato sullo scavo e sulla spazzolatura).
        internal void EmitBurst(Vector3 point, Vector3 normal, Color color, int count, float speedScale = 1f)
        {
            if (particles == null || count <= 0)
                return;
            if (!particles.isPlaying)
                particles.Play();

            normal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
            int clamped = Mathf.Clamp(count, 1, 24);
            for (int i = 0; i < clamped; i++)
            {
                var sideways = Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere, normal);
                var tint = Color.Lerp(color * 0.78f, color * 1.18f, UnityEngine.Random.value);
                tint.a = 1f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = point + normal * 0.02f + sideways * 0.045f,
                    velocity = (normal * UnityEngine.Random.Range(0.45f, 0.95f) + sideways * 0.38f) * speedScale,
                    startLifetime = UnityEngine.Random.Range(0.26f, 0.48f),
                    startSize = UnityEngine.Random.Range(0.01f, 0.028f),
                    startColor = tint
                };
                particles.Emit(emit, 1);
            }
        }

        // Emette un getto di terra che cade dal bordo della pala durante lo scarico.
        internal void EmitSpill(Vector3 lip, Vector3 velocity, Color color)
        {
            if (!particles.isPlaying)
                particles.Play();

            for (int i = 0; i < 28; i++)
            {
                var tint = Color.Lerp(color * 0.75f, color * 1.2f, UnityEngine.Random.value);
                tint.a = 1f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = lip + UnityEngine.Random.insideUnitSphere * 0.035f,
                    velocity = velocity * UnityEngine.Random.Range(0.65f, 1.3f) + UnityEngine.Random.insideUnitSphere * 0.22f,
                    startLifetime = UnityEngine.Random.Range(0.55f, 0.92f),
                    startSize = UnityEngine.Random.Range(0.008f, 0.036f),
                    startColor = tint
                };
                particles.Emit(emit, 1);
            }
        }

        // Crea una piccola mesh cubica irregolare usata come particella di terra senza bisogno di texture.
        private static Mesh MakeGrainMesh()
        {
            var mesh = new Mesh { name = "Dig_SoilGrain" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.4f, -0.5f), new Vector3(0.5f, -0.4f, -0.5f),
                new Vector3(0.5f, 0.4f, -0.5f), new Vector3(-0.5f, 0.4f, -0.5f),
                new Vector3(-0.4f, -0.5f, 0.5f), new Vector3(0.4f, -0.5f, 0.5f),
                new Vector3(0.4f, 0.5f, 0.4f), new Vector3(-0.4f, 0.5f, 0.4f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2,
                0, 4, 7, 0, 7, 3, 1, 2, 6, 1, 6, 5
            };
            mesh.uv = new Vector2[8];
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            if (particles != null) Object.Destroy(particles.gameObject);
            if (grainMesh != null) Object.Destroy(grainMesh);
        }
    }
}
