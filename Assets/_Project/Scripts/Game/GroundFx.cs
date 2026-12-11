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
