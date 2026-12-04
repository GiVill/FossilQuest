using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace FossilAR.TestExcavation
{
    internal sealed class StratifiedParticles : IDisposable
    {
        readonly ParticleSystem particles;
        readonly Mesh grain;

        public StratifiedParticles(Transform parent, Material material, float gravity = .45f,
            LayerMask landingSurfaces = default)
        {
            var emitter = new GameObject(landingSurfaces.value == 0 ? "Detriti dello scavo" : "Terriccio in caduta");
            emitter.transform.SetParent(parent, false);
            particles = emitter.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 128;
            main.gravityModifier = gravity;
            if (landingSurfaces.value != 0)
            {
                var collision = particles.collision;
                collision.enabled = true;
                collision.type = ParticleSystemCollisionType.World;
                collision.collidesWith = landingSurfaces;
                collision.quality = ParticleSystemCollisionQuality.High;
                collision.bounce = .13f;
                collision.dampen = .72f;
                collision.lifetimeLoss = .38f;
                collision.radiusScale = .65f;
            }

            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1,
                new AnimationCurve(new Keyframe(0, 1), new Keyframe(.72f, .85f), new Keyframe(1, 0)));

            grain = new Mesh { name = "Grano di terra" };
            grain.vertices = new[] { Vector3.up * .5f, Vector3.down * .3f, Vector3.right * .5f,
                Vector3.forward * .4f, Vector3.left * .35f, Vector3.back * .45f };
            grain.triangles = new[] { 0, 3, 2, 0, 4, 3, 0, 5, 4, 0, 2, 5,
                1, 2, 3, 1, 3, 4, 1, 4, 5, 1, 5, 2 };
            grain.uv = new Vector2[6];
            grain.RecalculateNormals();
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = grain;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void EmitBurst(Vector3 point, Vector3 direction, float speed, float lifetime,
            Color color, int count, float spread, float minSize = .012f, float maxSize = .032f,
            float originJitter = .026f)
        {
            if (!particles.isPlaying) particles.Play();
            for (int i = 0; i < count; i++)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = point + Random.insideUnitSphere * originJitter,
                    velocity = direction * speed + Random.insideUnitSphere * spread,
                    startLifetime = lifetime * Random.Range(.75f, 1f),
                    startSize = Random.Range(minSize, maxSize),
                    startColor = Color.Lerp(color * .82f, color * 1.25f, Random.value)
                };
                emit.startColor = new Color32(emit.startColor.r, emit.startColor.g, emit.startColor.b, 255);
                particles.Emit(emit, 1);
            }
        }

        public void Dispose()
        {
            if (particles) Object.Destroy(particles.gameObject);
            if (grain) Object.Destroy(grain);
        }
    }
}
