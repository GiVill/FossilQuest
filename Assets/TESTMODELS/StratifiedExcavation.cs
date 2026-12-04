using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace FossilAR.TestExcavation
{
    [DisallowMultipleComponent]
    public sealed class StratifiedExcavation : MonoBehaviour
    {
        [Serializable]
        public sealed class SoilPatch
        {
            public MeshCollider collider;
            [Range(0, 2)] public int layer;
        }

        [Serializable]
        public sealed class Rock
        {
            public Transform root;
            public MeshCollider impactCollider;
            public GameObject intact;
            public GameObject cracked;
            public GameObject opened;
            public Transform[] shards;
            public GameObject fossil;
            [NonSerialized] public Color dust;
            [NonSerialized] public int hits;
            [NonSerialized] public Vector3 centre;
            [NonSerialized] public float bottomOffset;
        }

        [Serializable]
        public sealed class BuriedFind
        {
            public GameObject fossil;
            public Vector3 sample;
        }

        [SerializeField] SoilPatch[] patches;
        [SerializeField] Rock[] rocks;
        [SerializeField] BuriedFind[] finds;
        [SerializeField] Mesh[] piles;
        [SerializeField] Material[] soils;
        [SerializeField] Material particleMaterial;
        [SerializeField] LayerMask walkable;
        [SerializeField] LayerMask solidSurfaces;
        [SerializeField, Min(2)] int hitsToOpen = 2;
        [SerializeField, Min(.1f)] float pileDuration = 3f;

        readonly Dictionary<Collider, SoilPatch> soilByCollider = new();
        readonly Dictionary<Collider, Rock> rockByCollider = new();
        const float SoilGravity = .92f;
        StratifiedParticles particles;
        StratifiedParticles soilParticles;

        void Awake()
        {
            foreach (var patch in patches) soilByCollider.Add(patch.collider, patch);
            foreach (var rock in rocks)
            {
                var bounds = rock.impactCollider.sharedMesh.bounds;
                rock.centre = rock.root.TransformPoint(bounds.center);
                rock.bottomOffset = rock.root.position.y - rock.root.TransformPoint(
                    new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)).y;
                rock.dust = SurfaceColor(rock.intact.GetComponentInChildren<Renderer>(true).sharedMaterial);
                rockByCollider.Add(rock.impactCollider, rock);
            }
        }

        void Start()
        {
            Physics.SyncTransforms();
            RevealFinds();
        }

        void OnDestroy()
        {
            particles?.Dispose();
            soilParticles?.Dispose();
        }

        internal bool TryContactSoil(Vector3 from, Vector3 to, out Collider target)
        {
            target = null;
            if (!TraceTip(from, to, .032f, out var hit) ||
                !soilByCollider.ContainsKey(hit.collider) || hit.normal.y < .22f ||
                !SurfaceBelow(hit.point, out var top) || top.collider != hit.collider)
                return false;
            target = hit.collider;
            return true;
        }

        internal bool TryScoop(Collider target, out int layer)
        {
            layer = -1;
            if (!target || !target.enabled || !soilByCollider.TryGetValue(target, out var patch))
                return false;

            layer = patch.layer;
            target.enabled = false;
            target.gameObject.SetActive(false);
            RevealFinds();
            return true;
        }

        internal bool TryStrikeRock(Vector3 from, Vector3 to)
        {
            if (!TraceTip(from, to, .044f, out var hit) ||
                !rockByCollider.TryGetValue(hit.collider, out var rock))
                return false;

            rock.hits++;
            rock.intact.SetActive(false);
            bool open = rock.hits >= hitsToOpen;
            rock.cracked.SetActive(!open);
            rock.opened.SetActive(open);
            if (open)
            {
                rock.impactCollider.enabled = false;
                if (rock.fossil)
                {
                    rock.fossil.transform.SetParent(transform, true);
                    rock.fossil.SetActive(true);
                }
            }
            Particles.EmitBurst(hit.point, (hit.normal + Vector3.up * .5f).normalized,
                .65f, .45f, rock.dust, open ? 13 : 8, .42f);
            ScatterShards(rock, hit.point, open);
            return true;
        }

        bool TraceTip(Vector3 from, Vector3 to, float reach, out RaycastHit hit)
        {
            var movement = to - from;
            return Physics.Raycast(from, movement.normalized, out hit, movement.magnitude + reach,
                solidSurfaces, QueryTriggerInteraction.Ignore);
        }

        bool SurfaceBelow(Vector3 point, out RaycastHit hit) =>
            Physics.Raycast(point + Vector3.up * 3f, Vector3.down, out hit, 6f,
                walkable, QueryTriggerInteraction.Ignore);

        void RevealFinds()
        {
            foreach (var rock in rocks)
            {
                if (!SurfaceBelow(rock.centre, out var surface)) continue;
                if (soilByCollider.TryGetValue(surface.collider, out var soil) && soil.layer == 0) continue;
                var position = rock.root.position;
                position.y = surface.point.y + rock.bottomOffset - .008f;
                if (!rock.root.gameObject.activeSelf || position.y < rock.root.position.y - .015f)
                    rock.root.position = position;
                if (!rock.root.gameObject.activeSelf) rock.root.gameObject.SetActive(true);
            }

            foreach (var find in finds)
            {
                if (!find.fossil || find.fossil.activeSelf ||
                    !SurfaceBelow(transform.TransformPoint(find.sample), out var ground) ||
                    soilByCollider.ContainsKey(ground.collider))
                    continue;
                find.fossil.SetActive(true);
                var render = find.fossil.GetComponentInChildren<Renderer>();
                if (render.bounds.min.y < ground.point.y)
                    find.fossil.transform.position += Vector3.up * (ground.point.y - render.bounds.min.y + .02f);
            }
        }

        StratifiedParticles Particles => particles ??= new StratifiedParticles(transform, particleMaterial);

        internal void Spill(Vector3 from, Vector3 bladeUp, Vector3 bladeTip, int layer)
        {
            Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, bladeUp);
            Vector3 towardTip = Vector3.ProjectOnPlane(bladeTip - from, bladeUp);
            Vector3 releaseDirection = downhill.sqrMagnitude > .01f ? downhill.normalized : towardTip.normalized;
            float distanceToLip = Mathf.Clamp(towardTip.magnitude * .72f, .045f, .105f);
            Vector3 lip = from + releaseDirection * distanceToLip + bladeUp * .019f;
            Vector3 velocity = releaseDirection * .49f + Vector3.down * .21f;
            StartCoroutine(ReleaseSoil(lip, velocity, SurfaceColor(soils[layer])));
            StartCoroutine(LandSoil(lip, velocity, layer));
        }

        IEnumerator ReleaseSoil(Vector3 lip, Vector3 velocity, Color color)
        {
            var emitter = soilParticles ??= new StratifiedParticles(transform, particleMaterial, SoilGravity, walkable);
            const int Batches = 5;
            Vector3 direction = velocity.normalized;
            float speed = velocity.magnitude;
            for (int burst = 0; burst < Batches; burst++)
            {
                emitter.EmitBurst(lip, direction, speed, .92f, color, 6, .28f, .007f, .021f, .028f);
                emitter.EmitBurst(lip, direction, speed * .88f, .90f, color, 2, .19f, .026f, .042f, .027f);
                if (burst + 1 < Batches) yield return new WaitForSeconds(.052f);
            }
        }

        static Color SurfaceColor(Material material)
        {
            if (material.HasColor("baseColorFactor")) return material.GetColor("baseColorFactor");
            if (material.HasColor("_BaseColor")) return material.GetColor("_BaseColor");
            return material.color;
        }

        IEnumerator LandSoil(Vector3 from, Vector3 velocity, int layer)
        {
            Vector3 previous = from;
            float time = 0;
            while (time < 1.25f)
            {
                yield return null;
                time += Time.deltaTime;
                Vector3 current = from + velocity * time + Physics.gravity * (.5f * SoilGravity * time * time);
                Vector3 segment = current - previous;
                if (Physics.Raycast(previous, segment.normalized, out var hit, segment.magnitude,
                        walkable, QueryTriggerInteraction.Ignore))
                {
                    StartCoroutine(ShowPile(hit, velocity, layer));
                    yield break;
                }
                previous = current;
            }
        }

        IEnumerator ShowPile(RaycastHit hit, Vector3 velocity, int layer)
        {
            var pile = new GameObject("Cumulo di terra");
            pile.transform.SetParent(transform);
            Vector3 alongSurface = Vector3.ProjectOnPlane(velocity, hit.normal);
            var rotation = alongSurface.sqrMagnitude > .001f
                ? Quaternion.LookRotation(alongSurface, hit.normal) * Quaternion.Euler(0, 90f, 0)
                : Quaternion.FromToRotation(Vector3.up, hit.normal);
            Vector3 contact = hit.point + hit.normal * .0025f;

            pile.transform.SetPositionAndRotation(contact, rotation * Quaternion.Euler(0, Random.Range(-15f, 15f), 0));
            pile.AddComponent<MeshFilter>().sharedMesh = piles[layer];
            var renderer = pile.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = soils[layer];
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            float started = Time.time;
            const float SettleTime = .19f;
            while (Time.time - started < SettleTime)
            {
                float progress = Mathf.SmoothStep(0, 1, (Time.time - started) / SettleTime);
                float spread = Mathf.Lerp(.78f, 1f, progress);
                pile.transform.localScale = new Vector3(spread, Mathf.Lerp(.20f, 1f, progress), spread);
                yield return null;
            }
            pile.transform.localScale = Vector3.one;
            yield return new WaitForSeconds(pileDuration);

            started = Time.time;
            const float SinkTime = .36f;
            while (Time.time - started < SinkTime)
            {
                float progress = Mathf.SmoothStep(0, 1, (Time.time - started) / SinkTime);
                pile.transform.position = contact - hit.normal * (.022f * progress);
                pile.transform.localScale = new Vector3(1, Mathf.Lerp(1, .14f, progress), 1);
                yield return null;
            }
            Destroy(pile);
        }

        void ScatterShards(Rock rock, Vector3 impact, bool opening)
        {
            int count = opening ? rock.shards.Length : Mathf.Min(3, rock.shards.Length);
            for (int i = 0; i < count; i++)
            {
                var source = rock.shards[i];
                var shard = Instantiate(source.gameObject, source.position, source.rotation, transform);
                shard.SetActive(true);
                Vector3 direction = Vector3.ProjectOnPlane(source.position - rock.centre, Vector3.up).normalized;
                StartCoroutine(MoveShard(shard.transform, impact, direction));
            }
        }

        IEnumerator MoveShard(Transform shard, Vector3 impact, Vector3 direction)
        {
            Vector3 destination = shard.position;
            if (SurfaceBelow(destination, out var ground))
                destination.y = ground.point.y + .025f;
            Vector3 from = impact + direction * .05f;
            Vector3 scale = shard.localScale;
            float started = Time.time;
            while (Time.time - started < .27f)
            {
                float t = (Time.time - started) / .27f;
                shard.position = Vector3.Lerp(from, destination, t) + Vector3.up * Mathf.Sin(t * Mathf.PI) * .13f;
                yield return null;
            }
            shard.position = destination;
            yield return new WaitForSeconds(2.1f);
            started = Time.time;
            while (Time.time - started < .45f)
            {
                shard.localScale = scale * (1 - (Time.time - started) / .45f);
                yield return null;
            }
            Destroy(shard.gameObject);
        }
    }
}
