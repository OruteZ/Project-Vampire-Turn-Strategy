using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    public sealed class HudState
    {
        public Unit Hover;
        public Corpse HoverCorpse;
        public Placement? HoverArrival;
        public Reinforcement HoverReinforce;
        // A cell with something to explain under the pointer (battle-hud.md 3-10).
        public Hex? HoverTile;
        public float Speed = 1f;
        // battle-hud.md 6-6: the confirm dialog on show and, for overwrite and load, its slot.
        public Ask Asking;
        public int AskSlot = -1;
        // battle-hud.md 6-3, 6-5: the save and load window and whether any slot holds a save.
        public SlotPicker Slots;
        public bool AnySave;
        public bool Alt, EnemyPlaying, RulesOpen, LogOpen, MenuOpen, SettingsOpen, Demo, FullMoon, MoonFading;
        // The moon as played back so far; the model runs ahead during the enemy turn.
        public int Moon;
        // docs/ui/rule-cards.md: the card on show and "n/total", or null.
        public BattleScreen.RuleCard Card;
        public string CardCount;
        public bool CardLast;
        // docs/ui/tutorial.md 4: the guide line on show and the cell it rings, or null.
        public Moment Line;
        public Hex? Ring;
        public IEnumerable<string> Upgrades = Enumerable.Empty<string>();
        // While the enemy turn plays back the model has already reached its end (a reinforcement deploy, the next target): #125, #126.
        public int? EatTarget;
        // battle-hud.md 3-7 11: the ally the vampire would mark next enemy phase, and whether the moon is already full.
        public int? Watched;
        public bool WatchSure;
        public bool Deploying(Battle b) => b.Phase == Phase.Deploy && !EnemyPlaying;
    }

    // docs/ui/battle-hud.md in the docs/art/ui-style.md tokens on UI Toolkit. Places and sizes are Assets/_Project/UI/Battle.uss;
    // this builds the elements and sets what the battle state decides.
    public sealed class BattleHud
    {
        sealed class HeadMark
        {
            public VisualElement Root;
            public VisualElement[] Cells;
            public VisualElement Fill;
            public int MaxHp, Lost;
            public Color Color;
        }

        readonly ArtCatalog art;
        readonly Label tip;
        readonly Dictionary<int, HeadMark> heads = new Dictionary<int, HeadMark>();
        // ui-style.md 8-7: badges that follow a cell, and the badges of each wave so a hovered chip can light its cells.
        readonly List<(VisualElement Root, Hex At)> tiles = new List<(VisualElement, Hex)>();
        readonly Dictionary<string, List<VisualElement>> waveMarks = new Dictionary<string, List<VisualElement>>();
        readonly HashSet<VisualElement> blink = new HashSet<VisualElement>();
        VisualElement headLayer, hoverLayer;
        bool infoOn;
        // ui-style.md 7: the gauge is rebuilt with the HUD, so its motion lives here and is driven from Tick.
        VisualElement moonBody, moonImg, moonShade, moonGlow;
        Label moonCount;
        readonly List<VisualElement> smoke = new List<VisualElement>();
        float moonFrom, moonTo = -1f, moonT0, popT0 = -99f, red, shadeF = -1f, lastTick;
        // ui-style.md 8-9 1: the eye fades in when the watched ally changes; kept across rebuilds.
        int? gazeId;
        float gazeT0;
        bool moonHot;
        BattleActions acts;

        // The roster row under the pointer, for unit details (unit-detail.md 2).
        public string HoverKind { get; private set; }
        // Values and panels of the previous build, so only real changes flash and only new panels slide in (ui-style.md 12).
        Dictionary<string, string> lastValues = new Dictionary<string, string>(), values = new Dictionary<string, string>();
        HashSet<string> lastPanels = new HashSet<string>(), panels = new HashSet<string>();

        public BattleHud(ArtCatalog art, Label tip)
        {
            this.art = art;
            this.tip = tip;
        }

        Sprite S(string name) => art.Ui(name);

        VisualElement Icon(VisualElement parent, string sprite, Color tint, string classes = "icon") => Pic(parent, art, sprite, tint, classes);

        void Tip(VisualElement owner, string text, long delayMs) => ToolkitKit.Tip(owner, text, tip, delayMs);

        VisualElement Value(VisualElement row, string icon, string value, Color iconColor, Color valueColor, string tipText = null) =>
            ToolkitKit.Value(row, art, icon, value, iconColor, valueColor, tipText, tip);

        VisualElement Btn(VisualElement parent, string label, Action click, BtnKind kind, bool enabled = true, string tipText = null, string classes = null)
        {
            var b = ToolkitKit.Btn(parent, art, label, kind, click, enabled);
            if (classes != null) foreach (var c in classes.Split(' ')) b.AddToClassList(c);
            if (tipText != null) Tip(b, tipText, 0);
            return b;
        }

        public void Build(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            root.Clear();
            (lastValues, values) = (values, lastValues);
            values.Clear();
            var b = s.Battle;
            Shade(E(root, "shade"));
            var hot = st.FullMoon ? null : s.Moon();
            if (st.FullMoon || st.MoonFading)
            {
                var vg = Vignette(root, 0.15f);
                if (st.MoonFading) Fx.FadeOut(vg, 0.4f);
            }
            else if (hot != null) Vignette(root, 0.08f);
            headLayer = E(root, "layer world");
            Moon(root, b, hot, st.Moon, st.FullMoon);
            if (st.Deploying(b)) Deploy(root, s, st, a);
            else Fight(root, s, st, a);
            if (!st.Deploying(b))
            {
                var bar = E(root, "action-bar bleed");
                Picture(bar, S("SPR_DarkFantasy_Frame_Hotbar_03_Background"), Ui.Alpha(Ui.Panel, 0.92f));
                Picture(E(bar, "bar-frame bleed"), S("SPR_DarkFantasy_Frame_Hotbar_03"), Color.white);
            }
            hoverLayer = E(root, "layer");
            Hover(s, st, a);
            EndTurn(root, b, st, a);
            Corner(root, b, st, a);
            if (BattleScreen.ShowsHint(s, st.EnemyPlaying)) L(root, BattleScreen.Hint(s, st.EnemyPlaying), st.Deploying(b) ? "hint deploy" : "hint");
            if (st.RulesOpen) RulesPopup(root, a);
            if (st.MenuOpen) MenuPopup(root, b, st, a);
            if (st.SettingsOpen) SettingsToolkit.Build(root, art, tip, a.CloseSettings, a.SettingsChanged);
            if (st.Slots != null && st.Slots.Open) SaveWindowView.Build(root, art, tip, SaveWindowView.InBattle, st.Slots, a.PressSlot, a.CloseSlots);
            if (st.Asking != Ask.None) AskPopup(root, b, st, a);
            if (st.Card != null) CardPopup(root, st, a);
            UseFonts(root);
        }

        // Hovering only redraws the unit panels and heads; rebuilding the whole HUD per hovered cell stalled the frame.
        public void RebuildHover(BattleSession s, HudState st, BattleActions a)
        {
            if (hoverLayer == null || headLayer == null) return;
            lastValues.Clear();
            foreach (var kv in values) lastValues[kv.Key] = kv.Value;
            headLayer.Clear();
            hoverLayer.Clear();
            Hover(s, st, a);
            UseFonts(hoverLayer);
            UseFonts(headLayer);
        }

        void Hover(BattleSession s, HudState st, BattleActions a)
        {
            blink.Clear();
            heads.Clear();
            if (st.Watched == null) gazeId = null;
            acts = a;
            infoOn = !st.EnemyPlaying;
            (lastPanels, panels) = (panels, lastPanels);
            panels.Clear();
            tiles.Clear();
            waveMarks.Clear();
            WaveBadges(headLayer, s.Battle, st);
            if (st.Ring is Hex ring)
            {
                var e = E(headLayer, "guide-ring");
                e.schedule.Execute(() => e.style.scale = new Scale(Vector3.one * (2f - Fx.PulseK()))).Every(16);
                tiles.Add((e, ring));
            }
            if (st.Deploying(s.Battle)) DeployHover(hoverLayer, s, st, a);
            else FightHover(hoverLayer, s, st, a);
        }

        // ---------- per frame ----------

        public void Tick(Camera cam, BattleView view)
        {
            MoonTick();
            var on = Time.unscaledTime % 0.5f < 0.25f;
            foreach (var c in blink) c.style.opacity = on ? 1f : 0.15f;
            if (cam == null || art == null || headLayer?.panel == null) return;
            foreach (var (mark, at) in tiles)
            {
                var ground = view.board.Stand(at);
                var seen = cam.WorldToScreenPoint(ground).z > 0f;
                mark.style.display = seen ? DisplayStyle.Flex : DisplayStyle.None;
                if (!seen) continue;
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(headLayer.panel, ground, cam);
                mark.style.left = p.x;
                mark.style.top = p.y;
            }
            foreach (var kv in heads)
            {
                var v = view.ViewOf(kv.Key);
                var h = kv.Value;
                var world = v != null && !v.Lying ? v.transform.position + Vector3.up * (v.Height + 0.15f) : (Vector3?)null;
                var shown = world.HasValue && cam.WorldToScreenPoint(world.Value).z > 0f;
                h.Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (!shown) continue;
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(headLayer.panel, world.Value, cam);
                h.Root.style.left = p.x;
                h.Root.style.top = p.y;
                // The view's hp follows the hit animations; the model already holds the result.
                if (h.Fill != null)
                {
                    h.Fill.style.width = BossBarW * Mathf.Clamp01(v.HpFraction - (float)h.Lost / h.MaxHp);
                    continue;
                }
                if (h.Cells == null) continue;
                var full = Mathf.CeilToInt(v.HpFraction * h.MaxHp - 0.001f);
                for (var i = 0; i < h.Cells.Length; i++)
                    if (!blink.Contains(h.Cells[i])) h.Cells[i].style.backgroundColor = i < full ? h.Color : Ui.Deep;
            }
        }

        // ---------- shared pieces ----------

        static Texture2D edgeFade;

        // ui-style.md 7-2: an 80 px fade on all four edges, as one full-screen texture.
        VisualElement Vignette(VisualElement root, float alpha)
        {
            var e = E(root, "vignette");
            if (edgeFade == null) edgeFade = FadeTexture(128, (u, v) =>
                Mathf.Max(Mathf.Clamp01(1f - Mathf.Min(u, 1f - u) / (80f / 1920f)), Mathf.Clamp01(1f - Mathf.Min(v, 1f - v) / (80f / 1080f))));
            e.style.backgroundImage = new StyleBackground(edgeFade);
            e.style.unityBackgroundImageTintColor = Ui.Alpha(Ui.MoonBlood, alpha);
            return e;
        }

        Label Watch(Label t, string key)
        {
            values[key] = t.text;
            if (lastValues.TryGetValue(key, out var was) && was != t.text) Fx.Flash(t);
            return t;
        }

        static Texture2D moonTex, glowTex;
        static readonly Texture2D[] puffTex = new Texture2D[3];
        const int Puffs = 14;
        static readonly Color MoonPale = Color.white, MoonCopper = new Color(1f, 0.36f, 0.26f), NightSide = new Color(0.02f, 0.025f, 0.05f);

        // ui-style.md 7: the full-moon banner holds the gauge at maximum while the model has already reset.
        void Moon(VisualElement root, Battle b, MoonMark mark, int played, bool full)
        {
            moonBody = null;
            smoke.Clear();
            if (!b.Stage.HasBoss) return;
            var max = Rules.MoonMax;
            moonHot = mark != null;

            var box = E(root, "moon");
            Tip(box, Loc.T("battle.moon") + " · " + Loc.T("battle.rule.moon", max), 400);
            // The halo runs past the top edge on purpose (UiAudit .bleed).
            moonGlow = E(box, "moon-glow bleed");
            // The disc covers the inner 60%, so the halo starts at the rim; FadeTexture squares alpha, hence the root.
            if (glowTex == null) glowTex = FadeTexture(128, (u, v) =>
                Mathf.Sqrt(Mathf.Pow(Mathf.Clamp01((1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f) / 0.42f), 1.6f)));
            moonGlow.style.backgroundImage = new StyleBackground(glowTex);
            var layer = E(box, "moon-smoke");
            for (var i = 0; i < puffTex.Length; i++)
                if (puffTex[i] == null) puffTex[i] = Puff(3.1f + i * 4.6f);
            for (var i = 0; i < Puffs; i++)
            {
                var p = E(layer, "moon-puff");
                p.style.backgroundImage = new StyleBackground(puffTex[i % puffTex.Length]);
                p.style.opacity = 0f;
                smoke.Add(p);
            }
            moonBody = E(box, "moon-body");
            moonImg = E(moonBody, "moon-disk");
            if (moonTex == null) moonTex = Resources.Load<Texture2D>("Textures/Moon");
            moonImg.style.backgroundImage = new StyleBackground(moonTex);
            moonShade = E(moonBody, "moon-disk");
            // Unity may unload these textures while their managed wrappers survive a scene change.
            if (shadeTex == null) shadeTex = new Texture2D(ShadeN, ShadeN, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            moonShade.style.backgroundImage = new StyleBackground(shadeTex);
            shadeF = -1f;
            lastTick = Time.unscaledTime;
            var label = E(root, "moon-label col");
            moonCount = L(label, "", "moon-count");
            if (moonHot && !mark.Target.HasValue && !mark.VampireLabel.IsEmpty) L(label, Loc.Text(mark.VampireLabel), "moon-state hot", Ui.MoonBlood);
            ShowMoonValue(full ? max : played);
        }

        // Update just the gauge during playback. Rebuilding the HUD would expose the next turn's model.
        public void ShowMoonValue(int played)
        {
            if (moonBody == null) return;
            var max = Rules.MoonMax;
            var moon = Mathf.Clamp(played, 0, max);
            var f = moon == max ? 1f : (float)moon / max;
            var now = Time.unscaledTime;
            if (moonTo < 0f) moonFrom = moonTo = f;
            else if (!Mathf.Approximately(f, moonTo))
            {
                moonFrom = MoonNow(now);
                moonTo = f;
                moonT0 = now;
                if (f > moonFrom) popT0 = now;
            }
            moonCount.text = moon + "/" + max;
            moonCount.style.color = moon == max ? MoonCopper : Ui.Bone;
            MoonTick();
        }

        // Waxing eases in and out over 1.1 s; after a full moon it wanes back faster.
        float MoonNow(float now)
        {
            var t = Mathf.Clamp01((now - moonT0) / (moonTo > moonFrom ? 1.1f : 0.7f));
            t = t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f;
            return Mathf.Lerp(moonFrom, moonTo, t);
        }

        void MoonTick()
        {
            if (moonBody == null) return;
            var now = Time.unscaledTime;
            var dt = Mathf.Clamp(now - lastTick, 0f, 0.1f);
            lastTick = now;
            var f = MoonNow(now);
            if (!Mathf.Approximately(f, shadeF))
            {
                shadeF = f;
                PaintShade(f);
                moonShade.MarkDirtyRepaint();
            }

            red = moonTo == 1f ? 1f : Mathf.MoveTowards(red, 0f, dt / 0.6f);
            var r = Mathf.SmoothStep(0f, 1f, red);
            moonImg.style.unityBackgroundImageTintColor = Color.Lerp(MoonPale, Fx.Bright(MoonCopper, 0.85f + 0.15f * Fx.PulseK(2.4f)), r);

            // A fill lands with a short swell of light and a 5% pop.
            var k = now - popT0;
            var pop = k < 0f ? 0f : k < 0.3f ? k / 0.3f : Mathf.Exp(-(k - 0.3f) * 3f);
            moonBody.style.scale = new Scale(Vector3.one * (1f + 0.05f * pop * Mathf.Clamp01(1.4f - k)));
            var pale = Ui.Alpha(Ui.Sun, 0.12f + 0.22f * f + 0.45f * pop);
            var blood = new Color(1f, 0.16f, 0.12f, moonHot ? 0.35f + 0.5f * (Fx.PulseK() - 0.9f) / 0.2f : 0.9f);
            var bloodShare = Mathf.Max(r, moonHot ? 0.8f : 0f);
            moonGlow.style.unityBackgroundImageTintColor = Color.Lerp(pale, blood, bloodShare);
            moonGlow.style.scale = new Scale(Vector3.one * (1f + 0.12f * r + 0.08f * pop));

            for (var i = 0; i < smoke.Count; i++) Puff(smoke[i], i, now, r);
        }

        // ui-style.md 7-2: dark-red smoke curling up and out behind the blood moon. Each puff loops on its own clock,
        // so a HUD rebuild picks the motion up where it was.
        static void Puff(VisualElement e, int i, float now, float amount)
        {
            if (amount <= 0.001f)
            {
                e.style.opacity = 0f;
                return;
            }
            const float life = 3.4f;
            var clock = now / life + (float)i / Puffs;
            var age = clock - Mathf.Floor(clock);
            var seed = Mathf.Floor(clock) * 13.7f + i * 7.3f;
            float H(float s) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f + s * 78.233f) * 43758.547f, 1f);
            var ang = (-90f + (H(1f) * 2f - 1f) * 120f) * Mathf.Deg2Rad;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            var dist = 84f + 90f * age + 25f * H(2f);
            var pos = dir * dist + new Vector2(14f * Mathf.Sin(age * 5f + H(3f) * 6f), -45f * age * age);
            var size = 0.55f + 1.0f * age + 0.3f * H(4f);
            e.style.translate = new Translate(pos.x, pos.y);
            e.style.scale = new Scale(Vector3.one * size);
            e.style.rotate = new Rotate(H(5f) * 360f + (H(6f) - 0.5f) * 90f * age);
            e.style.opacity = amount * 0.9f * Mathf.Pow(Mathf.Sin(Mathf.PI * age), 1.2f);
            // The board is blood-lit by then, so the smoke reads by being darker than it, not redder.
            e.style.unityBackgroundImageTintColor = Color.Lerp(new Color(0.3f, 0.03f, 0.05f), new Color(0.03f, 0.01f, 0.015f), 0.55f + 0.45f * Mathf.Max(H(7f), age));
        }

        static Texture2D Puff(float seed) => FadeTexture(64, (u, v) =>
        {
            var d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            var n = Mathf.PerlinNoise(u * 3.5f + seed, v * 3.5f - seed) * 0.65f + Mathf.PerlinNoise(u * 9f - seed, v * 9f + seed) * 0.35f;
            return Mathf.Sqrt(Mathf.Clamp01((1f - d) * 1.4f) * Mathf.Clamp01(n * 1.8f - 0.3f));
        });

        const int ShadeN = 160;
        static Texture2D shadeTex;
        static Color32[] shadePx;
        static byte[] moonMask;

        // The moon's own outline at shade size, so the night side never spills past its faceted edge. Read back through
        // a render texture because the imported picture is not CPU-readable.
        static byte[] MoonMask()
        {
            var rt = RenderTexture.GetTemporary(ShadeN, ShadeN, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(moonTex, rt);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var read = new Texture2D(ShadeN, ShadeN, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, ShadeN, ShadeN), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels32();
            BoardView.Kill(read);
            return px.Select(c => c.a).ToArray();
        }

        // The night side over the moon picture, per pixel: on each row the terminator sits at x = (1 - 2f) * half-width,
        // a half ellipse running r -> 0 -> -r as f goes 0 -> 0.5 -> 1. A fixed soft band also melts the horns at the poles,
        // where a drawn path left hairline slivers (#196). 93% so earthshine shows.
        static void PaintShade(float f)
        {
            shadePx ??= new Color32[ShadeN * ShadeN];
            moonMask ??= MoonMask();
            var soft = 0.07f * Mathf.Clamp01(Mathf.Min(f, 1f - f) * 6f);
            var night = (Color32)NightSide;
            for (var py = 0; py < ShadeN; py++)
            {
                var y = (py + 0.5f) / ShadeN * 2f - 1f;
                var half = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                var edge = half * (1f - 2f * f);
                for (var px = 0; px < ShadeN; px++)
                {
                    var x = (px + 0.5f) / ShadeN * 2f - 1f;
                    var rim = moonMask[py * ShadeN + px] / 255f;
                    var dark = soft > 0f ? 1f - Mathf.SmoothStep(0f, 1f, (x - edge + soft) / (2f * soft)) : x > edge ? 0f : 1f;
                    night.a = (byte)(255f * 0.93f * dark * rim);
                    shadePx[py * ShadeN + px] = night;
                }
            }
            shadeTex.SetPixels32(shadePx);
            shadeTex.Apply(false);
        }

        // battle-hud.md 3-6: one round button for start, done deploying, end turn and results.
        void EndTurn(VisualElement root, Battle b, HudState st, BattleActions a)
        {
            var label = BattleScreen.PrimaryLabel(b, st.EnemyPlaying, out var enabled, st.Speed);
            var hot = b.Phase == Phase.Player && !st.EnemyPlaying && b.Stage.HasBoss && b.MoonNext();
            var btn = E(root, (st.Deploying(b) ? "end-turn deploy" : "end-turn") + (hot ? " hot" : ""), true);
            L(btn, label, "end-turn-text", enabled ? Ui.Bone : Ui.Muted);
            L(btn, "Space", "end-key");
            Click(btn, a.Primary, enabled);
            if (st.Deploying(b) && !enabled) Tip(btn, Loc.T("hud.needAlly"), 0);
            var left = b.Phase == Phase.Player && !st.EnemyPlaying ? b.AlliesToAct : 0;
            if (left <= 0) return;
            var deploying = st.Deploying(b);
            var badge = E(btn, deploying ? "end-badge small" : "end-badge", true);
            L(badge, left.ToString());
            Tip(badge, Loc.T("battle.allyPhase"), 300);
        }

        // battle-hud.md 6-3 (#154): one menu button in the corner; rules, restart and leave sit in its window.
        void Corner(VisualElement root, Battle b, HudState st, BattleActions a)
        {
            var menu = ToolkitKit.Btn(E(root, "corner"), art, Loc.T("battle.menu"), BtnKind.Normal, a.ToggleMenu);
            menu.AddToClassList("menu-btn");
            menu.EnableInClassList("on", st.MenuOpen);
        }

        void MenuPopup(VisualElement root, Battle b, HudState st, BattleActions a)
        {
            var veil = E(root, "veil", true);
            Click(veil, null);
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) a.ToggleMenu?.Invoke(); });
            var p = E(veil, "window game-menu", true);
            Frame(p, art, Ui.Steel);
            L(p, Loc.T("battle.menu"), "menu-title display");
            VisualElement Row(string icon, string text, Action click, bool enabled = true, string tipText = null)
            {
                var r = Btn(p, text, click, BtnKind.Normal, enabled, tipText, "menu-row");
                var i = E(null, "icon menu-icon");
                r.Insert(1, i);
                Picture(i, S(icon), Ui.Steel);
                return i;
            }
            Row(Kit.Icon.Rules, Loc.T("battle.rules"), () => { a.ToggleMenu(); a.ToggleRules(); });
            if (!st.Demo)
            {
                // 6-3: the save row stays, greyed, through enemy playback so the rows below keep their places.
                var saving = b.Phase == Phase.Deploy || b.Phase == Phase.Player;
                if (saving || st.EnemyPlaying) Row(Kit.Icon.Flag, Loc.T("save.save"), a.OpenSave, saving && !st.EnemyPlaying);
                Row(Kit.Icon.Turn, Loc.T("save.load"), a.OpenLoad, st.AnySave && !st.EnemyPlaying, st.AnySave ? null : Loc.T("menu.loadNone"));
            }
            if (!st.Demo && b.Phase != Phase.Deploy && b.Phase != Phase.Over)
            {
                Row(Kit.Icon.Restart, Loc.T("battle.restart"), a.Restart, !st.EnemyPlaying);
                Row(Kit.Icon.Pop, Loc.T("over.redeploy"), a.BackToDeploy, !st.EnemyPlaying);
            }
            Row(Kit.Icon.Settings, Loc.T("settings.open"), a.OpenSettings);
            Row(Kit.Icon.Home, LeaveText(b, st), a.Leave, !st.EnemyPlaying);
            ToolkitKit.Btn(E(p, "menu-close"), art, Loc.T("settings.close"), BtnKind.Ghost, a.ToggleMenu);
        }

        static bool Intro(Battle b, HudState st) => !st.Demo && b.Stage.Id == Guide.Intro;

        static string LeaveText(Battle b, HudState st) => Loc.T(st.Demo ? "camp.menu" : Intro(b, st) ? "battle.skipIntro" : "camp.toMap");

        // battle-hud.md 6-6: title, question, warning (or null) and the danger button's verb for each ask.
        static (string Title, string Ask, string Warn, string Ok) AskText(Battle b, HudState st)
        {
            var row = st.Slots != null && st.AskSlot >= 0 && st.AskSlot < st.Slots.Rows.Length ? st.Slots.Rows[st.AskSlot] : null;
            return st.Asking switch
            {
                Ask.Restart => (Loc.T("battle.restart"), Loc.T("battle.restartConfirm"), Loc.T("battle.restartWarn"), Loc.T("battle.restartOk")),
                Ask.Redeploy => (Loc.T("over.redeploy"), Loc.T("battle.redeployConfirm"), Loc.T("battle.redeployWarn"), Loc.T("battle.redeployOk")),
                Ask.Leave when Intro(b, st) => (LeaveText(b, st), Loc.T("battle.skipIntroConfirm"), null, Loc.T("battle.skipIntroOk")),
                Ask.Leave => (LeaveText(b, st), Loc.T("battle.leaveConfirm"), Loc.T("battle.leaveWarn"), Loc.T("battle.leaveOk")),
                Ask.Overwrite => (Loc.T("save.save"), Loc.T("save.overwriteConfirm", st.AskSlot),
                    Loc.T("save.overwriteWarn", row == null ? "" : row.Stage + " · " + row.Step + " · " + row.Time), Loc.T("save.overwriteOk")),
                _ => (Loc.T("save.load"), Loc.T("save.loadConfirm"), Loc.T("battle.leaveWarn"), Loc.T("save.loadOk")),
            };
        }

        // ui-style.md 6: the centre confirm dialog over the menu or save window; the veil cancels.
        void AskPopup(VisualElement root, Battle b, HudState st, BattleActions a)
        {
            var t = AskText(b, st);
            var veil = E(root, "veil", true);
            Click(veil, null);
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) a.CancelAsk?.Invoke(); });
            var p = E(veil, "window ask", true);
            p.name = "Ask " + st.Asking;
            Frame(p, art, Ui.Steel);
            L(p, t.Title, "ask-name display");
            L(p, t.Ask, "ask-ask");
            if (t.Warn != null) L(p, t.Warn, "ask-warn");
            var no = ToolkitKit.Btn(p, art, Loc.T("camp.cancel"), BtnKind.Normal, a.CancelAsk);
            no.AddToClassList("ask-cancel");
            var ok = ToolkitKit.Btn(p, art, t.Ok, BtnKind.Danger, a.ConfirmAsk);
            ok.AddToClassList("ask-ok");
        }

        void RulesPopup(VisualElement root, BattleActions a)
        {
            var veil = E(root, "veil", true);
            Click(veil, null);
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) a.ToggleRules?.Invoke(); });
            var p = E(veil, "window rules", true);
            Frame(p, art, Ui.Steel);
            L(p, Loc.T("battle.rules"), "rules-title display");
            var list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            list.AddToClassList("rules-list");
            p.Add(list);
            foreach (var t in BattleScreen.RuleTerms)
            {
                var row = E(list, "rules-term row");
                row.name = "Term " + t.Id;
                Icon(row, t.Icon, t.Color, "icon rules-term-icon");
                var text = E(row, "rules-term-text");
                L(text, t.Name, "rules-term-name", t.Color);
                L(text, t.Desc, "rules-term-desc");
            }
            Btn(E(p, "rules-close"), Loc.T("hud.close"), a.ToggleRules, BtnKind.Ghost);
        }

        // rule-cards.md 4: any click on the veil or the card goes on, so the button only shows the key.
        void CardPopup(VisualElement root, HudState st, BattleActions a)
        {
            var c = st.Card;
            var veil = E(root, "veil", true);
            veil.RegisterCallback<ClickEvent>(_ => a.NextCard?.Invoke());
            var p = E(veil, "window rule-card", true);
            p.name = "Card " + c.Name;
            Frame(p, art, Ui.Steel);
            L(p, st.CardCount, "card-count");
            var look = art.Ui(c.Icon) != null ? c.Icon : art.Icon(c.Icon);
            Icon(E(p, "card-icon"), string.IsNullOrEmpty(look) || art.Ui(look) == null ? Kit.Icon.Skulls : look, c.Color);
            L(p, c.Name, "card-name display");
            L(p, c.Line, "card-line");
            ToolkitKit.Btn(E(p, "card-next"), art, Loc.T(st.CardLast ? "hud.close" : "card.next"), BtnKind.Normal);
        }

        // ---------- deploy (battle-hud.md 2) ----------

        void Deploy(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            var b = s.Battle;
            var stg = b.Stage;
            var title = E(root, "deploy-title col");
            var name = E(title, "stage-name row", true);
            var last = stg == Campaign.Stages.LastOrDefault();
            var num = Array.IndexOf(Campaign.Stages, stg) + 1;
            if (num > 0 && !st.Demo) RingBadge(name, art, num.ToString(), 40, last ? Ui.Blood : Ui.Steel, Ui.Deep, Ui.Bone);
            L(name, Loc.Text(stg.Title), "display", last ? Ui.Blood : Ui.Bone);
            Tip(name, BattleScreen.Subtitle(stg, st.Demo), 400);
            var res = E(root, "res row");
            Value(res, Kit.Icon.Pop, b.Used(t => t.Pop) + "/" + b.PopCap, Ui.Candle, Ui.Candle, Loc.T("battle.pop"));
            if (b.SilverCap > 0) Value(res, Kit.Icon.Silver, b.Used(t => t.Silver) + "/" + b.SilverCap, Ui.Candle, Ui.Candle, Loc.T("battle.silver"));
            Value(res, Kit.Icon.Flag, b.Allies.Count().ToString(), Ui.Steel, Ui.Bone, Loc.T("battle.deployed"));

            // battle-hud.md 2-2 2: the panel keeps its content height from the bottom; only the list scrolls once it reaches the title, or the guide line (tutorial.md 4-3).
            var room = E(root, st.Line != null ? "roster-room col lined" : "roster-room col");
            if (st.Line != null)
            {
                HowtoLine(room, st, a);
                E(room, "roster-gap");
            }
            var roster = E(room, "box roster col", true);
            Frame(roster, art, Ui.Steel);
            L(roster, Loc.T("battle.formation"), "box-title display");
            var list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            list.AddToClassList("roster-list");
            roster.Add(list);
            var pop = b.Used(t => t.Pop);
            var sil = b.Used(t => t.Silver);
            for (var i = 0; i < b.Kinds.Length; i++)
            {
                var k = b.Kinds[i];
                var t = GameData.Type(k);
                var can = pop + t.Pop <= b.PopCap && sil + t.Silver <= b.SilverCap;
                var row = RosterRow(list, t, k, s.DeployType == k, can, st.Upgrades, () => a.Pick?.Invoke(k));
                if (i < 9) L(row, (i + 1).ToString(), "key roster-key");
                row.RegisterCallback<PointerDownEvent>(e => { if (e.button == 1) a.RecallKind?.Invoke(k); });
                row.RegisterCallback<PointerEnterEvent>(_ => HoverKind = k);
                row.RegisterCallback<PointerLeaveEvent>(_ => { if (HoverKind == k) HoverKind = null; });
                InfoBtn(row, art, tip, () => a.DetailKind?.Invoke(k));
            }
            var acts = E(roster, "acts row");
            Btn(acts, Loc.T("battle.recallAll"), a.Clear, BtnKind.Normal);
            if (!b.Reinforcing) Btn(acts, Loc.T("battle.sample"), a.Sample, BtnKind.Normal);

            var brief = E(root, "box brief col", true);
            Frame(brief, art, Ui.SteelDim);
            Tip(brief, Loc.Text(stg.Brief), 600);
            Def(brief, "goal", Kit.Icon.Boss, Ui.Blood, Loc.Text(stg.Objective), Loc.T("battle.objective"));
            Def(brief, "bonus", Kit.Icon.Star, Ui.Candle, Loc.Text(stg.Bonus.Text), Loc.T("battle.bonus"));
            Def(brief, "foes", Kit.Icon.Skulls, Ui.Blood, Kit.EnemyList(stg), Loc.T("battle.enemy"));
            WaveRow(brief, b);
        }

        // battle-hud.md 2-4: one chip per wave still to come, soonest first.
        void WaveRow(VisualElement parent, Battle b)
        {
            var waves = BattleScreen.Waves(b);
            if (waves.Count == 0) return;
            L(parent, Loc.T("banner.reinforce"), "sec-name");
            var chips = E(parent, "wave-chips");
            foreach (var w in waves)
            {
                var cond = w.When == WaveWhen.Reach || w.When == WaveWhen.Kills;
                var chip = E(chips, "wave-chip" + (cond ? " cond" : "") + (w.When == WaveWhen.Soon ? " soon" : ""), true);
                chip.name = "Wave " + w.Key;
                if (w.When == WaveWhen.Reach) Icon(chip, Kit.Icon.Star, Ui.Candle);
                else L(chip, w.When == WaveWhen.Kills ? w.Done + "/" + w.Need : w.Left.ToString(), cond ? "wave-chip-num cond" : "wave-chip-num");
                if (w.Every > 0) Icon(chip, Kit.Icon.Loop, Ui.Bone, "icon wave-loop");
                L(chip, "×" + w.Who.Count, "wave-chip-count");
                Tip(chip, BattleScreen.WaveTip(w), 200);
                var key = w.Key;
                chip.RegisterCallback<PointerEnterEvent>(_ => LightWave(key, true));
                chip.RegisterCallback<PointerLeaveEvent>(_ => LightWave(key, false));
            }
        }

        void LightWave(string key, bool on)
        {
            if (!waveMarks.TryGetValue(key, out var marks)) return;
            foreach (var m in marks) m.EnableInClassList("hot", on);
        }

        // ui-style.md 8-7: when each reinforcement, shut door and unopened ally zone comes, on its cell. Under the unit heads.
        void WaveBadges(VisualElement layer, Battle b, HudState st)
        {
            var hot = st.HoverArrival is Placement hp ? BattleScreen.When(b, hp).Key : null;
            foreach (var cell in b.Pending.GroupBy(p => new Hex(p.Col, p.Row)))
            {
                var ws = cell.Select(p => BattleScreen.When(b, p)).GroupBy(w => w.Key).Select(g => g.First()).OrderBy(w => w.Order).ToList();
                var e = WaveBadge(layer, cell.Key, Kit.Icon.Skulls, ws[0], false, ws[0].Key == hot);
                if (ws.Count < 2) continue;
                var next = ws[1].When == WaveWhen.Turn || ws[1].When == WaveWhen.Soon ? L(e, "·" + ws[1].Left, "wave-next")
                    : Icon(e, ws[1].When == WaveWhen.Reach ? Kit.Icon.Star : Kit.Icon.Skulls, Ui.Candle, "icon wave-next-icon");
                next.style.marginLeft = 8f;
            }
            foreach (var d in b.Stage.Doors)
            {
                var shut = d.Hexes.Where(h => b.Board.At(h) == Core.Terrain.Rock).ToList();
                if (shut.Count == 0 || string.IsNullOrEmpty(d.Trigger)) continue;
                var w = BattleScreen.When(b, d.Trigger);
                WaveBadge(layer, shut[0], Kit.Icon.Lock, w, false, w.Key == hot);
            }
            if (b.Reinforcing || b.Phase == Phase.Deploy) return;
            foreach (var r in b.Upcoming)
            {
                if (r.Hexes.Length == 0 || string.IsNullOrEmpty(r.Trigger)) continue;
                var mid = r.Hexes.Aggregate(Vector3.zero, (sum, h) => sum + BoardView.Local(h, 1f)) / r.Hexes.Length;
                WaveBadge(layer, r.Hexes.OrderBy(h => (BoardView.Local(h, 1f) - mid).sqrMagnitude).First(), Kit.Icon.Up, BattleScreen.When(b, r.Trigger), true, false);
            }
        }

        VisualElement WaveBadge(VisualElement layer, Hex at, string icon, Wave w, bool ally, bool hot)
        {
            var soon = w.When == WaveWhen.Soon;
            var cond = w.When == WaveWhen.Reach || w.When == WaveWhen.Kills;
            var e = E(layer, "wave" + (ally ? " ally" : cond ? " cond" : "") + (soon ? " soon" : "") + (hot ? " hot" : ""));
            e.style.display = DisplayStyle.None;
            var tint = soon ? Ui.Bone : ally ? Ui.Steel : cond ? Ui.Candle : Ui.Blood;
            // A cell that only waits on a marked hex shows the star alone, the same picture as the trigger cells (8-7 3).
            if (w.When != WaveWhen.Reach || icon != Kit.Icon.Skulls) Icon(e, icon, tint, "icon wave-icon");
            if (w.When == WaveWhen.Reach) Icon(e, Kit.Icon.Star, Ui.Candle, "icon wave-star");
            else if (w.When == WaveWhen.Kills) L(e, w.Done + "/" + w.Need, "wave-num frac");
            else if (!ally || !soon) L(e, w.Left.ToString(), "wave-num");
            if (w.Every > 0) Icon(e, Kit.Icon.Loop, Ui.Bone, "icon wave-loop");
            for (var i = 1; i < e.childCount; i++) e[i].style.marginLeft = 8f;
            if (soon && !ally) e.schedule.Execute(() => e.style.backgroundColor = Fx.Bright(Ui.Blood, Fx.PulseK())).Every(16);
            tiles.Add((e, at));
            if (!waveMarks.TryGetValue(w.Key, out var marks)) waveMarks[w.Key] = marks = new List<VisualElement>();
            marks.Add(e);
            return e;
        }

        void DeployHover(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            var b = s.Battle;
            foreach (var enemy in b.Enemies)
                Head(headLayer, enemy, st, false, 0, false);
            var ins = s.InspectUnit is int id ? b.Find(id) : null;
            var show = st.Hover ?? (st.HoverTile == null ? ins : null);
            if (show == null)
            {
                if (st.HoverArrival is Placement pa) ArrivalPanel(root, b, pa);
                else if (st.HoverReinforce != null) ReinforcePanel(root, b, st.HoverReinforce);
                else if (st.HoverTile is Hex th) TilePanel(root, b, th, "deploy-side");
                return;
            }
            var p = Panel(root, b, show, "deploy-side", true);
            if (show.Side != Side.Ally) return;
            var uid = show.Id;
            Btn(p, Loc.T("unit.card.recall"), () => a.Recall?.Invoke(uid), BtnKind.Normal, true, null, "recall");
        }

        VisualElement RosterRow(VisualElement parent, UnitType t, string k, bool on, bool can, IEnumerable<string> upgrades, Action pick)
        {
            var row = E(parent, "roster-row row", true);
            row.name = "Roster " + k;
            Frame(row, art, on ? Ui.Steel : Ui.Line);
            row.Q(className: "panel-frame").AddToClassList("thin");
            Icon(row, art.Icon(k), on ? Ui.Steel : Ui.Muted, "icon roster-icon");
            var col = E(row, "roster-info col");
            var top = E(col, "row");
            L(top, Loc.Text(t.Name), "roster-name");
            Value(top, Kit.Icon.Pop, t.Pop.ToString(), can ? Ui.Candle : Ui.Blood, can ? Ui.Muted : Ui.Blood, Loc.T("battle.pop"));
            if (t.Silver > 0) Value(top, Kit.Icon.Silver, t.Silver.ToString(), can ? Ui.Candle : Ui.Blood, can ? Ui.Muted : Ui.Blood, Loc.T("battle.silver"));
            Stats(col, Battle.Preview(k, upgrades));
            Click(row, pick);
            return row;
        }

        void Stats(VisualElement parent, Unit u)
        {
            var row = E(parent, "unit-stats row");
            Value(row, Kit.Icon.Hp, u.Hp.ToString(), Ui.SteelDim, Ui.Muted, Loc.T("unit.card.hp"));
            Value(row, Kit.Icon.Atk, BattleScreen.Atk(u), Ui.SteelDim, Ui.Muted, Loc.T("unit.card.atk"));
            Value(row, Kit.Icon.Def, u.Def.ToString(), Ui.SteelDim, Ui.Muted, Loc.T("unit.card.def"));
            Value(row, Kit.Icon.Mov, u.Mov.ToString(), Ui.SteelDim, Ui.Muted, Loc.T("unit.card.mov"));
            Value(row, Kit.Icon.Rng, u.Rng.ToString(), Ui.SteelDim, Ui.Muted, Loc.T("unit.card.rng"));
        }

        // named: the deploy briefing shows the section name above the row; the fight goal box keeps it in a tooltip (ui-style.md 14-1 3).
        VisualElement Def(VisualElement parent, string kind, string icon, Color iconColor, string value, string name, bool named = true)
        {
            if (named) L(parent, name, "sec-name");
            var row = E(parent, "def row " + kind, !named);
            Icon(row, icon, iconColor, "icon def-icon");
            L(row, value, "def-text");
            if (!named) Tip(row, name, 300);
            return row;
        }

        // docs/ui/tutorial.md 4: the closed window's one line; a click opens that window again.
        void HowtoLine(VisualElement parent, HudState st, BattleActions a)
        {
            var line = E(parent, "howto-line card row", true);
            line.name = "Line " + st.Line.Id;
            E(line, "howto-replay");
            Rich(line, HowtoWindow.Text(st.Line, "now"), "howto-now card");
            Click(line, a.ReopenHowto);
            Tip(line, Loc.T("howto.again"), 500);
        }

        // battle-hud.md 3-9 (#154). AllMinions can only be judged at the end, so it never shows as missed.
        void GoalBox(VisualElement root, Battle b)
        {
            var box = E(root, "box goal-box col");
            Frame(box, art, Ui.SteelDim);
            L(box, Loc.Text(b.Stage.Label) + " · " + Loc.Text(b.Stage.Title), "goal-stage display");
            Def(box, "goal", Kit.Icon.Boss, Ui.Blood, Loc.Text(b.Stage.Objective), Loc.T("battle.objective"), false);
            var lost = !b.BonusMet && b.Stage.Bonus.Type != BonusType.AllMinions;
            var text = Loc.Text(b.Stage.Bonus.Text);
            var bonus = Def(box, "bonus", Kit.Icon.Star, lost ? Ui.Dim : Ui.Candle, lost ? "<s>" + text + "</s>" : text, Loc.T("battle.bonus"), false);
            bonus.EnableInClassList("lost", lost);
        }

        // ---------- player / enemy turn (battle-hud.md 3, 4) ----------

        void Fight(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            var b = s.Battle;
            var stats = E(root, "fight-stats row");
            var spawns = b.Enemies.Count(e => e.Role == Role.Spawn);
            Value(stats, Kit.Icon.Turn, b.Turn.ToString(), Ui.Bone, Ui.Bone, Loc.T("battle.turn"));
            if (b.Stage.Goal == Goal.Defense)
                Value(stats, Kit.Icon.Flag, Loc.T("battle.turnsLeft", b.Stage.Hold - b.Turn + 1), Ui.Candle, Ui.Candle, Loc.Text(b.Stage.Objective));
            Value(stats, Kit.Icon.Pop, b.Allies.Count().ToString(), Ui.Steel, Ui.Steel, Loc.T("battle.allies"));
            Value(stats, Kit.Icon.Skulls, b.Enemies.Count(e => e.Role != Role.Spawn).ToString(), Ui.Blood, Ui.Blood, Loc.T("battle.enemies"));
            Value(stats, Kit.Icon.Fang, spawns + (b.Corpses.Count > 0 ? " +" + b.Corpses.Count : ""), Ui.Spawn, Ui.Spawn, Loc.T("unit.card.spawn"));
            // Keep the shortcut for comparing all enemies on screen.
            var alt = E(stats, "row", true);
            L(alt, "Alt", st.Alt ? "alt-key on" : "alt-key");
            Icon(alt, Kit.Icon.Mov, st.Alt ? Ui.Blood : Ui.Muted, "icon alt-icon");
            Tip(alt, Loc.T("hud.altTip"), 200);
            var goal = E(root, "goal-col col");
            GoalBox(goal, b);
            if (st.Line != null) HowtoLine(goal, st, a);
            Log(root, b, st, a);
        }

        void FightHover(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            var b = s.Battle;
            var sel = s.SelectedUnit;
            if (!st.EnemyPlaying)
            {
                var ally = sel ?? (st.Hover != null && st.Hover.Side == Side.Ally ? st.Hover : null);
                if (ally != null) BarUnit(root, b, ally);
                if (sel != null && b.Phase == Phase.Player && !sel.Acted) Actions(root, s, a);
            }
            var mendTarget = sel != null && s.Mode == SelectMode.Mend && b.CanMend(sel, st.Hover) ? st.Hover : null;
            if (st.HoverCorpse != null) CorpsePanel(root, st.HoverCorpse);
            else if (st.HoverArrival is Placement pa) ArrivalPanel(root, b, pa);
            else if (st.HoverReinforce != null) ReinforcePanel(root, b, st.HoverReinforce);
            else if (mendTarget != null) Panel(root, b, mendTarget, "other-side", true, b.MendAmount(sel, mendTarget));
            else if (st.Hover != null && st.Hover.Side == Side.Enemy) Panel(root, b, st.Hover, "other-side", true);
            else if (st.HoverTile is Hex th) TilePanel(root, b, th, "other-side");
            var why = BattleScreen.AimWhy(s, st.Hover);
            if (why != null) L(root, why, "hint aim");

            var atk = new HashSet<Hex>(s.Overlay().Where(m => m.Mark == Mark.Atk).Select(m => m.Hex));
            var aimed = sel != null && st.Hover != null && atk.Contains(st.Hover.Pos);
            var splash = aimed ? b.Splashed(sel, st.Hover).ToList() : null;
            foreach (var u in b.Units)
            {
                var dmg = aimed && st.Hover == u ? b.Damage(sel, u) : splash != null && splash.Contains(u) ? 1 : 0;
                var ready = b.Phase == Phase.Player && !st.EnemyPlaying && !u.Acted &&
                    (u.Role == Role.Ally || u.Role == Role.Escort && u.MovLeft > 0);
                Head(headLayer, u, st, u == sel, dmg, ready);
            }
            if (st.Hover != null && heads.TryGetValue(st.Hover.Id, out var top)) top.Root.BringToFront();
        }

        static readonly Dictionary<string, (string icon, Color color)> LogIcon = new Dictionary<string, (string, Color)>
        {
            ["k"] = (Kit.Icon.Dead, Ui.Blood), ["s"] = (Kit.Icon.Fang, Ui.Spawn), ["h"] = (Kit.Icon.Target, Ui.MoonBlood),
        };

        void Log(VisualElement root, Battle b, HudState st, BattleActions a)
        {
            var col = E(root, "log col");
            var head = L(col, Loc.T("battle.log") + (st.LogOpen ? " ▴" : " ▾"), "log-head");
            head.pickingMode = PickingMode.Position;
            Click(head, a.ToggleLog);
            if (!st.LogOpen)
            {
                foreach (var l in b.Log.Take(1)) LogLine(col, l);
                return;
            }
            var view = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            view.AddToClassList("log-lines");
            col.Add(view);
            foreach (var l in b.Log) LogLine(view, l);
        }

        void LogLine(VisualElement parent, LogEntry l)
        {
            var row = E(parent, "log-line row");
            if (LogIcon.TryGetValue(l.Style, out var ic)) Icon(row, ic.icon, ic.color, "icon log-icon");
            L(row, Loc.Text(l.Text), "log-text", l.Style == "t" ? Ui.Dim : Ui.Muted);
        }

        VisualElement StatCell(VisualElement row, string icon, string value, string label, Color iconColor, Color valueColor, string watch = null)
        {
            var cell = E(row, "stat", true);
            Icon(cell, icon, iconColor, "icon stat-icon");
            var v = L(cell, value, "stat-value", valueColor);
            if (watch != null) Watch(v, watch);
            Tip(cell, label, 300);
            return cell;
        }

        // battle-hud.md 3-4: allies spend their move over the turn, so they show what is left; enemies never move in the player turn.
        static string MovText(Unit o) => o.Side == Side.Ally ? o.MovLeft + "/" + o.Mov : o.Mov.ToString();

        // The five numbers every unit panel shows; watch is the unit id when changes should flash. Returns the hp cell.
        VisualElement StatRows(VisualElement col, Color color, string hp, string mov, string atk, int def, int rng, Color? hpColor = null, string watch = null)
        {
            var big = E(col, "big row");
            var cell = StatCell(big, Kit.Icon.Hp, hp, Loc.T("unit.card.hp"), color, hpColor ?? Ui.Bone, watch == null ? null : "hp" + watch);
            StatCell(big, Kit.Icon.Mov, mov, Loc.T("unit.card.mov"), color, Ui.Bone, watch == null ? null : "mov" + watch);
            var small = E(col, "small row");
            StatCell(small, Kit.Icon.Atk, atk, Loc.T("unit.card.atk"), color, Ui.Muted);
            StatCell(small, Kit.Icon.Def, def.ToString(), Loc.T("unit.card.def"), color, Ui.Muted);
            StatCell(small, Kit.Icon.Rng, rng.ToString(), Loc.T("unit.card.rng"), color, Ui.Muted);
            return cell;
        }

        VisualElement PanelFrame(VisualElement root, string name, string side, Color edge)
        {
            var p = E(root, "unit " + side, true);
            p.name = name;
            Frame(p, art, edge);
            if (!lastPanels.Contains(name)) Fx.Appear(p);
            panels.Add(name);
            return p;
        }

        VisualElement Panel(VisualElement root, Battle b, Unit o, string side, bool lit, int heal = 0)
        {
            var spawn = o.Role == Role.Spawn;
            var color = o.Side == Side.Ally ? Ui.Steel : spawn ? Ui.Spawn : Ui.Blood;
            var dim = o.Side == Side.Ally ? Ui.SteelDim : spawn ? Ui.Alpha(Ui.Spawn, 0.6f) : Ui.BloodDim;
            var p = PanelFrame(root, "Panel " + o.Id, side, lit ? color : dim);
            if (o.Side == Side.Enemy && !spawn) Spikes(p, color);
            if (spawn) CornerBadge(p, Kit.Icon.Fang, Ui.Spawn);
            var col = E(p, "unit-body col");
            var head = E(col, "unit-head row");
            // In a wrapping row a long name would drop under the weapon instead of folding beside it.
            var title = E(head, "unit-title row");
            if (o.Type != null && art.Icon(o.Type) is string wi) Icon(title, wi, color, "icon unit-weapon");
            L(title, spawn ? Loc.T("hud.spawnOf", o.Origin) : Loc.Text(o.Name), "unit-name display");
            if (o.Role == Role.Escort) L(head, Loc.T("unit.card.escort"), "unit-tag");
            var hp = StatRows(col, color, o.Hp + "/" + o.MaxHp, MovText(o), BattleScreen.Atk(o), o.Def, o.Rng, o.Side == Side.Ally && o.Hp * 3 <= o.MaxHp ? Ui.Blood : Ui.Bone, o.Id.ToString());
            if (heal > 0) L(hp, "+" + heal, "stat-value stat-heal");
            var (warn, wc) = Warning(b, o);
            if (warn != null) L(col, warn, "warn", wc);
            if (o.Side == Side.Ally && BattleScreen.Skills(o) is string sk) L(col, sk, "skills");
            Tip(p, BattleScreen.Note(o), 500);
            var id = o.Id;
            InfoBtn(hp.parent, art, tip, () => acts?.Detail?.Invoke(id), infoOn);
            return p;
        }

        // battle-hud.md 3-4 8 (#166): the picked, else hovered, ally on a tab over the bar.
        void BarUnit(VisualElement root, Battle b, Unit o)
        {
            var p = E(root, "bar-tab", true);
            var row = E(p, "bar-tab-row row");
            var title = E(row, "bar-title row");
            if (o.Type != null && art.Icon(o.Type) is string wi) Icon(title, wi, Ui.Steel, "icon bar-weapon");
            L(title, Loc.Text(o.Name), "bar-name");
            if (o.Role == Role.Escort) L(title, Loc.T("unit.card.escort"), "unit-tag");
            var big = E(row, "bar-stats big row");
            BarStat(big, "hp", o.Hp + "/" + o.MaxHp, Loc.T("unit.card.hp"), o.Hp * 3 <= o.MaxHp ? Ui.Blood : Ui.Bone, "hp" + o.Id);
            BarStat(big, "mov", MovText(o), Loc.T("unit.card.mov"), Ui.Bone, "mov" + o.Id);
            var small = E(row, "bar-stats small row");
            BarStat(small, "atk", BattleScreen.Atk(o), Loc.T("unit.card.atk"), Ui.Muted);
            BarStat(small, "def", o.Def.ToString(), Loc.T("unit.card.def"), Ui.Muted);
            BarStat(small, "rng", o.Rng.ToString(), Loc.T("unit.card.rng"), Ui.Muted);
            // Skills that work by themselves: small rounds after the small numbers, their names in the tooltip.
            foreach (var name in BattleScreen.Passives(o))
            {
                var round = E(small, "passive", true);
                BarIcon(round, "up", Ui.Muted);
                Tip(round, name, 200);
            }
            var id = o.Id;
            var info = E(row, "bar-info-key", true);
            L(info, "T");
            Click(info, () => acts?.Detail?.Invoke(id), infoOn);
            info.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            Tip(info, Loc.T("detail.open"), 300);
            var (warn, wc) = Warning(b, o);
            if (warn != null)
            {
                // One line over the row; a long warning ends in "…" and reads whole in its tooltip.
                var w = L(null, warn, "warn bar-warn", wc);
                w.pickingMode = PickingMode.Position;
                p.Insert(0, w);
                Tip(w, warn, 300);
            }
            Tip(p, BattleScreen.Note(o), 500);
        }

        void BarStat(VisualElement row, string icon, string value, string label, Color valueColor, string watch = null)
        {
            var cell = E(row, "stat", true);
            BarIcon(cell, icon, Ui.Steel, " stat-icon");
            var v = L(cell, value, "stat-value", valueColor);
            if (watch != null) Watch(v, watch);
            Tip(cell, label, 300);
        }

        // battle-hud.md 3-4 (#166): the bar's own icons from the #153 mock, UI/Bar/<name>.svg through the .bi-<name> classes in Battle.uss.
        static VisualElement BarIcon(VisualElement parent, string name, Color tint, string classes = "")
        {
            var e = E(parent, "bar-icon bi-" + name + classes);
            e.style.unityBackgroundImageTintColor = tint;
            return e;
        }

        static readonly Dictionary<string, string> BarIcons = new Dictionary<string, string>
        {
            [Kit.Icon.Mov] = "mov", [Kit.Icon.Atk] = "atk", [Kit.Icon.Wait] = "wait", [Kit.Icon.Dead] = "skull", [Kit.Icon.Heal] = "heal",
            [Kit.Icon.Target] = "trap", [Kit.Icon.Trap] = "trap", [Kit.Icon.Lamp] = "lamp", [Kit.Icon.Fang] = "bury", [Kit.Icon.Mound] = "mound",
        };

        static (string, Color) Warning(Battle b, Unit o)
        {
            if (o.Side == Side.Ally && b.EatTarget == o.Id) return (Loc.T("hud.warn.target"), Ui.Blood);
            if (o.Side == Side.Ally && b.Phase == Phase.Player && b.Watched() == o) return (Loc.T("hud.warn.gaze"), Ui.Blood);
            if (o.Side == Side.Ally && b.Board.Lit(o.Pos)) return (Loc.T("hud.warn.lit"), Ui.Candle);
            if (o.JustRisen) return (Loc.T("hud.warn.risen"), Ui.Spawn);
            if (o.Role == Role.Vampire && o.Asleep) return (Loc.T("hud.warn.coffin", Rules.MoonWake), Ui.Candle);
            if (o.Stance == Stance.Guard) return (DetailModel.GuardText(o), Ui.Candle);
            if (o.Stance == Stance.Hold) return (Loc.T("unit.card.stance.hold"), Ui.Muted);
            return (null, default);
        }

        // battle-hud.md 3-10 1 (#179): a cell card trails the pointer, flipping sides to stay on screen; hidden until its size is known.
        static void AtPointer(VisualElement p)
        {
            const float gap = 32f;
            p.style.right = StyleKeyword.Auto;
            p.style.bottom = StyleKeyword.Auto;
            p.style.visibility = Visibility.Hidden;
            void Place()
            {
                if (p.parent == null || !(Pointer(p.panel) is Vector2 world) || float.IsNaN(p.layout.height)) return;
                var at = p.parent.WorldToLocal(world);
                var room = p.parent.contentRect;
                var w = p.layout.width;
                var h = p.layout.height;
                var x = at.x + gap + w <= room.width ? at.x + gap : at.x - gap - w;
                var y = at.y + gap + h <= room.height ? at.y + gap : at.y - gap - h;
                p.style.left = Mathf.Clamp(x, 0f, Mathf.Max(0f, room.width - w));
                p.style.top = Mathf.Clamp(y, 0f, Mathf.Max(0f, room.height - h));
                p.style.visibility = Visibility.Visible;
            }
            p.RegisterCallback<GeometryChangedEvent>(_ => Place());
            p.schedule.Execute(Place).Every(16);
        }

        // docs/systems/reinforce.md 4-1: an ally reinforcement zone not opened yet.
        void ReinforcePanel(VisualElement root, Battle b, Reinforcement r)
        {
            var p = PanelFrame(root, "Reinforce " + r.Trigger, "ally-side", Ui.Steel);
            AtPointer(p);
            var col = E(p, "unit-body col");
            var head = E(col, "unit-head row");
            L(head, Loc.T("unit.card.reinforce", r.Pop), "unit-name display");
            L(col, BattleScreen.WhenText(BattleScreen.When(b, r.Trigger), true), "warn", Ui.Steel);
        }

        // docs/systems/waves.md 4: a reinforcement not on the board yet.
        void ArrivalPanel(VisualElement root, Battle b, Placement a)
        {
            var m = GameData.Minion(a.Kind);
            var p = PanelFrame(root, "Arrival " + a.Col + "," + a.Row, "other-side", Ui.Blood);
            AtPointer(p);
            var col = E(p, "unit-body col");
            var head = E(col, "unit-head row");
            L(head, Loc.Text(m.Name), "unit-name display");
            L(head, BattleScreen.WhenText(BattleScreen.When(b, a)), "unit-tag");
            StatRows(col, Ui.Blood, m.Hp.ToString(), m.Mov.ToString(), m.Atk.ToString(), m.Def, m.Rng);
            L(col, Loc.Text(m.Note), "warn", Ui.Blood);
        }

        // battle-hud.md 3-10 (#156): the rules window's term rows, for one cell.
        void TilePanel(VisualElement root, Battle b, Hex h, string side)
        {
            var terms = BattleScreen.TileTerms(b, h);
            var p = PanelFrame(root, "Tile " + h.Col + "," + h.Row, side + " tile", Ui.Steel);
            // #179: light-only cells (the campfire and its glow) cover wide areas, so their card stays in the corner.
            if (terms.Any(t => t.Id != "light")) AtPointer(p);
            var col = E(p, "unit-body col");
            foreach (var t in terms)
            {
                var row = E(col, "rules-term tile-term row");
                row.name = "Term " + t.Id;
                Icon(row, t.Icon, t.Color, "icon rules-term-icon");
                var text = E(row, "rules-term-text");
                L(text, t.Name, "rules-term-name", t.Color);
                L(text, t.Desc, "rules-term-desc");
            }
        }

        void CorpsePanel(VisualElement root, Corpse c)
        {
            var p = PanelFrame(root, "Corpse " + c.Id, "other-side", Ui.Spawn);
            CornerBadge(p, Kit.Icon.Fang, Ui.Spawn);
            var col = E(p, "unit-body col");
            var head = E(col, "unit-head row");
            L(head, Loc.T("unit.card.corpseOf", c.Name), "unit-name display");
            L(head, Loc.T("unit.card.corpse"), "unit-tag");
            StatRows(col, Ui.Spawn, c.MaxHp.ToString(), c.Mov.ToString(), c.Atk.ToString(), 0, 1);
            L(col, Loc.T("hud.warn.corpse"), "warn", Ui.Spawn);
        }

        // .decor stands out of its frame on purpose (UiAudit skips it); .overhang is its full-size holder.
        void Spikes(VisualElement p, Color c)
        {
            var decor = E(p, "overhang decor");
            Icon(decor, "SPR_DarkFantasyMenus_Greeble_Spikes_02_TopLeft", c, "icon spike left");
            Icon(decor, "SPR_DarkFantasyMenus_Greeble_Spikes_02_TopRight", c, "icon spike right");
        }

        void CornerBadge(VisualElement p, string icon, Color c) => Icon(E(p, "overhang decor"), icon, c, "icon corner-badge");

        // battle-hud.md 3-4: the selected unit's actions as icons in one row inside the bar, left of the round button.
        void Actions(VisualElement root, BattleSession s, BattleActions a)
        {
            var row = E(root, "action-row");
            foreach (var x in BattleScreen.Slots(s, a))
            {
                var slot = E(row, x.On ? "slot on" : "slot", true);
                BarIcon(slot, BarIcons[x.Icon], x.Color);
                Tip(slot, x.Label, 200);
                L(slot, x.Key.ToString(), "slot-key");
                if (x.Count != null) L(slot, x.Count, x.Ready ? "slot-count" : "slot-count empty");
                Click(slot, x.Act, x.Ready);
            }
        }

        // ---------- heads (ui-style.md 8-1, 8-3, 8-4) ----------

        const float HeadBarW = 72f;

        // ui-style.md 8-1 3 (#154): the bar keeps its height; the 22 px hp over it pokes about 6 above, so what sits over the bar goes that much higher.
        const float HpLift = 6f;

        VisualElement EnemyBadge(VisualElement parent, Unit u, HudState st)
        {
            var tint = u.Stance switch
            {
                Stance.Guard => Ui.Candle,
                Stance.Hold => Ui.Steel,
                _ => Color.Lerp(Ui.Blood, Ui.Bone, 0.55f),
            };
            if (!st.Alt)
            {
                if (u.Stance == Stance.Hold) return L(parent, Loc.T("state.hold"), "head-stance", tint);
                var badge = E(parent, "head-stance");
                BarIcon(badge, u.Stance == Stance.Guard ? "guard" : "charge", tint);
                return badge;
            }
            if (st.EnemyPlaying) tint = Ui.Bone;
            var row = E(parent, "head-mov");
            Icon(row, "ICON_DarkFantasy_Stat_Speed_01_Stroke", tint);
            L(row, u.Mov.ToString(), "outline");
            if (u.Rng >= 2)
            {
                Icon(row, Kit.Icon.Rng, tint);
                L(row, u.Rng.ToString(), "outline");
            }
            return row;
        }

        void Head(VisualElement layer, Unit u, HudState st, bool selected, int damage, bool ready)
        {
            // A coffin has no standing UnitView to anchor a health bar.
            if (u.Asleep)
            {
                if (!st.EnemyPlaying)
                {
                    var coffin = L(layer, Loc.T("state.coffin", Rules.MoonWake), "head-stance coffin", Ui.Muted);
                    coffin.style.display = DisplayStyle.None;
                    tiles.Add((coffin, u.Pos));
                }
                return;
            }
            var showHp = selected || u == st.Hover;
            var enemy = u.Side == Side.Enemy;
            var cells = Mathf.Max(1, u.MaxHp);
            var full = u.Hp;
            var lost = damage > 0 ? full - Mathf.Max(0, u.Hp - damage) : 0;
            var color = u.Side == Side.Ally ? Ui.Steel : u.Role == Role.Spawn ? Ui.Spawn : Ui.Blood;
            var boss = u.Role == Role.Vampire;
            var rt = E(layer, boss ? "head boss-head" : "head");
            rt.style.display = DisplayStyle.None;
            E(rt, "head-back");
            VisualElement[] imgs = null;
            VisualElement fill = null;
            if (boss) fill = BossBar(rt, u, lost);
            else
            {
                imgs = new VisualElement[cells];
                for (var i = 0; i < cells; i++)
                {
                    var c = E(rt, "cell");
                    c.style.left = HeadBarW * i / cells;
                    c.style.width = HeadBarW / cells;
                    c.style.backgroundColor = i < full ? color : Ui.Deep;
                    imgs[i] = c;
                    if (i >= full - lost && i < full) blink.Add(c);
                }
                for (var i = 1; i < cells; i++) E(rt, "divider").style.left = HeadBarW * i / cells;
                // ui-style.md 8-1 8: the side reads from the shape too, not only the colour.
                if (u.Role == Role.Spawn) Icon(rt, Kit.Icon.Fang, Ui.Spawn, "icon head-fang");
                else if (u.Side == Side.Enemy)
                {
                    E(rt, "head-spike left");
                    E(rt, "head-spike right");
                }
            }
            if (u.Def > 0)
            {
                var shields = E(rt, "shields");
                for (var i = 0; i < u.Def; i++) Icon(shields, Kit.Icon.BoardDef, Ui.Bone, "icon shield");
            }
            if (damage > 0)
            {
                var at = E(rt, "damage");
                if (damage >= u.Hp) Icon(at, "ICON_DarkFantasy_Status_Dead_01_Stroke", Color.white);
                else L(at, "−" + damage, "outline", u.Side == Side.Ally ? Ui.Blood : Ui.Bone);
            }
            var y = (boss ? (u.Def > 0 ? 36f : 20f) : u.Def > 0 ? 24f : 16f) + (showHp ? HpLift : 0f);
            if (showHp) Watch(L(rt, u.Hp + "/" + u.MaxHp, "head-hp outline"), "hp" + u.Id);
            // One row per enemy keeps Alt clear of the next unit's bar at the far zoom.
            if (enemy && (!st.EnemyPlaying || st.Alt))
            {
                EnemyBadge(rt, u, st).style.bottom = y + 4f;
                y += 38f;
            }
            // battle-hud.md 3-7 9 (#128): what this ally still has this turn.
            if (ready)
            {
                var left = E(rt, "head-ready");
                left.style.bottom = y - 4f;
                if (!u.Moved) Icon(left, Kit.Icon.Mov, Ui.Steel);
                if (u.Role == Role.Ally) Icon(left, Kit.Icon.Atk, Ui.Steel);
                y += 34f;
            }
            if (st.EatTarget == u.Id) { Icon(rt, Kit.Icon.Target, Ui.Blood, "icon head-target").style.bottom = y; y += 24f; }
            if (st.Watched == u.Id) { Gaze(rt, u.Id, st.WatchSure).style.bottom = y; y += 24f; }
            if (u.Pinned) { Icon(rt, Kit.Icon.Pinned, Ui.Steel, "icon head-target").style.bottom = y; y += 24f; }
            if (u.Branded) Icon(rt, Kit.Icon.Branded, Ui.Candle, "icon head-target").style.bottom = y;
            heads[u.Id] = new HeadMark { Root = rt, Cells = imgs, Fill = fill, MaxHp = Mathf.Max(1, u.MaxHp), Lost = boss ? lost : 0, Color = color };
        }

        // ui-style.md 8-9 1: on the full-moon beat once the moon is full, dim one death short of it.
        VisualElement Gaze(VisualElement rt, int id, bool sure)
        {
            if (gazeId != id) { gazeId = id; gazeT0 = Time.unscaledTime; }
            var eye = Icon(rt, Kit.Icon.Gaze, Ui.Blood, "icon head-target");
            void Beat() { eye.style.opacity = Mathf.Clamp01((Time.unscaledTime - gazeT0) / 0.15f) * (sure ? 0.8f + (Fx.PulseK() - 1f) * 2f : 0.55f); }
            Beat();
            eye.schedule.Execute(Beat).Every(16);
            return eye;
        }

        const float BossBarW = 120f;

        // ui-style.md 8-5: boss hp runs to 42, too many cells for a bar, so one fill with a tick every 5 and the number inside.
        VisualElement BossBar(VisualElement rt, Unit u, int lost)
        {
            var max = Mathf.Max(1, u.MaxHp);
            E(rt, "boss-empty").style.backgroundColor = Ui.Deep;
            var fill = E(rt, "boss-fill");
            fill.style.width = BossBarW * (u.Hp - lost) / max;
            if (lost > 0)
            {
                var piece = E(rt, "boss-fill");
                piece.style.left = BossBarW * (u.Hp - lost) / max;
                piece.style.width = BossBarW * lost / max;
                blink.Add(piece);
            }
            for (var hp = 5; hp < max; hp += 5) E(rt, "divider boss-tick").style.left = BossBarW * hp / max;
            Picture(E(rt, "boss-frame"), S("SPR_DarkFantasyMenus_Frame_Bar_Medium_01"), Ui.Blood);
            Icon(rt, "SPR_DarkFantasyMenus_Greeble_DemonSkull_01", Ui.Blood, "icon boss-skull");
            return fill;
        }

        // ---------- result (battle-hud.md 5) ----------

        public void Over(VisualElement root, OverInfo o, BattleActions a)
        {
            root.Clear();
            var veil = E(root, "veil", true);
            var hue = o.Won ? Ui.Sun : Ui.Blood;
            var stg = o.Stage;
            var t0 = Time.unscaledTime;
            var burst = E(veil, "over-burst");
            burst.generateVisualContent += ctx => Stamp(ctx, o.Won, Time.unscaledTime - t0);
            var title = L(veil, Loc.T(o.Won ? "over.won" : "over.lost"), "over-title display enter", hue);
            var titleTip = Loc.Text(o.Line);

            var box = E(veil, "window over-box col enter", true);
            Frame(box, art, o.Won ? Ui.Steel : Ui.Blood);
            var lines = new List<VisualElement>();
            void Line(string icon, Color iconColor, string name, string text, string value, Color valueColor)
            {
                var row = E(box, "over-line row hidden");
                E(row, "over-flash");
                Icon(row, icon, iconColor);
                L(row, name, "over-line-name", Ui.Muted);
                L(row, text, "over-line-text", Ui.Bone);
                L(row, value, "over-line-value", valueColor);
                lines.Add(row);
            }
            var ok = o.Won && o.BonusOk;
            Line(Kit.Icon.Boss, Ui.Blood, Loc.T("battle.objective"), Loc.Text(stg.Objective), o.Won ? "✓" : "✕", o.Won ? Ui.Candle : Ui.Dim);
            Line(Kit.Icon.Star, Ui.Candle, Loc.T("battle.bonus"), Loc.Text(stg.Bonus.Text), ok ? "✓" : "✕", ok ? Ui.Candle : Ui.Dim);
            Line(Kit.Icon.Skulls, Ui.Muted, Loc.T("skeleton.name"), "", o.Kills.ToString(), Ui.Bone);
            Line(Kit.Icon.Dead, Ui.Blood, Loc.T("over.execs"), "", o.Stats.Executed.ToString(), o.Stats.Executed > 0 ? Ui.Blood : Ui.Dim);

            Label gold = null;
            var total = 0;
            var tail = E(box, "over-tail col enter");
            if (o.Won && o.Camp)
            {
                var r = o.Result;
                total = r.ClearGold + r.BonusGold;
                E(box, "over-rule");
                var rew = E(box, "over-reward row", true);
                L(rew, Loc.T("camp.reward"), "over-reward-name", Ui.Muted);
                Icon(rew, Kit.Icon.Gold, Ui.Candle);
                gold = L(rew, "0", "over-gold", Ui.Candle);
                Tip(rew, (r.FirstClear ? Loc.T("over.firstClear") : Loc.T("over.replayClear")) + "\n"
                    + Loc.T("over.bonus", Loc.Text(stg.Bonus.Text)) + " · " + (ok ? Loc.T("over.done") : Loc.T("over.failed")), 300);
                box.Add(tail);
                var nxt = Array.IndexOf(Campaign.Stages, stg) + 1;
                var next = nxt < Campaign.Stages.Length ? Campaign.Stages[nxt] : null;
                if (r.FirstClear && next != null)
                {
                    var news = E(tail, "unlocked row", true);
                    Icon(news, Kit.Icon.Flag, Ui.Sun);
                    L(news, Loc.Text(next.Title));
                    foreach (var u in Campaign.UnlocksAt(nxt))
                        Tip(Icon(news, art.Icon(u), Ui.Candle, "icon new"), Loc.T("camp.new", GameData.Type(u).Name), 200);
                    Tip(news, Loc.T("over.nextOpen", next.Label, next.Title), 400);
                }
                if (r.FirstClear && next == null) titleTip += "\n" + Loc.T("over.campaignDone");
            }
            Tip(title, titleTip, 300);

            // docs/ui/tutorial.md 3-7: a won prologue goes on to the map first; a lost one offers the skip last.
            var acts = E(tail, "over-acts row");
            var onward = o.Camp || o.Intro;
            var w = onward ? 320f : 400f;
            var first = o.Camp || (o.Intro && o.Won);
            if (first) Btn(acts, Loc.T("over.toCamp"), a.ToCamp, BtnKind.Primary).style.width = w;
            Btn(acts, Loc.T("over.retry"), a.Retry, first ? BtnKind.Normal : BtnKind.Primary).style.width = w;
            Btn(acts, Loc.T("over.redeploy"), a.Redeploy, BtnKind.Normal).style.width = w;
            if (onward && !first) Btn(acts, Loc.T("battle.skipIntro"), a.ToCamp, BtnKind.Normal).style.width = w;
            UseFonts(root);

            var steps = new List<IVisualElementScheduledItem>();
            var playing = true;
            void At(long ms, Action act) => steps.Add(veil.schedule.Execute(act).StartingIn(ms));
            const long LineAt = 1700, Gap = 450;
            Fx.Later(veil, () => { veil.AddToClassList("lit"); title.RemoveFromClassList("enter"); });
            steps.Add(veil.schedule.Execute(burst.MarkDirtyRepaint).Every(16).ForDuration(2200));
            void Shake(float dx, float dy) { foreach (var e in new[] { title, burst }) { e.style.marginLeft = dx; e.style.marginTop = dy; } }
            steps.Add(veil.schedule.Execute(() =>
            {
                var k = (Time.unscaledTime - t0 - 0.12f) / 0.3f;
                var amp = k <= 0f || k >= 1f ? 0f : 14f * (1f - k);
                Shake(amp * Mathf.Sin(k * 60f), amp * Mathf.Cos(k * 47f));
            }).StartingIn(120).Every(16).ForDuration(500));
            At(1200, () => { title.AddToClassList("up"); burst.AddToClassList("gone"); box.RemoveFromClassList("enter"); });
            for (var i = 0; i < lines.Count; i++)
            {
                var row = lines[i];
                var flash = row.Q(className: "over-flash");
                At(LineAt + Gap * i, () =>
                {
                    row.RemoveFromClassList("hidden");
                    row.AddToClassList("enter");
                    flash.AddToClassList("on");
                    Fx.Later(row, () => { row.RemoveFromClassList("enter"); flash.RemoveFromClassList("on"); });
                    Sound.Play(x => x.playerTurn);
                });
            }
            var countMs = Gap * (lines.Count - 1);
            if (gold != null && total > 0)
            {
                steps.Add(veil.schedule.Execute(() =>
                {
                    var k = Mathf.Clamp01((Time.unscaledTime - t0 - LineAt / 1000f) / (countMs / 1000f));
                    gold.text = Mathf.RoundToInt(total * (1f - Mathf.Pow(1f - k, 3f))).ToString();
                }).StartingIn(LineAt).Every(16).ForDuration(LineAt + countMs)); // ForDuration counts from scheduling, not from the first run
                At(LineAt + countMs, () => { gold.text = total.ToString(); Fx.Flash(gold); Sound.Play(x => x.purchase); });
            }
            At(LineAt + countMs + 300, () => { tail.RemoveFromClassList("enter"); playing = false; });

            veil.RegisterCallback<ClickEvent>(e =>
            {
                if (playing)
                {
                    playing = false;
                    foreach (var s in steps) s.Pause();
                    veil.AddToClassList("instant");
                    veil.AddToClassList("lit");
                    title.RemoveFromClassList("enter");
                    title.AddToClassList("up");
                    burst.AddToClassList("gone");
                    Shake(0f, 0f);
                    box.RemoveFromClassList("enter");
                    tail.RemoveFromClassList("enter");
                    foreach (var row in lines) row.RemoveFromClassList("hidden");
                    if (gold != null) gold.text = total.ToString();
                }
                else if (e.target == veil) a.CloseOver?.Invoke();
            });
        }

        // battle-hud.md 5-1: a brush stroke wiped in behind the title and embers thrown off as it lands, flat colours only (no gradients, ui.md).
        static void Stamp(MeshGenerationContext ctx, bool won, float t)
        {
            var p = ctx.painter2D;
            var r = ctx.visualElement.contentRect;
            var c = r.center;
            var W = r.width * 0.82f;
            const float H = 200f;
            if (!won) Smoke(p, c, W, t - 0.12f);
            Brush(p, c, W, H, (t - 0.06f) / 0.18f, 1f, won ? Ui.BloodDim : Ui.Alpha(Ui.Ink, 0.92f), Ui.Alpha(Ui.Ink, 0.35f));
            var te = t - 0.12f;
            if (!won || te <= 0f || te >= 0.9f) return;
            for (var i = 0; i < 36; i++)
            {
                var ang = i * 2.39996f;
                var speed = 380f + (i * 73 % 5) * 90f;
                var at = new Vector2(c.x + ((i * 37 % 100) / 100f - 0.5f) * 600f + Mathf.Cos(ang) * speed * te, c.y + Mathf.Sin(ang) * speed * te + 700f * te * te);
                var size = 8f + i % 5 * 2f;
                p.fillColor = Ui.Alpha(i % 2 == 0 ? Ui.Candle : Ui.Sun, 1f - te / 0.9f);
                p.BeginPath();
                p.MoveTo(at + new Vector2(0f, -size));
                p.LineTo(at + new Vector2(size * 0.6f, 0f));
                p.LineTo(at + new Vector2(0f, size));
                p.LineTo(at + new Vector2(-size * 0.6f, 0f));
                p.ClosePath();
                p.Fill();
            }
        }

        // The brush stroke of 5-1 and 4-1: rough top and bottom edges, thin ends, a few grain lines; wiped in along dir (1 left to right, -1 back).
        public static void Brush(Painter2D p, Vector2 c, float W, float H, float progress, float dir, Color fill, Color grain)
        {
            var wipe = Mathf.Clamp01(progress);
            if (wipe <= 0f) return;
            wipe = 1f - (1f - wipe) * (1f - wipe);
            var n = H / 200f;
            float X(float u) => c.x - dir * W / 2f + dir * W * u;
            float Mid(float u) => c.y + (0.5f - u) * 30f * n;
            float Half(float u) => H / 2f * Mathf.Pow(Mathf.Sin(Mathf.PI * u), 0.7f);
            const int N = 60;
            p.fillColor = fill;
            p.BeginPath();
            for (var i = 0; i <= N; i++)
            {
                var u = wipe * i / N;
                var top = new Vector2(X(u), Mid(u) - Half(u) + n * (14f * Mathf.Sin(u * 37f) + 9f * Mathf.Sin(u * 91f + 1.3f)));
                if (i == 0) p.MoveTo(top); else p.LineTo(top);
            }
            for (var i = N; i >= 0; i--)
            {
                var u = wipe * i / N;
                p.LineTo(new Vector2(X(u), Mid(u) + Half(u) + n * (12f * Mathf.Sin(u * 43f + 0.7f) + 8f * Mathf.Sin(u * 107f))));
            }
            p.ClosePath();
            p.Fill();
            if (grain.a <= 0f) return;
            p.fillColor = grain;
            for (var k = 0; k < 6; k++)
            {
                var from = 0.04f + 0.07f * ((k * 3) % 5);
                var to = Mathf.Min(wipe, 0.62f + 0.06f * ((k * 2) % 6));
                if (to <= from) continue;
                var dy = (k - 2.5f) * H * 0.13f;
                p.BeginPath();
                p.MoveTo(new Vector2(X(from), Mid(from) + dy));
                p.LineTo(new Vector2(X(to), Mid(to) + dy));
                p.LineTo(new Vector2(X(to), Mid(to) + dy + 3f * n));
                p.LineTo(new Vector2(X(from), Mid(from) + dy + 3f * n));
                p.ClosePath();
                p.Fill();
            }
        }

        // battle-hud.md 5-1: a defeat leaves smoke instead of sparks, rising off the band's edges. Each puff is three discs, each disc three rings of falling alpha, since flat colours are all we may use (ui.md).
        static void Smoke(Painter2D p, Vector2 c, float w, float t)
        {
            for (var i = 0; i < 22; i++)
            {
                var life = (t - i * 0.02f) / 1.4f;
                if (life <= 0f || life >= 1f) continue;
                var grow = 1f - (1f - life) * (1f - life);
                var below = i % 3 == 0;
                var x = c.x + ((i * 13 % 22) / 21f - 0.5f) * w * 0.9f + (i % 2 == 0 ? 50f : -50f) * grow;
                var y = below ? c.y + 90f + 50f * grow : c.y - 90f - (150f + i % 3 * 50f) * grow;
                var size = 60f + i % 4 * 12f + (90f + i % 3 * 30f) * grow;
                var alpha = 0.5f * Mathf.Min(1f, life / 0.12f) * Mathf.Pow(1f - life, 2.5f);
                var tone = i % 2 == 0 ? Ui.Rgb(0x6b6274) : Ui.Rgb(0x8a8090);
                for (var k = 0; k < 3; k++)
                {
                    var ang = i + k * 2.1f;
                    var at = new Vector2(x, y) + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * size * 0.35f;
                    for (var ring = 2; ring >= 0; ring--)
                    {
                        p.fillColor = Ui.Alpha(tone, alpha * (ring == 0 ? 0.5f : ring == 1 ? 0.3f : 0.15f));
                        p.BeginPath();
                        p.Arc(at, size * (0.45f + k * 0.08f) * (1f + ring * 0.3f), 0f, 360f);
                        p.Fill();
                    }
                }
            }
        }
    }
}
