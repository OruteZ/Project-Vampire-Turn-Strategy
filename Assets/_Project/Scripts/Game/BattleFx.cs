using UnityEngine;

namespace VampireSpawn.Game
{
    // One short low-poly particle burst per battle event (docs/art/vfx.md 3). A fixed seed keeps the same event looking the same (vfx.md 1).
    public static class BattleFx
    {
        enum Spread { Ball, Up, Ground }

        readonly struct Burst
        {
            public readonly int Count;
            public readonly Spread Spread;
            public readonly float Radius, Speed, Life, Size, Gravity, EndSize;
            public readonly Color Color;
            public readonly bool Puff, Gather;
            public readonly Vector3 Drift;

            // gather: every particle starts on the sphere's surface with exactly this speed and life (a negative speed flies inward).
            // drift: a speed all of them share, unfaded until they arrive.
            public Burst(int count, Spread spread, float radius, float speed, float life, float size, float gravity, Color color, bool puff, float endSize = -1f, bool gather = false, Vector3 drift = default)
            {
                Drift = drift;
                Count = count; Spread = spread; Radius = radius; Speed = speed; Life = life; Size = size; Gravity = gravity; Color = color; Puff = puff; Gather = gather;
                EndSize = endSize >= 0f ? endSize : puff ? 1.5f : 0f;
            }
        }

        // vfx.md 1 colour promise: blood dark red, silver/heal white and pale gold, earth grey-brown.
        static readonly Color White = new Color(1f, 1f, 1f, 0.9f), Spark = new Color(1f, 0.85f, 0.45f), Grit = new Color(0.3f, 0.25f, 0.2f), Soil = new Color(0.45f, 0.4f, 0.33f, 0.75f),
            Blood = new Color(0.45f, 0.03f, 0.05f), BloodFog = new Color(0.32f, 0.02f, 0.05f, 0.8f), Bone = new Color(0.85f, 0.82f, 0.72f, 0.85f),
            Silver = new Color(0.88f, 0.93f, 1f, 0.95f), Gold = new Color(1f, 0.88f, 0.55f),
            Soot = new Color(0.15f, 0.12f, 0.15f, 0.7f), Ash = new Color(0.55f, 0.55f, 0.58f, 0.75f),
            Iron = new Color(0.5f, 0.5f, 0.53f);

        static readonly Burst Flash = new Burst(4, Spread.Ball, 0.05f, 1f, 0.18f, 0.6f, 0f, White, true);
        static readonly Burst Sparks = new Burst(8, Spread.Ball, 0.1f, 4f, 0.35f, 0.14f, 1.5f, Spark, false);
        static readonly Burst Chips = new Burst(8, Spread.Ball, 0.1f, 3f, 0.45f, 0.18f, 1.5f, Grit, false);
        static readonly Burst Gore = new Burst(12, Spread.Ball, 0.1f, 3.5f, 0.5f, 0.12f, 2f, Blood, false);
        static readonly Burst BoneDust = new Burst(7, Spread.Ball, 0.15f, 1.2f, 0.6f, 0.35f, 0.2f, Bone, true);
        static readonly Burst SilverFlash = new Burst(4, Spread.Ball, 0.05f, 1.2f, 0.22f, 0.7f, 0f, Silver, true);
        static readonly Burst SilverSparks = new Burst(10, Spread.Up, 0.15f, 3.5f, 0.6f, 0.1f, -0.3f, Gold, false);
        static readonly Burst DarkSmoke = new Burst(8, Spread.Ball, 0.2f, 0.9f, 0.9f, 0.55f, -0.1f, Soot, true);
        static readonly Burst Dust = new Burst(9, Spread.Ground, 0.3f, 1.4f, 0.7f, 0.38f, 0f, Soil, true);
        static readonly Burst BigDust = new Burst(14, Spread.Ground, 0.5f, 2f, 0.9f, 0.5f, 0f, Soil, true);
        static readonly Burst Smoke = new Burst(10, Spread.Ball, 0.3f, 1f, 0.8f, 0.6f, -0.1f, Ash, true);
        static readonly Burst Mist = new Burst(12, Spread.Ground, 0.3f, 0.5f, 1.2f, 0.55f, -0.35f, BloodFog, true);
        static readonly Burst Motes = new Burst(8, Spread.Up, 0.35f, 0.8f, 1f, 0.14f, -0.4f, Gold, true, 1f);
        static readonly Burst SilverMotes = new Burst(8, Spread.Up, 0.35f, 0.8f, 1f, 0.14f, -0.4f, Silver, true, 1f);
        static readonly Burst Shards = new Burst(7, Spread.Up, 0.1f, 3f, 0.45f, 0.13f, 2f, Iron, false);
        static readonly Burst Bats = new Burst(8, Spread.Up, 0.3f, 2.5f, 1.4f, 0.6f, -0.2f, Color.white, false, 1f);

        const float RingSize = 2.2f, RepelSize = 2.8f;

        public static void MeleeHit(Vector3 body) { Play(Flash, body); Play(Sparks, body); }
        public static void RangedHit(Vector3 body) => Play(Chips, body);
        public static void Wound(Vector3 body, bool bones) => Play(bones ? BoneDust : Gore, body);
        public static void SilverHit(Vector3 body) { Play(SilverFlash, body); Play(SilverSparks, body); }
        public static void Execute(Vector3 body) => Play(DarkSmoke, body);
        public static void Earth(Vector3 feet) => Play(Dust, feet);
        public static void Rise(Vector3 feet) => Play(Mist, feet);
        public static void Shift(Vector3 body) => Play(Smoke, body);
        public static void Trap(Vector3 feet) { Play(Shards, feet + Vector3.up * 0.2f); Play(Dust, feet); }
        public static void Heal(Vector3 feet, float seconds) { GroundFx.Ring(feet, RingSize, seconds, Gold); Play(Motes, feet); }
        public static void Ring(Vector3 feet, float seconds) { GroundFx.Ring(feet, RingSize, seconds, Silver); Play(SilverMotes, feet); }
        public static void Chain(Vector3 feet, float seconds) { GroundFx.Ring(feet, RingSize, seconds, Silver); Play(Shards, feet + Vector3.up * 0.2f); }
        public static void Repel(Vector3 feet, float seconds) => GroundFx.Ring(feet, RepelSize, seconds, Silver);

        // docs/art/ui-style.md 8-9 2 새겨짐: embers thrown up off the brand as it sears in.
        static readonly Burst Embers = new Burst(8, Spread.Up, 0.6f, 1.6f, 0.6f, 0.06f, -0.3f, Spark, false);
        public static void Sear(Vector3 feet) => Play(Embers, feet + Vector3.up * 0.05f);

        // docs/systems/props.md 5: the ring runs out to the six hexes it hurts, whose far edge is 2.6 radii off.
        static readonly Color Fire = new Color(1f, 0.45f, 0.1f, 0.95f);
        static readonly Burst BlastFlash = new Burst(5, Spread.Ball, 0.1f, 1.5f, 0.2f, 1.8f, 0f, new Color(1f, 0.9f, 0.6f, 0.95f), true);
        static readonly Burst Fireball = new Burst(16, Spread.Ball, 0.4f, 3.2f, 0.55f, 1f, -0.2f, Fire, true, 1.3f);
        static readonly Burst Cinders = new Burst(22, Spread.Up, 0.4f, 6f, 0.9f, 0.13f, 1.6f, Spark, false);
        static readonly Burst BlackSmoke = new Burst(14, Spread.Up, 0.6f, 1.3f, 1.8f, 1.1f, -0.15f, Soot, true, 1.8f);

        public static void Blast(Vector3 feet, float hexSize)
        {
            var body = feet + Vector3.up * 0.4f;
            GroundFx.Ring(feet, 5.2f * hexSize, 0.45f, Fire);
            Play(BlackSmoke, body);
            Play(Fireball, body);
            Play(BlastFlash, body);
            Play(Cinders, body);
        }

        public static void MarkPrey(Vector3 feet, Vector3 body, float seconds)
        {
            if (seconds <= 0f) return;
            GroundFx.Ring(feet, RingSize, seconds, Screens.Ui.Blood);
            Play(new Burst(14, Spread.Ball, GatherRadius, -GatherRadius / seconds, seconds, 0.18f, 0f, Screens.Ui.Blood, true, 0.4f, true), body);
        }

        // docs/ui/upgrade.md 6-4: the barracks purchase, a heal grown into a level-up (wider ring, rising sparks and motes along the body).
        static readonly Burst Rising = new Burst(24, Spread.Up, 0.6f, 2.2f, 1.3f, 0.12f, -0.6f, Gold, false);
        static readonly Burst Glow = new Burst(14, Spread.Ground, 0.7f, 0.4f, 1.6f, 0.16f, -0.8f, Gold, true, 0.6f);
        const float UpgradeRing = 3f, UpgradeSeconds = 1.2f;

        public static void Upgrade(Vector3 feet)
        {
            GroundFx.Ring(feet, UpgradeRing, UpgradeSeconds, Gold);
            Play(Rising, feet);
            Play(Glow, feet + Vector3.up * 0.1f);
            Play(SilverFlash, feet + Vector3.up * 0.9f);
        }

        public static void Wake(Vector3 feet, GameObject bats)
        {
            Play(BigDust, feet);
            if (bats != null) Play(Bats, feet + Vector3.up * 0.5f, bats);
        }

        // vfx.md 4: the bats' dark grey sheet with a little red (vampire = dark red); the prefab flaps by cycles over its 20 s lifetime, so a short burst needs a fixed rate.
        static readonly Color BatTint = new Color(1f, 0.6f, 0.6f);
        const float FlapFps = 16f, GatherRadius = 1.2f, BatSize = 0.45f;
        static readonly Burst Scatter = new Burst(10, Spread.Up, 0.3f, 2.5f, 1.4f, BatSize, -0.2f, BatTint, false, 1f);

        // vfx.md 4 사라짐: smoke and bats scattering upward from the body.
        public static void BatsOut(Vector3 body, GameObject bats)
        {
            Play(Smoke, body);
            if (bats != null) Play(Scatter, body, bats);
        }

        // vfx.md 4 나타남: bats from a ball around the body that all reach its centre in seconds.
        public static void BatsIn(Vector3 body, GameObject bats, float seconds)
        {
            if (bats != null && seconds > 0f) Play(new Burst(10, Spread.Ball, GatherRadius, -GatherRadius / seconds, seconds, BatSize, 0f, BatTint, false, 0f, true), body, bats);
        }

        // vfx.md 5: a flock that flies from one body to another in seconds, bowing height above the line between them.
        public static void BatsFly(Vector3 from, Vector3 to, int count, float height, float seconds, GameObject bats)
        {
            if (bats == null || seconds <= 0f) return;
            var gravity = 8f * height / (seconds * seconds);
            var drift = (to - from) / seconds + Vector3.up * (gravity * seconds * 0.5f);
            Play(new Burst(count, Spread.Ball, 0.5f, 0f, seconds, BatSize, gravity / -Physics.gravity.y, BatTint, false, 1f, true, drift), from, bats);
        }

        // vfx.md 5-4: the ring runs out over every hex within reach.
        public static void Rally(Vector3 feet, int reach, float hexSize, float seconds) =>
            GroundFx.Ring(feet, (reach * 2 + 1) * 1.88f * hexSize, seconds, Screens.Ui.Blood);

        public static void Called(Vector3 feet, float seconds) { GroundFx.Ring(feet, RingSize, seconds, Screens.Ui.Blood); Play(Mist, feet); }

        static Material material;
        static Mesh chunk, puff;

        // prefab: borrow a Synty effect's look (material, texture animation) and replace its looping ambient emission with this burst.
        static void Play(in Burst b, Vector3 at, GameObject prefab = null)
        {
            var go = prefab != null ? Object.Instantiate(prefab) : new GameObject("BattleFx");
            go.transform.SetPositionAndRotation(at, Quaternion.identity);
            if (!go.TryGetComponent<ParticleSystem>(out var ps)) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.prewarm = false;
            main.duration = 0.1f;
            main.startDelay = 0f;
            main.startLifetime = b.Gather ? new ParticleSystem.MinMaxCurve(b.Life) : new ParticleSystem.MinMaxCurve(b.Life * 0.7f, b.Life);
            main.startSpeed = b.Gather ? new ParticleSystem.MinMaxCurve(b.Speed) : new ParticleSystem.MinMaxCurve(b.Speed * 0.5f, b.Speed);
            main.startSize3D = false;
            main.startSize = new ParticleSystem.MinMaxCurve(b.Size * 0.7f, b.Size);
            main.startColor = b.Color;
            main.gravityModifier = b.Gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = b.Count;
            main.stopAction = ParticleSystemStopAction.Destroy;
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 7;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)b.Count) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.radius = b.Radius;
            shape.position = Vector3.zero;
            shape.scale = Vector3.one;
            switch (b.Spread)
            {
                case Spread.Ball: shape.shapeType = ParticleSystemShapeType.Sphere; shape.rotation = Vector3.zero; break;
                case Spread.Up: shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 30f; shape.rotation = new Vector3(-90f, 0f, 0f); break;
                default: shape.shapeType = ParticleSystemShapeType.Circle; shape.rotation = new Vector3(90f, 0f, 0f); break;
            }
            if (b.Gather)
            {
                shape.radiusThickness = shape.randomDirectionAmount = shape.sphericalDirectionAmount = 0f;
                // The bat prefab collides with the world, which would stop some short of the centre.
                var hit = ps.collision;
                hit.enabled = false;
            }

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, b.Drift != Vector3.zero ? 0.95f : 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, b.Puff ? 0.7f : 1f, 1f, b.EndSize));
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = b.Drift != Vector3.zero;
            velocity.space = ParticleSystemSimulationSpace.World;
            (velocity.x, velocity.y, velocity.z) = (b.Drift.x, b.Drift.y, b.Drift.z);
            var noise = ps.noise;
            noise.enabled = false;

            if (prefab != null)
            {
                var flap = ps.textureSheetAnimation;
                flap.timeMode = ParticleSystemAnimationTimeMode.FPS;
                flap.fps = FlapFps;
            }
            else
            {
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.renderMode = ParticleSystemRenderMode.Mesh;
                if (chunk == null) chunk = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                if (material == null) material = new Material(Resources.Load<Shader>("Shaders/FxUnlit"));
                r.mesh = b.Puff ? Puff() : chunk;
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            ps.Play(true);
        }

        // Icosahedron with flat facets: the low-poly puff for smoke, dust and flashes.
        static Mesh Puff()
        {
            if (puff != null) return puff;
            var t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] f = { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
            var verts = new Vector3[f.Length];
            var tris = new int[f.Length];
            for (var i = 0; i < f.Length; i += 3)
            {
                Vector3 a = v[f[i]].normalized * 0.5f, b = v[f[i + 1]].normalized * 0.5f, c = v[f[i + 2]].normalized * 0.5f;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f) (b, c) = (c, b);
                verts[i] = a; verts[i + 1] = b; verts[i + 2] = c;
                tris[i] = i; tris[i + 1] = i + 1; tris[i + 2] = i + 2;
            }
            puff = new Mesh { name = "FxPuff", vertices = verts, triangles = tris };
            puff.RecalculateNormals();
            return puff;
        }
    }
}
