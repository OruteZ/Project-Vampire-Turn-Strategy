using UnityEngine;

namespace VampireSpawn.Game
{
    // Shader effects laid flat on the ground (docs/art/vfx.md 1, 3 #1·#2·#10·#11): a quad standing in front of a unit gets pierced by its model.
    public sealed class GroundFx : MonoBehaviour
    {
        const float VortexSize = 2.6f, FeedSize = 3f, StreamWidth = 0.6f, Lift = 0.05f, FadeSeconds = 0.15f;
        static Material vortexMat, streamMat, ringMat;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), LengthId = Shader.PropertyToID("_Length"),
            ProgressId = Shader.PropertyToID("_Progress"), ColorId = Shader.PropertyToID("_Color");

        Transform disc, ribbon;
        Vector3 from, to;
        float seconds, age;
        MaterialPropertyBlock block;

        public static void Drain(Vector3 from, Vector3 to, float seconds) => Spawn(Mat(ref vortexMat, "DrainVortex"), from, to, VortexSize, seconds, Color.white, true);
        public static void Feed(Vector3 at, float seconds) => Spawn(Mat(ref vortexMat, "DrainVortex"), at, at, FeedSize, seconds, Color.white, false);
        public static void Ring(Vector3 at, float size, float seconds, Color color) => Spawn(Mat(ref ringMat, "GroundRing"), at, at, size, seconds, color, false);

        static Material Mat(ref Material m, string shader) => m != null ? m : m = new Material(Resources.Load<Shader>("Shaders/" + shader));

        static void Spawn(Material material, Vector3 from, Vector3 to, float size, float seconds, Color color, bool withStream)
        {
            if (seconds <= 0f) return;
            var fx = new GameObject("GroundFx").AddComponent<GroundFx>();
            fx.from = from; fx.to = to; fx.seconds = seconds;
            fx.block = new MaterialPropertyBlock();
            fx.block.SetColor(ColorId, color);
            fx.disc = Quad(fx.transform, material);
            fx.disc.localScale = Vector3.one * size;
            if (withStream) fx.ribbon = Quad(fx.transform, Mat(ref streamMat, "DrainStream"));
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

        void Update()
        {
            age += Time.deltaTime;
            if (age >= seconds) { Destroy(gameObject); return; }
            block.SetFloat(FadeId, Mathf.Min(1f, age / FadeSeconds, (seconds - age) / FadeSeconds));
            block.SetFloat(ProgressId, age / seconds);
            var up = Vector3.up * Lift;
            disc.SetPositionAndRotation(from + up, Quaternion.Euler(90f, 0f, 0f));
            disc.GetComponent<Renderer>().SetPropertyBlock(block);

            if (ribbon == null) return;
            var dir = to - from;
            dir.y = 0f;
            var length = dir.magnitude;
            if (length < 0.01f) return;
            dir /= length;
            ribbon.SetPositionAndRotation((from + to) * 0.5f + up, Quaternion.LookRotation(Vector3.up, Vector3.Cross(Vector3.up, dir)));
            ribbon.localScale = new Vector3(length, StreamWidth, 1f);
            block.SetFloat(LengthId, length);
            ribbon.GetComponent<Renderer>().SetPropertyBlock(block);
        }
    }
}
