using UnityEngine;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Game
{
    // docs/art/ui-style.md 17: one hardware cursor everywhere, also drawn by the howto recorder.
    public static class GameCursor
    {
        public const string Sprite = "SPR_DarkFantasyMenus_Cursor_Pointer_01";
        const float BasePx = 40f, OutlinePx = 2f, BaseHeight = 1080f;

        public static int Size(int screenHeight) => Mathf.Clamp(Mathf.RoundToInt(BasePx * screenHeight / BaseHeight), 32, 64);

        // Texture of size × size; hotspot from the top-left, as Cursor.SetCursor wants it.
        public static (Texture2D tex, Vector2Int hot) Make(ArtCatalog art, int size)
        {
            var src = art.Ui(Sprite);
            if (src == null) return (null, Vector2Int.zero);
            int r = Mathf.Max(1, Mathf.RoundToInt(OutlinePx * size / BasePx)), n = size - 2 * r;
            var t = src.texture;
            var uv = src.textureRect;
            var rt = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGB32);
            // The Synty texture is not readable; a blit + ReadPixels gets its alpha at the wanted size.
            Graphics.Blit(t, rt, new Vector2(uv.width / t.width, uv.height / t.height), new Vector2(uv.x / t.width, uv.y / t.height));
            var read = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            read.ReadPixels(new Rect(0, 0, n, n), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels32();
            Object.Destroy(read);
            var mask = new float[size * size];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) mask[(y + r) * size + x + r] = px[y * n + x].a / 255f;
            var (pixels, hot) = Paint(mask, size, r, Ui.Ink);
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(pixels);
            tex.Apply(false);
            return (tex, hot);
        }

        // mask: size × size alpha, row 0 at the bottom (Texture2D order). White fill inside an r px ring of `ink`.
        public static (Color32[] pixels, Vector2Int hot) Paint(float[] mask, int size, int r, Color ink)
        {
            var o = new Color32[size * size];
            var hot = new Vector2Int(-1, -1);
            for (int y = size - 1; y >= 0; y--)
                for (int x = 0; x < size; x++)
                {
                    float a = mask[y * size + x], d = a;
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int u = x + dx, v = y + dy;
                            if (dx * dx + dy * dy <= r * r && u >= 0 && v >= 0 && u < size && v < size) d = Mathf.Max(d, mask[v * size + u]);
                        }
                    var c = Color.Lerp(ink, Color.white, d > 0f ? a / d : 0f);
                    c.a = d;
                    o[y * size + x] = c;
                    if (hot.x < 0 && a >= 0.5f) hot = new Vector2Int(x, size - 1 - y);
                }
            return (o, hot);
        }

        static ArtCatalog art;
        static int applied;
        static Texture2D current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var found = Resources.FindObjectsOfTypeAll<ArtCatalog>();
            if (found.Length == 0) return;
            art = found[0];
            applied = 0;
            var go = new GameObject("Game Cursor") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Watch>();
        }

        // No resolution setting exists; the window can still be resized, so a per-frame height check re-applies.
        sealed class Watch : MonoBehaviour
        {
            void Update()
            {
                if (Screen.height == applied) return;
                applied = Screen.height;
                var (tex, hot) = Make(art, Size(applied));
                if (tex == null) return;
                Cursor.SetCursor(tex, hot, CursorMode.Auto);
                if (current != null) Destroy(current);
                current = tex;
            }
        }
    }
}
