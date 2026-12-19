using UnityEngine;

namespace VampireSpawn.Game
{
    // Shader effects laid flat on the ground (docs/art/vfx.md 1, 3 #1·#2·#10·#11): a quad standing in front of a unit gets pierced by its model.
    public sealed class GroundFx : MonoBehaviour
    {
        const float VortexSize = 2.6f, FeedSize = 3f, Lift = 0.05f, FadeSeconds = 0.15f;
        static Material vortexMat, ringMat;
        static readonly int FadeId = Shader.PropertyToID("_Fade"),
            ProgressId = Shader.PropertyToID("_Progress"), ColorId = Shader.PropertyToID("_Color");

        Transform disc;
        Vector3 at;
        float seconds, age;
        MaterialPropertyBlock block;

        public static void Drain(Vector3 at, float seconds) => Spawn(Mat(ref vortexMat, "DrainVortex"), at, VortexSize, seconds, Color.white);
        public static void Feed(Vector3 at, float seconds) => Spawn(Mat(ref vortexMat, "DrainVortex"), at, FeedSize, seconds, Color.white);
        public static void Ring(Vector3 at, float size, float seconds, Color color) => Spawn(Mat(ref ringMat, "GroundRing"), at, size, seconds, color);

        static Material Mat(ref Material m, string shader) => m != null ? m : m = new Material(Resources.Load<Shader>("Shaders/" + shader));

        static void Spawn(Material material, Vector3 at, float size, float seconds, Color color)
        {
            if (seconds <= 0f) return;
            var fx = new GameObject("GroundFx").AddComponent<GroundFx>();
            fx.at = at; fx.seconds = seconds;
            fx.block = new MaterialPropertyBlock();
            fx.block.SetColor(ColorId, color);
            fx.disc = Quad(fx.transform, material);
            fx.disc.localScale = Vector3.one * size;
            fx.Update();
        }

        static Transform Quad(Transform parent, Material material)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.GetComponent<Renderer>().sharedMaterial = material;
            q.transform.SetParent(parent, false);
            return q.transform;
        }

        // docs/art/ui-style.md 8-9 2: the prey's brand, a child of its unit so it follows wherever the prey walks.
        public sealed class Sigil : MonoBehaviour
        {
            const float Span = 0.75f, SearSeconds = 0.3f;
            static Material mat;
            static readonly int GlowId = Shader.PropertyToID("_Glow"), SearId = Shader.PropertyToID("_Sear");
            Renderer quad;
            MaterialPropertyBlock block;
            float searT0 = -99f, fadeT0 = -99f, fadeSeconds;
            bool fading;

            public static Sigil Create(Transform unit, float hexSize)
            {
                var s = new GameObject("Prey Sigil").AddComponent<Sigil>();
                s.transform.SetParent(unit, false);
                s.transform.localPosition = Vector3.up * UnitView.RingLift;
                var q = Quad(s.transform, Mat(ref mat, "PreySigil"));
                q.localRotation = Quaternion.Euler(90f, 0f, 0f);
                q.localScale = Vector3.one * (2f * Span * hexSize);
                s.quad = q.GetComponent<Renderer>();
                s.quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s.block = new MaterialPropertyBlock();
                return s;
            }

            public void Show(bool sear)
            {
                gameObject.SetActive(true);
                fading = false;
                searT0 = sear ? Time.unscaledTime : -99f;
                Update();
            }

            public void Hide(float seconds)
            {
                if (!gameObject.activeSelf || fading) return;
                fading = true;
                fadeT0 = Time.unscaledTime;
                fadeSeconds = Mathf.Max(0.01f, seconds);
            }

            void Update()
            {
                var now = Time.unscaledTime;
                var fade = fading ? 1f - (now - fadeT0) / fadeSeconds : 1f;
                if (fade <= 0f) { gameObject.SetActive(false); return; }
                block.SetFloat(FadeId, fade);
                block.SetFloat(SearId, Mathf.Clamp01((now - searT0) / SearSeconds));
                // ui-style.md 8-9 2: breathes on the full-moon pulse (12), 70% to 100%.
                block.SetFloat(GlowId, (Screens.Fx.PulseK() - 0.9f) / 0.2f);
                quad.SetPropertyBlock(block);
            }
        }

        void Update()
        {
            age += Time.deltaTime;
            if (age >= seconds) { Destroy(gameObject); return; }
            block.SetFloat(FadeId, Mathf.Min(1f, age / FadeSeconds, (seconds - age) / FadeSeconds));
            block.SetFloat(ProgressId, age / seconds);
            disc.SetPositionAndRotation(at + Vector3.up * Lift, Quaternion.Euler(90f, 0f, 0f));
            disc.GetComponent<Renderer>().SetPropertyBlock(block);
        }
    }
}
