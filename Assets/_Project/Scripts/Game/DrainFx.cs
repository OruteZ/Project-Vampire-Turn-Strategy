using UnityEngine;

namespace VampireSpawn.Game
{
    // Drain and feed VFX (docs/art/vfx.md 3 #1·#2, 4): a blood vortex on the drained unit, a stream to the vampire.
    public sealed class DrainFx : MonoBehaviour
    {
        // ponytail: #161 compares the baked flipbook (C) with the live shader (D); drop the switch once one is picked.
        public static bool Baked = true;

        const float VortexSize = 1.4f, FeedSize = 1.8f, StreamWidth = 0.7f, FadeSeconds = 0.15f;
        static Material vortexBaked, vortexLive, stream;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), LengthId = Shader.PropertyToID("_Length");

        Transform vortex, ribbon;
        Vector3 from, to;
        float seconds, age;
        MaterialPropertyBlock block;

        public static void Drain(Vector3 from, Vector3 to, float seconds) => Spawn(from, to, VortexSize, seconds, true);
        public static void Feed(Vector3 at, float seconds) => Spawn(at, at, FeedSize, seconds, false);

        static void Spawn(Vector3 from, Vector3 to, float size, float seconds, bool withStream)
        {
            if (seconds <= 0f) return;
            Load();
            var fx = new GameObject("DrainFx").AddComponent<DrainFx>();
            fx.from = from; fx.to = to; fx.seconds = seconds;
            fx.block = new MaterialPropertyBlock();
            fx.vortex = Quad(fx.transform, Baked ? vortexBaked : vortexLive);
            fx.vortex.localScale = Vector3.one * size;
            if (withStream) fx.ribbon = Quad(fx.transform, stream);
            fx.Update();
        }

        static void Load()
        {
            if (stream != null) return;
            vortexLive = new Material(Resources.Load<Shader>("Shaders/DrainVortex"));
            vortexBaked = new Material(vortexLive) { mainTexture = Resources.Load<Texture2D>("Vfx/DrainVortex") };
            vortexBaked.EnableKeyword("_BAKED");
            stream = new Material(Resources.Load<Shader>("Shaders/DrainStream"));
        }

        static Transform Quad(Transform parent, Material material)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.GetComponent<Renderer>().sharedMaterial = material;
            q.transform.SetParent(parent, false);
            return q.transform;
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= seconds) { Destroy(gameObject); return; }
            var cam = Camera.main;
            if (cam == null) return;
            var fade = Mathf.Min(1f, age / FadeSeconds, (seconds - age) / FadeSeconds);
            block.SetFloat(FadeId, fade);

            // Pulled toward the camera so the vortex is not swallowed by the unit's own body.
            var toCam = (cam.transform.position - from).normalized;
            vortex.SetPositionAndRotation(from + toCam * 0.5f, cam.transform.rotation);
            vortex.GetComponent<Renderer>().SetPropertyBlock(block);

            if (ribbon == null) return;
            var a = from + toCam * 0.5f;
            var b = to + (cam.transform.position - to).normalized * 0.5f;
            var dir = b - a;
            var length = dir.magnitude;
            if (length < 0.01f) return;
            dir /= length;
            var normal = Vector3.Cross(dir, Vector3.Cross(cam.transform.position - (a + b) * 0.5f, dir)).normalized;
            ribbon.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(normal, Vector3.Cross(normal, dir)));
            ribbon.localScale = new Vector3(length, StreamWidth, 1f);
            block.SetFloat(LengthId, length);
            ribbon.GetComponent<Renderer>().SetPropertyBlock(block);
        }
    }
}
