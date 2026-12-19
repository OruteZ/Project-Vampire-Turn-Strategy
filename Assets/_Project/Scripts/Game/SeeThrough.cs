using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Game
{
    // docs/art/see-through.md: stage props in front of the focus open in a dithered hole; I cycles the focus mode.
    public sealed class SeeThrough : MonoBehaviour
    {
        public enum Mode { Off, Cursor, Units, Tiles }

        const float WorldRadius = 1.8f, ChestRaise = 0.6f, LabelSeconds = 1.5f;
        const int MaxPoints = 64; // SEE_THROUGH_MAX in SeeThrough.hlsl
        static readonly string[] Names = { "벽 투과: 끔", "벽 투과: 커서", "벽 투과: 유닛", "벽 투과: 타일" };

        static readonly int Points = Shader.PropertyToID("_SeeThroughPoints"), Count = Shader.PropertyToID("_SeeThroughCount"),
            BoardRect = Shader.PropertyToID("_SeeThroughBoard"), Floor = Shader.PropertyToID("_SeeThroughFloor");
        static readonly Dictionary<Material, Material> swapped = new Dictionary<Material, Material>(), unitSwapped = new Dictionary<Material, Material>();
        static Shader shader;

        public static Mode Current
        {
            get => (Mode)PlayerPrefs.GetInt("seeThroughMode", (int)Mode.Cursor);
            set => PlayerPrefs.SetInt("seeThroughMode", (int)value);
        }

        readonly Vector4[] points = new Vector4[MaxPoints];
        readonly KeyEdges keys = new KeyEdges();
        BoardInput input;
        float labelUntil;

        void Start()
        {
            input = FindAnyObjectByType<BoardInput>();
            Swap(gameObject);
        }

        void OnDisable()
        {
            Shader.SetGlobalFloat(Count, 0f);
            Shader.SetGlobalVector(BoardRect, Vector4.zero);
        }

        void Update()
        {
            if (Keyboard.current == null || !keys.Pressed("i", Keyboard.current.iKey.isPressed) || Screens.BattleFlow.Frozen) return;
            Current = (Mode)(((int)Current + 1) % Names.Length);
            labelUntil = Time.unscaledTime + LabelSeconds;
        }

        void OnGUI()
        {
            if (Time.unscaledTime > labelUntil) return;
            var style = new GUIStyle(GUI.skin.box) { fontSize = Mathf.RoundToInt(Screen.height / 30f), alignment = TextAnchor.MiddleCenter };
            GUI.Box(new Rect(Screen.width * 0.35f, Screen.height * 0.15f, Screen.width * 0.3f, Screen.height / 15f), Names[(int)Current], style);
        }

        void LateUpdate()
        {
            var cam = input != null ? input.viewCamera : null;
            var session = input != null ? input.Session : null;
            var n = 0;
            var rect = Vector4.zero;
            if (cam != null && session != null)
            {
                var board = input.battle.board;
                switch (Current)
                {
                    case Mode.Cursor:
                        if (session.Selected is int id && input.battle.ViewOf(id) is UnitView v) Add(cam, v.transform.position, ref n);
                        if (Mouse.current != null && input.HexAt(Mouse.current.position.ReadValue()) is Core.Hex h) Add(cam, board.Stand(h), ref n);
                        break;
                    case Mode.Units:
                        foreach (var u in session.Battle.Units)
                            if (input.battle.ViewOf(u.Id) is UnitView uv) Add(cam, uv.transform.position, ref n);
                        break;
                    case Mode.Tiles:
                        rect = BoardBounds(board);
                        Shader.SetGlobalFloat(Floor, board.HologramFloor);
                        break;
                }
            }
            Shader.SetGlobalVectorArray(Points, points);
            Shader.SetGlobalFloat(Count, n);
            Shader.SetGlobalVector(BoardRect, rect);
        }

        void Add(Camera cam, Vector3 feet, ref int n)
        {
            if (n >= MaxPoints) return;
            var p = cam.WorldToViewportPoint(feet + Vector3.up * ChestRaise);
            if (p.z <= 0f) return;
            var radius = WorldRadius / (2f * p.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            points[n++] = new Vector4(p.x, p.y, p.z, radius);
        }

        // ponytail: the board's bounding box, so gap cells at its edge open too; a per-cell mask if that reads wrong.
        static Vector4 BoardBounds(BoardView board)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var h in board.Board.Cells)
            {
                var w = board.HexToWorld(h);
                x0 = Mathf.Min(x0, w.x); z0 = Mathf.Min(z0, w.z); x1 = Mathf.Max(x1, w.x); z1 = Mathf.Max(z1, w.z);
            }
            var pad = board.art.hexSize;
            return new Vector4(x0 - pad, z0 - pad, x1 + pad, z1 + pad);
        }

        // Synty props (POLYGON Generic_Basic) and blockout pillars (URP Lit) each get one SeeThroughLit twin; the asset itself is never touched.
        public static void Swap(GameObject root) => Swap(root.GetComponentsInChildren<MeshRenderer>(true), Twin);

        // Toon trial #205: units take the same twin for its light but never open (Toon.cs).
        public static void SwapUnit(GameObject root) => Swap(root.GetComponentsInChildren<Renderer>(true), UnitTwin);

        static void Swap(Renderer[] renderers, System.Func<Material, Material> twin)
        {
            if (shader == null) shader = Resources.Load<Shader>("Shaders/SeeThroughLit");
            if (shader == null) return;
            foreach (var r in renderers)
            {
                var mats = r.sharedMaterials;
                var changed = false;
                for (var i = 0; i < mats.Length; i++)
                    if (mats[i] != null && twin(mats[i]) is Material t) { mats[i] = t; changed = true; }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static Material UnitTwin(Material src)
        {
            if (unitSwapped.TryGetValue(src, out var u) && u != null) return u;
            if (!(Twin(src) is Material t)) return null;
            u = new Material(t) { name = src.name + " (Unit)" };
            u.EnableKeyword("_SEE_THROUGH_OFF");
            return unitSwapped[src] = u;
        }

        static Material Twin(Material src)
        {
            // Unity can unload the runtime copy while the source asset and this dictionary survive.
            if (swapped.TryGetValue(src, out var t) && t != null) return t;
            // SeeThroughLit is a copy of URP Lit, so every property and keyword carries over.
            if (src.shader.name == "Universal Render Pipeline/Lit")
                return swapped[src] = new Material(src) { shader = shader, name = src.name + " (SeeThrough)" };
            // Sidekick characters keep their colour in _ColorTexture; its skin and dirt masks are dropped.
            var albedo = src.HasProperty("_Albedo_Map") ? "_Albedo_Map" : src.HasProperty("_ColorTexture") ? "_ColorTexture" : null;
            if (albedo == null) return null;
            t = new Material(shader) { name = src.name + " (SeeThrough)" };
            // The chapel vines are a transparent wrap. An opaque twin covers the stone even where texture alpha is zero.
            if (src.HasProperty("_Surface") && src.GetFloat("_Surface") == 1f)
            {
                t.CopyMatchingPropertiesFromMaterial(src);
                t.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                t.renderQueue = src.renderQueue;
                t.SetOverrideTag("RenderType", "Transparent");
                t.SetShaderPassEnabled("ShadowCaster", src.GetShaderPassEnabled("ShadowCaster"));
                t.SetShaderPassEnabled("DepthOnly", src.GetShaderPassEnabled("DepthOnly"));
            }
            t.SetTexture("_BaseMap", src.GetTexture(albedo));
            if (src.HasProperty("_BaseColor")) t.SetColor("_BaseColor", src.GetColor("_BaseColor"));
            if (src.HasProperty("_Smoothness")) t.SetFloat("_Smoothness", src.GetFloat("_Smoothness"));
            if (src.HasProperty("_Metallic")) t.SetFloat("_Metallic", src.GetFloat("_Metallic"));
            if (src.HasProperty("_Normal_Map") && src.GetTexture("_Normal_Map") is Texture n)
            {
                t.SetTexture("_BumpMap", n);
                if (src.HasProperty("_Normal_Amount")) t.SetFloat("_BumpScale", src.GetFloat("_Normal_Amount"));
                t.EnableKeyword("_NORMALMAP");
            }
            var cutoff = src.HasProperty("_Alpha_Clip_Threshold") ? src.GetFloat("_Alpha_Clip_Threshold") : 0f;
            if (cutoff > 0f)
            {
                t.SetFloat("_AlphaClip", 1f);
                t.SetFloat("_Cutoff", cutoff);
                t.EnableKeyword("_ALPHATEST_ON");
            }
            else
            {
                t.SetFloat("_AlphaClip", 0f);
                t.DisableKeyword("_ALPHATEST_ON");
            }
            if (src.HasProperty("_Enable_Emission") && src.GetFloat("_Enable_Emission") > 0f)
            {
                t.SetTexture("_EmissionMap", src.GetTexture("_Emission_Map"));
                t.SetColor("_EmissionColor", src.GetColor("_Emission_Color"));
                t.EnableKeyword("_EMISSION");
            }
            swapped[src] = t;
            return t;
        }
    }
}
