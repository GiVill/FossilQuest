using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FossilAR.Excavation
{
    // One reusable emitter per site; no per-hit GameObjects or debris colliders.
    public sealed class DigSoilParticles : IDisposable
    {
        readonly ParticleSystem particles;
        readonly Mesh grainMesh;

        public DigSoilParticles(Transform owner, Material material)
        {
            var effect = new GameObject("Dig_SoilParticles");
            effect.transform.SetParent(owner, false);
            particles = effect.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = .6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.maxParticles = 64;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.18f, .3f);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.015f, .035f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.38f, .24f, .12f, 1), new Color(.6f, .42f, .23f, 1));
            main.gravityModifier = .45f;
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ =
                new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var emission = particles.emission; emission.enabled = false;
            var shape = particles.shape; shape.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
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

        public void Emit(Vector3 point, Vector3 normal, int count)
        {
            if (particles == null || count <= 0) return;
            if (!particles.isPlaying) particles.Play();
            normal = normal.sqrMagnitude > .0001f ? normal.normalized : Vector3.up;
            for (int i = 0; i < Mathf.Clamp(count, 1, 24); i++)
            {
                var sideways = Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere, normal);
                var emit = new ParticleSystem.EmitParams {
                    position = point + normal * .025f + sideways * .035f,
                    velocity = normal * UnityEngine.Random.Range(.6f, 1f) + sideways * .3f
                };
                particles.Emit(emit, 1);
            }
        }

        static Mesh MakeGrainMesh()
        {
            // Small irregular chunks, with no texture dependency or transparent overdraw.
            var mesh = new Mesh { name = "Dig_SoilGrain" };
            mesh.vertices = new[] {
                new Vector3(-.5f,-.4f,-.5f), new Vector3(.5f,-.4f,-.5f),
                new Vector3(.5f,.4f,-.5f), new Vector3(-.5f,.4f,-.5f),
                new Vector3(-.4f,-.5f,.5f), new Vector3(.4f,-.5f,.5f),
                new Vector3(.4f,.5f,.4f), new Vector3(-.4f,.5f,.4f)
            };
            mesh.triangles = new[] {
                0,2,1, 0,3,2, 4,5,6, 4,6,7,
                0,1,5, 0,5,4, 3,7,6, 3,6,2,
                0,4,7, 0,7,3, 1,2,6, 1,6,5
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
