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
        // battle-hud.md 6-6: the confirm window on show and, for overwrite and load, its slot.
        public Ask Asking;
        public int AskSlot = -1;
        // battle-hud.md 6-3: the menu's rows while it is open, else null, and the picked one.
        public MenuRow[] Rows;
        public int Pick;
        // 6-5: the save and load window.
        public SlotPicker Slots;
        // Covered: a window is up, also the unit detail and the guide in their own documents (ui-style.md 5-3 7).
        public bool Alt, EnemyPlaying, Playing, RulesOpen, LogOpen, SettingsOpen, Covered, Demo, FullMoon, MoonFading;
        // The moon as played back so far; the model runs ahead during the enemy turn.
        public int Moon;
        // The same for hp: the model has already taken a blow that is still on its way.
        public Func<Unit, int> Hp = u => u.Hp;
        // docs/ui/rule-cards.md: the card on show or null, and which of how many it is.
        public BattleScreen.RuleCard Card;
        public int CardAt, CardCount;
        // A first meeting: the paper stands at the left so the cell it is about shows.
        public bool CardAside;
        // docs/ui/tutorial.md 4: the guide line on show and the cell it rings, or null.
        public Moment Line;
        public Hex? Ring;
        public IEnumerable<string> Upgrades = Enumerable.Empty<string>();
        // While the enemy turn plays back the model has already reached its end (a reinforcement deploy, the next target): #125, #126.
        public IReadOnlyList<int> Marks = System.Array.Empty<int>();
        // battle-hud.md 3-7 11: the allies the vampire would mark next enemy phase, and whether the moon is already full.
        public IReadOnlyList<int> Watched = System.Array.Empty<int>();
        public bool Deploying(Battle b) => b.Phase == Phase.Deploy && !EnemyPlaying;
    }

    // battle-hud.md 3-1, 3-6: a ring in equal steps from the top, the first On of them lit.
    public sealed class SegmentRing : VisualElement
    {
        public float Radius, Gap;
        public int Count, On;
        public Color Lit, Off;
        // On its way from another count: the steps between the two swell and take their colour (ui-style.md 12-4).
        int was;
        float k = 1f;

        public SegmentRing()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("segment-ring");
            generateVisualContent += Draw;
        }

        public void Turn(int before, float k)
        {
            was = before;
            this.k = k;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext c)
        {
            var p = c.painter2D;
            p.lineCap = LineCap.Round;
            var step = 360f / Mathf.Max(1, Count);
            for (var i = 0; i < Count; i++)
            {
                var turns = i < On != i < was;
                p.lineWidth = turns ? 6f + 6f * Mathf.Sin(Mathf.PI * k) : 6f;
                p.strokeColor = turns ? Color.Lerp(i < was ? Lit : Off, i < On ? Lit : Off, k) : i < On ? Lit : Off;
                p.BeginPath();
                p.Arc(contentRect.center, Radius, i * step - 90f + Gap / 2f, (i + 1) * step - 90f - Gap / 2f);
                p.Stroke();
            }
        }
    }

    // docs/ui/battle-hud.md in the docs/art/ui-style.md tokens on UI Toolkit. Places and sizes are Assets/_Project/UI/Battle.uss;
    // this builds the elements and sets what the battle state decides.
    public sealed class BattleHud
    {
        sealed class HeadMark
        {
            public VisualElement Root;
            public VisualElement[] Cells, Pips;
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
        // ui-style.md 7: the gauge is rebuilt with the HUD, so its motion lives here and is driven from Tick.
        VisualElement moonBox, moonBody, moonImg, moonGlow;
        int moonOn, moonDemand;
        readonly List<VisualElement> smoke = new List<VisualElement>();
        float moonFrom, moonTo = -1f, moonT0, popT0 = -99f, red, lastTick, moonSeen = 1f, moonRest;
        // ui-style.md 8-9 1: the eye fades in when the watched ally changes; kept across rebuilds.
        readonly Dictionary<int, float> gazeT0 = new Dictionary<int, float>();
        bool moonHot;
        // battle-hud.md 3-6: the end-turn moon brightens across rebuilds too.
        VisualElement turnBtn, turnLit, turnGlow;
        float turnK;
        bool turnFull;
        BattleActions acts;
        // The numbers and the log as last told while nothing was playing: the model is at the end of a turn or a blow before any of it has shown (battle-hud.md 3-5 1, 3-9 2).
        (int Turn, int Allies, int Minions, int Spawns, int Bodies, int Silver, bool Missed, LogEntry[] Log) told;

        // The unit card under the pointer, for unit details (unit-detail.md 2).
        public string HoverKind { get; private set; }
        // battle-hud.md 6-3 3: the turn and the allies left, as the menu's first row says them.
        public int Turn => told.Turn;
        public int Allies => told.Allies;
        // ui-style.md 12-4: the HUD, what hovering redraws alone, and the windows. The first two rest while a window hides the HUD, so nothing plays again when it comes back.
        readonly Motion main = new Motion(), hover = new Motion(), windows = new Motion();
        // Whether the last build showed the HUD; null until one has.
        bool? shown;
        // The cells each bar over a head showed, those before its hp last changed, and when that was.
        readonly Dictionary<int, (int Full, int Before, float T0)> bars = new Dictionary<int, (int, int, float)>();

        public BattleHud(ArtCatalog art, Label tip)
        {
            this.art = art;
            this.tip = tip;
        }

        Sprite S(string name) => art.Ui(name);

        VisualElement Icon(VisualElement parent, string sprite, Color tint, string classes = "icon") => ToolkitKit.Pic(parent, art, sprite, tint, classes);

        // The drawn part alone, filling its box (ui-style.md 9). The marks on the board use Icon: their sizes count the pack's empty margin.
        VisualElement Pic(VisualElement parent, string sprite, Color? tint = null)
        {
            var e = E(parent, "icon");
            ToolkitKit.Icon(e, art, sprite);
            if (tint is Color c) e.style.unityBackgroundImageTintColor = c;
            return e;
        }

        void Tip(VisualElement owner, string text, long delayMs) => ToolkitKit.Tip(owner, text, tip, delayMs);

        // Another battle: nothing on the screen is a change from the one before.
        public void Forget()
        {
            main.Forget();
            hover.Forget();
            bars.Clear();
            shown = null;
            told = default;
        }

        public void Build(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            if (!st.Covered) main.Next();
            var back = shown == false && !st.Covered;
            if (!st.Covered || shown != null) shown = !st.Covered;
            root.Clear();
            // The rebuilt card under the pointer says so again.
            HoverKind = null;
            var b = s.Battle;
            // AllMinions can only be judged at the end, so it never shows as missed.
            if (!st.EnemyPlaying && !st.Playing || told.Log == null)
                told = (b.Turn, b.Allies.Count(), b.Enemies.Count(e => e.Role != Role.Spawn), b.Enemies.Count(e => e.Role == Role.Spawn), b.Corpses.Count, b.Silver,
                    !b.BonusMet && b.Stage.Bonus.Type != BonusType.AllMinions, b.Log.ToArray());
            var deploying = st.Deploying(b);
            if (!st.Covered)
            {
                Shade(E(root, "shade"));
                Shades(root, b, deploying);
            }
            var hot = st.FullMoon ? null : s.Moon();
            if (st.FullMoon || st.MoonFading)
            {
                var vg = Vignette(root, 0.15f);
                if (st.MoonFading) Fx.FadeOut(vg, 0.4f);
            }
            else if (hot != null) Vignette(root, 0.08f);
            headLayer = E(root, "layer world");
            var hud = E(root, "spec");
            Moon(hud, b, hot, st.Moon, st.FullMoon);
            var moon = hud.childCount;
            seal = turnBtn = null;
            if (!st.Covered)
            {
                Goal(hud, b, st, a);
                if (deploying) Deploy(root, hud, s, st, a);
                else Fight(hud, s, st, a);
            }
            hoverLayer = E(root, "spec");
            Hover(s, st, a);
            UseFonts(root);
            // After the fonts, because these measure the words.
            if (seal != null) SealText(seal, BattleScreen.PrimaryLabel(b, false, out _));
            // Two words wrap in a box a little narrower than the card, because the layout rounds a text box outwards.
            foreach (var l in root.Query<Label>(className: "unit-card-name").ToList()) if (l.text.Contains(' ')) l.style.maxWidth = 96f; else FitWidth(l, 16f, 13f, 98f);
            if (turnBtn?.Q<Label>(className: "turn-name") is Label end && !end.ClassListContains("result")) FitWidth(end, end.ClassListContains("busy") ? 20f : 28f, 15f, 124f);
            if (back) foreach (var e in hud.Children().Skip(moon).Concat(root.Children().Skip(root.IndexOf(hud) + 1))) Fx.Run(e, 0.12f, Fx.Fade);
            if (!st.Covered) main.End(hud, root);
            Windows(root, b, st, a);
        }

        // Hovering only redraws the unit panels and heads; rebuilding the whole HUD per hovered cell stalled the frame.
        public void RebuildHover(BattleSession s, HudState st, BattleActions a)
        {
            if (hoverLayer == null || headLayer == null) return;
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
            foreach (var id in gazeT0.Keys.Where(id => !st.Watched.Contains(id)).ToList()) gazeT0.Remove(id);
            acts = a;
            if (!st.Covered) hover.Next();
            tiles.Clear();
            waveMarks.Clear();
            side = null;
            WaveBadges(headLayer, s.Battle, st);
            if (st.Ring is Hex ring)
            {
                var e = E(headLayer, "guide-ring");
                e.schedule.Execute(() => e.style.scale = new Scale(Vector3.one * (2f - Fx.PulseK()))).Every(16);
                tiles.Add((e, ring));
            }
            if (st.Deploying(s.Battle)) DeployHover(hoverLayer, s, st);
            else FightHover(hoverLayer, s, st, a);
            if (!st.Covered) hover.End(hoverLayer);
        }

        // ---------- per frame ----------

        public void Tick(Camera cam, BattleView view)
        {
            MoonTick();
            TurnTick();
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
            var behind = false;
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
                if (moonBody != null)
                {
                    var foot = RuntimePanelUtils.CameraTransformWorldToPanel(headLayer.panel, v.transform.position, cam);
                    behind |= moonBox.worldBound.Overlaps(Rect.MinMaxRect(p.x - 36f, p.y - 60f, p.x + 36f, foot.y));
                }
                // The view's hp follows the hit animations; the model already holds the result.
                if (h.Fill != null)
                {
                    h.Fill.style.width = BossBarW * Mathf.Clamp01(v.HpFraction - (float)h.Lost / h.MaxHp);
                    for (var i = 0; i < h.Pips.Length; i++) h.Pips[i].EnableInClassList("spent", i >= v.BarsLeft);
                    continue;
                }
                if (h.Cells == null) continue;
                var full = Mathf.CeilToInt(v.HpFraction * h.MaxHp - 0.001f);
                if (!bars.TryGetValue(kv.Key, out var bar)) bar = (full, full, float.MinValue);
                else if (bar.Full != full) bar = (full, bar.Full, Motion.Clock);
                bars[kv.Key] = bar;
                var k = Mathf.Clamp01((Motion.Clock - bar.T0) / 0.35f);
                for (var i = 0; i < h.Cells.Length; i++)
                    if (!blink.Contains(h.Cells[i])) h.Cells[i].style.backgroundColor = Color.Lerp(i < bar.Before != i < full ? Color.white : i < full ? h.Color : Ui.Deep, i < full ? h.Color : Ui.Deep, k);
            }
            MoonSee(behind);
            SideTick(cam, view);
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

        // battle-hud.md 2-1: the row at the bottom keeps the size of the smallest HUD, or its cards reach the seal.
        static VisualElement Steady(VisualElement root)
        {
            var e = E(root, "spec");
            var z = BattleFlow.HudZoom;
            e.style.width = e.style.height = Length.Percent(100f * z);
            e.style.scale = new Scale(Vector3.one / z);
            return e;
        }

        static readonly Dictionary<string, Texture2D> shades = new Dictionary<string, Texture2D>();

        static float Far(float u, float v) => Vector2.Distance(new Vector2(u, v), Vector2.one / 2f) * 2f;

        // battle-hud.md 1-5: words straight on the board rest on these.
        static void Shades(VisualElement root, Battle b, bool deploying)
        {
            VisualElement Add(VisualElement layer, string name, Func<float, float, float> dark)
            {
                if (!shades.TryGetValue(name, out var t) || t == null) shades[name] = t = FadeTexture(128, (u, v) => CampToolkit.Seen(dark(u, v)));
                var e = E(layer, "bleed shade-" + name);
                e.style.backgroundImage = new StyleBackground(t);
                e.style.unityBackgroundImageTintColor = Ui.Rgb(0x090a10);
                return e;
            }
            var back = E(root, "spec");
            Add(back, "top", (u, v) => 0.62f * v * Mathf.InverseLerp(270f, 500f, Mathf.Abs(u - 0.5f) * 1920f));
            Add(back, "left", (u, v) => 0.8f * Mathf.Clamp01(1f - Far(u, v)));
            if (!deploying) Add(back, "foot", (_, v) => v * 210f < 110f ? Mathf.Lerp(0.9f, 0.5f, v * 210f / 110f) : 0.5f * (1f - v) * 2.1f);
            else
            {
                // As deep as the list of foes is long.
                var deep = Mathf.Max(300f, 1.5f * (58f + 43f * (b.Stage.Foes.Length + (b.Pending.Count > 0 ? 1 : 0))));
                var right = Add(back, "right", (u, v) => 0.84f * Mathf.Clamp01(1f - Far(u, v)));
                right.style.top = 80f - deep;
                right.style.height = 2f * deep;
                Add(Steady(root), "row", (_, v) => v * 330f < 170f ? Mathf.Lerp(0.95f, 0.7f, (v * 330f - 40f) / 130f) : 0.7f * (1f - v) * 330f / 160f);
            }
        }

        static Texture2D moonTex, glowTex;
        static readonly Texture2D[] puffTex = new Texture2D[3];
        const int Puffs = 14;
        static readonly Color MoonPale = Color.white, MoonCopper = new Color(1f, 0.36f, 0.26f), NightSide = Ui.Rgb(0x0e0f18);

        // ui-style.md 7: the full-moon banner holds the gauge at maximum while the model has already reset.
        void Moon(VisualElement hud, Battle b, MoonMark mark, int played, bool full)
        {
            moonBody = null;
            smoke.Clear();
            if (moonRest >= 0.5f && tip != null) tip.style.display = DisplayStyle.None;
            moonRest = 0f;
            if (!b.Stage.HasBoss || b.Phase == Phase.Deploy && !b.Reinforcing) return;
            moonHot = mark != null;

            // The gauge runs past the top edge on purpose (UiAudit .bleed).
            moonBox = E(hud, "moon bleed");
            moonGlow = E(moonBox, "moon-glow bleed");
            if (glowTex == null) glowTex = FadeTexture(128, (u, v) => Mathf.Pow(Mathf.Clamp01(1f - Far(u, v)), 0.75f));
            moonGlow.style.backgroundImage = new StyleBackground(glowTex);
            var layer = E(moonBox, "moon-smoke");
            for (var i = 0; i < puffTex.Length; i++)
                if (puffTex[i] == null) puffTex[i] = Puff(3.1f + i * 4.6f);
            for (var i = 0; i < Puffs; i++)
            {
                var p = E(layer, "moon-puff bleed");
                p.style.backgroundImage = new StyleBackground(puffTex[i % puffTex.Length]);
                p.style.opacity = 0f;
                smoke.Add(p);
            }
            moonBody = E(moonBox, "moon-body");
            moonImg = E(moonBody, "moon-disk");
            // Unity may unload the texture while its managed wrapper survives a scene change.
            if (moonFace == null)
            {
                moonFace = new Texture2D(MoonN, MoonN, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
                faceF = -1f;
            }
            moonImg.style.backgroundImage = new StyleBackground(moonFace);
            lastTick = Time.unscaledTime;
            var label = E(hud, "moon-label on-world");
            // docs/systems/full-moon.md 17.
            moonDemand = b.Demand;
            if (moonDemand > 0)
            {
                var row = E(label, "moon-demand");
                Pic(row, Kit.Icon.Fang).AddToClassList("fang");
                for (var i = 0; i < moonDemand; i++) Pic(row, Kit.Icon.Pop);
                main.Change(row, "demand", moonDemand, Fx.Kick);
            }
            if (moonHot && !mark.Target.HasValue && !mark.VampireLabel.IsEmpty) L(label, Loc.Text(mark.VampireLabel), "moon-state");
            ShowMoonValue(full ? Rules.MoonMax : played);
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
            moonOn = moon;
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
            if (!Mathf.Approximately(f, faceF))
            {
                PaintMoon(faceF = f);
                moonImg.MarkDirtyRepaint();
            }

            red = moonTo == 1f ? 1f : Mathf.MoveTowards(red, 0f, dt / 0.6f);
            var r = Mathf.SmoothStep(0f, 1f, red);
            moonImg.style.unityBackgroundImageTintColor = Color.Lerp(MoonPale, Fx.Bright(MoonCopper, 0.85f + 0.15f * Fx.PulseK(2.4f)), r);

            // A fill lands with a short swell of light and a 5% pop.
            var k = now - popT0;
            var pop = k < 0f ? 0f : k < 0.3f ? k / 0.3f : Mathf.Exp(-(k - 0.3f) * 3f);
            moonBody.style.scale = new Scale(Vector3.one * (1f + 0.05f * pop * Mathf.Clamp01(1.4f - k)));
            var pale = Ui.Alpha(Ui.Sun, 0.27f * Mathf.Clamp01(f * Rules.MoonMax) + 0.45f * pop);
            var blood = new Color(1f, 0.16f, 0.12f, moonHot ? 0.3f + 0.32f * (Fx.PulseK() - 0.9f) / 0.2f : 0.46f);
            var bloodShare = Mathf.Max(r, moonHot ? 0.8f : 0f);
            moonGlow.style.unityBackgroundImageTintColor = Color.Lerp(pale, blood, bloodShare);
            moonGlow.style.scale = new Scale(Vector3.one * (1f + 0.12f * r + 0.08f * pop));

            for (var i = 0; i < smoke.Count; i++) Puff(smoke[i], i, now, r);
        }

        // battle-hud.md 3-1: the gauge lies over the board's top cells, so it lets clicks through and steps back from units and the pointer.
        void MoonSee(bool behind)
        {
            if (moonBody == null) return;
            var over = Pointer(moonBox.panel) is Vector2 p && moonBox.worldBound.Contains(p) && moonBox.panel.Pick(p) == null;
            moonSeen = Mathf.MoveTowards(moonSeen, behind || over ? 0.35f : 1f, Time.unscaledDeltaTime * 0.65f / 0.15f);
            moonBox.style.opacity = moonSeen;
            var rested = moonRest;
            moonRest = over ? moonRest + Time.unscaledDeltaTime : 0f;
            if (tip == null || rested >= 0.5f == moonRest >= 0.5f) return;
            if (over) ShowTip(moonBox, Loc.T("battle.moon") + " " + moonOn + "/" + Rules.MoonMax + (moonDemand > 0 ? "\n" + Loc.T("moon.demand", moonDemand) + "\n" + Loc.T("moon.demand.desc") : ""), tip, true);
            else tip.style.display = DisplayStyle.None;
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

        const int MoonN = 224;
        static Texture2D moonFace;
        static float faceF = -1f;
        static Color32[] litPx, nightPx, facePx;

        // The moon picture as pixels, read back through a render texture because the imported one is not CPU-readable.
        static Color32[] MoonPixels(int n)
        {
            if (moonTex == null) moonTex = Resources.Load<Texture2D>("Textures/Moon");
            var rt = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(moonTex, rt);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var read = new Texture2D(n, n, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, n, n), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels32();
            BoardView.Kill(read);
            return px;
        }

        // The whole moon in one picture, per pixel: on each row the terminator sits at x = (1 - 2f) * half-width,
        // a half ellipse running r -> 0 -> -r as f goes 0 -> 0.5 -> 1. A fixed soft band also melts the horns at the poles,
        // where a drawn path left hairline slivers (#196). A night side laid over a lit moon let it shine through when the gauge steps back.
        static void PaintMoon(float f)
        {
            if (litPx == null)
            {
                litPx = MoonPixels(MoonN);
                // Not quite black, so earthshine shows.
                nightPx = litPx.Select(c =>
                {
                    Color lit = c;
                    var night = Color.Lerp(NightSide.linear, lit.linear, 0.01f).gamma;
                    night.a = lit.a;
                    return (Color32)night;
                }).ToArray();
                facePx = new Color32[MoonN * MoonN];
            }
            var soft = 0.07f * Mathf.Clamp01(Mathf.Min(f, 1f - f) * 6f);
            for (var py = 0; py < MoonN; py++)
            {
                var y = (py + 0.5f) / MoonN * 2f - 1f;
                var edge = f <= 0f ? 2f : f >= 1f ? -2f : Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)) * (1f - 2f * f);
                for (var px = 0; px < MoonN; px++)
                {
                    var i = py * MoonN + px;
                    var x = (px + 0.5f) / MoonN * 2f - 1f;
                    facePx[i] = x >= edge + soft ? litPx[i] : x <= edge - soft ? nightPx[i]
                        : Color32.Lerp(nightPx[i], litPx[i], Mathf.SmoothStep(0f, 1f, (x - edge + soft) / (2f * soft)));
                }
            }
            moonFace.SetPixels32(facePx);
            moonFace.Apply(true);
        }

        static Texture2D turnGlowTex;
        static readonly Texture2D[] faces = new Texture2D[4];

        // battle-hud.md 3-6: the end-turn moon painted once per face, dim or lit, and red when the vampire marks or bites next enemy phase.
        internal static Texture2D Face(bool lit, bool hot)
        {
            var kind = (lit ? 1 : 0) + (hot ? 2 : 0);
            if (faces[kind] != null) return faces[kind];
            const int n = 256;
            var px = MoonPixels(n);
            for (var i = 0; i < px.Length; i++)
            {
                Color c = px[i];
                var a = c.a;
                var r = Vector2.Distance(new Vector2(i % n + 0.5f, i / n + 0.5f), Vector2.one * n / 2f) / (n / 2f);
                var core = 1f - Mathf.InverseLerp(0.45f, 0.96f, r);
                if (lit && hot) c *= Color.Lerp(MoonCopper, new Color(1f, 0.57f, 0.45f), 0.5f * core);
                else if (lit) c = Color.Lerp(c, new Color(0.95f, 0.91f, 0.78f), 0.75f * core);
                else
                {
                    var grey = c.r * 0.213f + c.g * 0.715f + c.b * 0.072f;
                    c = Color.Lerp(new Color(grey, grey, grey), c, 0.12f) * 0.56f;
                    c = hot ? Color.Lerp(c, Ui.MoonBlood, 0.5f) : Color.Lerp(c, Ui.Rgb(0x426296), 0.26f);
                    c = Color.Lerp(c, Ui.Rgb(0x0c0d14), 0.46f * core);
                }
                c.a = a;
                px[i] = c;
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, true);
            return faces[kind] = t;
        }

        // battle-hud.md 3-6: the moon in the corner ends the turn. One step of its ring is one ally still to act.
        void EndTurn(VisualElement hud, Battle b, HudState st, BattleActions a)
        {
            var label = BattleScreen.PrimaryLabel(b, st.EnemyPlaying, out var enabled, st.Speed);
            var turn = b.Phase == Phase.Player && !st.EnemyPlaying;
            var hot = turn && b.Stage.HasBoss && b.MoonNext();
            var left = b.AlliesToAct;
            turnFull = turn ? left == 0 : enabled;
            turnBtn = E(hud, hot ? "end-turn hot" : "end-turn", true);
            main.In(turnBtn, "end turn", Fx.Grow(0.7f), 0.24f, 0.15f);
            turnGlow = E(turnBtn, "turn-glow bleed");
            if (turnGlowTex == null) turnGlowTex = FadeTexture(128, (u, v) => Mathf.Pow(0.5f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(29f, 137f, Far(u, v) * 137f))), 0.75f));
            turnGlow.style.backgroundImage = new StyleBackground(turnGlowTex);
            turnGlow.style.unityBackgroundImageTintColor = hot ? new Color(1f, 0.16f, 0.12f) : Ui.Sun;
            E(turnBtn, "turn-moon").style.backgroundImage = new StyleBackground(Face(false, hot));
            turnLit = E(turnBtn, "turn-moon");
            turnLit.style.backgroundImage = new StyleBackground(Face(true, hot));
            if (turn)
            {
                var all = Mathf.Max(1, b.Allies.Count());
                var ring = new SegmentRing
                {
                    Radius = 81f, Gap = Mathf.Min(12f, 150f / all), Count = all, On = left,
                    Lit = hot ? MoonCopper : Ui.Rgb(0xa9c4d8), Off = hot ? Ui.Alpha(MoonCopper, 0.15f) : Ui.Alpha(Ui.Bone, 0.09f),
                };
                turnBtn.Add(ring);
                main.From(ring, "acting", left, 0.3f, ring.Turn);
            }
            var done = turn && left == 0;
            main.Change(E(turnBtn, "ripple"), "all acted", done, done ? Fx.Ripple : null, 0.6f);
            L(turnBtn, label.Replace(" ×", "\n×"), turn ? "turn-name display" : enabled ? "turn-name display result" : "turn-name display busy");
            if (turn) main.Change(L(turnBtn, left > 0 ? Loc.T("hud.alliesLeft", left) : Loc.T("hud.allActed"), "turn-left semi"), "left", left, Fx.Press);
            if (enabled) L(turnBtn, "Space", "turn-key key-box");
            Click(turnBtn, a.Primary, enabled);
            TurnTick();
        }

        void TurnTick()
        {
            if (turnBtn == null) return;
            turnK = Mathf.MoveTowards(turnK, turnFull ? 1f : 0f, Time.unscaledDeltaTime / 0.3f);
            turnLit.style.opacity = turnGlow.style.opacity = turnK;
            turnBtn.EnableInClassList("full", turnK > 0.5f);
        }

        // battle-hud.md 6-3 (#154): rules, restart and leave sit in the menu's window.
        void Corner(VisualElement hud, HudState st, BattleActions a)
        {
            var row = E(hud, "corner");
            main.In(row, "corner", Fx.Slide(0f, 24f), 0.2f, 0.1f);
            Tag(row, Loc.T("battle.menu"), a.OpenMenu);
            var alt = E(row, st.EnemyPlaying ? "tag alt disabled" : st.Alt ? "tag alt on" : "tag alt", true);
            L(alt, "Alt", "key-box");
            L(alt, Loc.T("hud.altRange"));
            Tip(alt, Loc.T("hud.altTip"), 300);
        }

        static void Tag(VisualElement row, string text, Action click)
        {
            var t = E(row, "tag", true);
            L(t, text);
            Click(t, click);
        }

        static bool Intro(Battle b, bool demo) => !demo && b.Stage.Id == Guide.Intro;

        internal static string LeaveText(Battle b, bool demo) => Loc.T(demo ? "camp.menu" : Intro(b, demo) ? "battle.skipIntro" : "camp.toMap");

        // battle-hud.md 6-6: title, question, warning (or null) and the seal's verb for each ask.
        static (string Title, string Ask, string Warn, string Ok) AskText(Battle b, HudState st)
        {
            var row = st.Slots != null && st.AskSlot >= 0 && st.AskSlot < st.Slots.Rows.Length ? st.Slots.Rows[st.AskSlot] : null;
            return st.Asking switch
            {
                Ask.Restart => (Loc.T("battle.restart"), Loc.T("battle.restartConfirm"), Loc.T("battle.restartWarn"), Loc.T("battle.restartOk")),
                Ask.Redeploy => (Loc.T("over.redeploy"), Loc.T("battle.redeployConfirm"), Loc.T("battle.redeployWarn"), Loc.T("battle.redeployOk")),
                Ask.Leave when Intro(b, st.Demo) => (LeaveText(b, st.Demo), Loc.T("battle.skipIntroConfirm"), null, Loc.T("battle.skipIntroOk")),
                Ask.Leave => (LeaveText(b, st.Demo), Loc.T("battle.leaveConfirm"), Loc.T("battle.leaveWarn"), Loc.T("battle.leaveOk")),
                Ask.Overwrite => (Loc.T("save.save"), Loc.T("save.overwriteConfirm", st.AskSlot),
                    Loc.T("save.overwriteWarn", row == null ? "" : row.Stage + " · " + row.Step + " · " + row.Time), Loc.T("save.overwriteOk")),
                Ask.EndTurn => (Loc.T("battle.endTurn"), Loc.T("battle.movesLeftConfirm", b.MovesLeft), null, Loc.T("battle.endTurn")),
                _ => (Loc.T("save.load"), Loc.T("save.loadConfirm"), Loc.T("battle.leaveWarn"), Loc.T("save.loadOk")),
            };
        }

        // ui-style.md 5-3: the menu's list, one window beside it, the confirm paper over both, or a rule card. In 1080p px whatever the HUD size.
        void Windows(VisualElement root, Battle b, HudState st, BattleActions a)
        {
            windows.Next();
            var layer = Steady(root);
            if (st.Card != null) CardPaper(layer, st, a);
            // battle-hud.md 6-6: asked from the board, not from the menu, so it comes alone and small.
            if (st.Asking == Ask.EndTurn) AskPaper(layer, art, "EndTurn", windows, AskText(b, st), a.CancelAsk, a.ConfirmAsk).AddToClassList("small");
            else if (st.Rows != null) List(layer, b, st, a);
            windows.End(layer);
        }

        // battle-hud.md 6-3 2.
        void List(VisualElement layer, Battle b, HudState st, BattleActions a)
        {
            var saves = st.Slots != null && st.Slots.Open;
            Veil(layer, st.RulesOpen || st.SettingsOpen || saves ? 0.5f : 0.34f, windows, a.CloseWindow);
            var shade = E(layer, "list-shade");
            MenuToolkit.Shade(shade);
            windows.In(shade, "shade", Fx.Slide(-60f), 0.2f);
            windows.Out(shade, "shade", Fx.Fade);
            var list = E(layer, "battle-list");
            list.name = "List";
            windows.Out(list, "list", Fx.Slide(-24f));
            if (!st.Demo && Array.IndexOf(Campaign.Stages, b.Stage) >= 0) L(list, Loc.Text(b.Stage.Label), "list-chapter semi");
            var title = L(list, Loc.Text(b.Stage.Title), "list-title display");
            Lines(list.Children(), "list", windows, 0f, 0.03f, -24f);
            MenuToolkit.Rows(E(list, "list-rows"), st.Rows, st.Pick, windows, 0.06f, 0.03f, a.PressRow, tip);
            UseFonts(list);
            FitWidth(title, 68f, 44f, 880f);

            if (st.RulesOpen) RulesPage(layer, a);
            if (st.SettingsOpen) SettingsToolkit.Build(layer, tip, windows, a.CloseWindow, a.SettingsChanged);
            if (saves) SaveWindowView.Build(layer, tip, windows, st.Slots, a.PressSlot, a.CloseWindow);
            if (st.Asking != Ask.None) AskPaper(layer, art, st.Asking.ToString(), windows, AskText(b, st), a.CancelAsk, a.ConfirmAsk);
        }

        // battle-hud.md 6-1.
        void RulesPage(VisualElement layer, BattleActions a)
        {
            var page = Window(layer, "mat-page rules", "Rules", windows, a.CloseWindow);
            L(page, Loc.T("battle.rules"), "rules-title hand").style.fontSize = 84f * HandScale;
            var view = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            view.AddToClassList("rules-view");
            page.Add(view);
            var left = E(view, "rules-col");
            var right = E(view, "rules-col");
            foreach (var (id, terms) in BattleScreen.RuleGroups)
            {
                var col = id == "moon" ? left : right;
                var group = E(col, col.childCount == 0 ? null : "rules-next");
                var head = E(group, "rules-head");
                L(head, Loc.T("rules.group." + id), "hand").style.fontSize = 48f * HandScale;
                var line = E(head, "rules-line");
                line.generateVisualContent += Scrawl;
                windows.In(line, "rules " + id, Fx.Spread, 0.16f, 0.1f);
                foreach (var t in terms)
                {
                    var row = E(group, "rules-term");
                    row.name = "Term " + t.Id;
                    Pic(row, t.Icon, t.Color);
                    var text = E(row, "rules-text");
                    L(text, t.Name, "rules-name extra");
                    L(text, t.Desc, "rules-desc");
                }
            }
            foreach (var col in new[] { left, right }) Lines(col.Query(className: "rules-term").ToList(), "rules " + view.IndexOf(col), windows);
            UseFonts(page.parent);
        }

        // rule-cards.md 3, 4: a click anywhere goes on, so the button only says what comes.
        void CardPaper(VisualElement layer, HudState st, BattleActions a)
        {
            var c = st.Card;
            Veil(layer, st.CardAside ? 0.3f : 0.62f, windows, a.NextCard, "card veil");
            var paper = Mat(layer, st.CardAside ? "mat-page rule-card aside" : "mat-page rule-card", true);
            paper.name = "Card " + c.Name;
            windows.In(paper, paper.name, Fx.Paper(60f, 0f, 5f, 0.4f), 0.24f);
            windows.Out(paper, paper.name, Fx.Slide(-60f));
            paper.RegisterCallback<ClickEvent>(_ => a.NextCard());
            var look = c.Icon == Kit.Icon.Moon || art.Ui(c.Icon) != null ? c.Icon : art.Icon(c.Icon);
            var icon = Pic(paper, string.IsNullOrEmpty(look) ? Kit.Icon.Skulls : look, c.Color);
            icon.AddToClassList("card-icon");
            windows.In(icon, paper.name + " icon", Fx.Pop, 0.16f, 0.12f);
            var name = L(paper, c.Name, "card-name hand");
            L(paper, c.Line, "card-line semi");
            var dots = E(paper, "card-dots");
            if (st.CardCount > 1)
                for (var i = 0; i < st.CardCount; i++) E(dots, i == st.CardAt ? "card-dot on" : "card-dot");
            var next = E(paper, "btn-inkfill card-next", true);
            L(next, Loc.T(st.CardAt + 1 < st.CardCount ? "card.next" : "hud.close"));
            Click(next, null);
            UseFonts(paper);
            FitWidth(name, 92f * HandScale, 56f * HandScale, 600f);
        }

        // ---------- on the board: goal, log, foes (battle-hud.md 2, 3) ----------

        // battle-hud.md 3-9: what the battle is about and how it stands.
        void Goal(VisualElement hud, Battle b, HudState st, BattleActions a)
        {
            var stg = b.Stage;
            var fighting = !st.Deploying(b);
            var col = E(hud, "goal-col on-world");
            var chapter = !st.Demo && Array.IndexOf(Campaign.Stages, stg) >= 0;
            L(col, (chapter ? Loc.Text(stg.Label) + " · " : "") + Loc.Text(stg.Title), "goal-stage");
            var goal = L(col, Loc.Text(stg.Objective), "goal-text");
            goal.pickingMode = PickingMode.Position;
            Click(goal, a.LookAtGoal);

            var bonus = stg.Bonus;
            var text = Loc.Text(bonus.Text);
            var row = E(col, told.Missed ? "goal-bonus lost" : "goal-bonus");
            main.Change(Pic(row, Kit.Icon.Star, told.Missed ? Ui.Dim : Ui.Candle), "missed", told.Missed, Fx.Kick);
            L(row, told.Missed ? "<s>" + text + "</s>" : text);
            // This turn counts, as in the turns left to hold.
            if (fighting && !told.Missed && bonus.Type == BonusType.Turns)
                main.Change(L(row, "· " + Loc.T("battle.turnsLeft", bonus.Value - told.Turn + 1), "goal-left"), "bonus turns", told.Turn, Fx.Press);

            if (fighting)
            {
                var stats = E(col, "goal-stats");
                main.Change(L(stats, Loc.T("hud.turn", told.Turn), "semi"), "turn", told.Turn, Fx.Kick);
                void Count(string icon, Color tint, string name, string n)
                {
                    var c = E(stats, "goal-stat");
                    Pic(c, icon, tint);
                    L(c, name, "semi");
                    main.Change(L(c, n, "goal-n semi"), "count " + name, n, Fx.Kick);
                }
                Count(Kit.Icon.Pop, Ui.Steel, Loc.T("battle.allies"), told.Allies.ToString());
                Count(Kit.Icon.Skulls, Ui.Blood, Loc.T("battle.enemies"), told.Minions.ToString());
                Count(Kit.Icon.Fang, Ui.Spawn, Loc.T("unit.card.spawn"), told.Spawns + (told.Bodies > 0 ? " +" + told.Bodies : ""));
                if (stg.Silver > 0 || stg.Reinforcements.Any(r => r.Silver > 0)) Count(Kit.Icon.Silver, Ui.Candle, Loc.T("battle.silver"), told.Silver.ToString());
                if (stg.Goal == Core.Goal.Defense)
                {
                    var c = E(stats, "goal-stat");
                    Pic(c, Kit.Icon.Flag, Ui.Candle);
                    main.Change(L(c, Loc.T("battle.turnsLeft", stg.Hold - told.Turn + 1), "semi"), "hold turns", told.Turn, Fx.Press);
                }
            }
            Lines(col.Children(), "goal", main, 0f, 0.04f, -24f);
            if (st.Line != null) HowtoLine(col, st, a);
        }

        // docs/ui/tutorial.md 4: the closed window's one line; a click opens that window again.
        void HowtoLine(VisualElement parent, HudState st, BattleActions a)
        {
            var line = E(parent, "howto-line card row", true);
            line.name = "Line " + st.Line.Id;
            main.In(line, "line", Fx.Slide(-24f), 0.2f, 0f, st.Line.Id);
            E(line, "howto-replay");
            Rich(line, HowtoWindow.Text(st.Line, "now"), "howto-now card");
            Click(line, a.ReopenHowto);
            Tip(line, Loc.T("howto.again"), 500);
        }

        static readonly Dictionary<string, (string icon, Color color)> LogIcon = new Dictionary<string, (string, Color)>
        {
            ["k"] = (Kit.Icon.Dead, Ui.Blood), ["s"] = (Kit.Icon.Fang, Ui.Spawn), ["h"] = (Kit.Icon.Target, Ui.MoonBlood),
        };

        // battle-hud.md 3-5: the newest line; a click unfolds the rest under it.
        void Log(VisualElement hud, HudState st, BattleActions a)
        {
            var head = E(hud, "log on-world", true);
            // The lines that part the turns say nothing the turn count does not.
            var news = told.Log.Where(l => l.Style != "t").ToList();
            foreach (var l in news.Concat(told.Log).Take(1)) main.In(L(head, Loc.Text(l.Text), "log-last"), "log", Fx.Slide(20f), 0.2f, 0f, news.Count);
            Pic(head, Kit.Icon.Rules, Ui.Bone);
            Click(head, a.ToggleLog);
            Tip(head, Loc.T("battle.log"), 300);
            if (!st.LogOpen) return;
            var view = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            view.AddToClassList("log-lines");
            var card = Mat(hud, "mat-black log-card", true);
            card.Add(view);
            main.In(card, "log card", Fx.Unroll, 0.18f);
            main.Out(card, "log card", Fx.Fade);
            foreach (var l in told.Log)
            {
                var row = E(view, "log-line");
                if (LogIcon.TryGetValue(l.Style, out var ic)) Pic(row, ic.icon, ic.color);
                L(row, Loc.Text(l.Text), "log-text", l.Style == "t" ? Ui.Muted : Ui.Bone);
            }
        }

        // ---------- deploy (battle-hud.md 2) ----------

        void Deploy(VisualElement root, VisualElement hud, BattleSession s, HudState st, BattleActions a)
        {
            var b = s.Battle;
            Foes(hud, b);

            var low = Steady(root);
            main.Out(low, "low", Fx.Slide(0f, 160f), 0.15f);
            var pop = b.Used(t => t.Pop);
            var sil = b.Used(t => t.Silver);
            var board = Mat(low, "mat-plank roster", true);
            main.In(board, "roster", Fx.Wood(0f, 60f), 0.2f);
            E(board, "crack").generateVisualContent += Crack;
            var row = E(board, "roster-cards");
            var full = pop >= b.PopCap;
            for (var i = 0; i < b.Kinds.Length; i++)
            {
                var k = b.Kinds[i];
                var t = GameData.Type(k);
                var placed = b.Allies.Count(u => u.Type == k && (!b.Reinforcing || b.IsNewcomer(u)));
                var room = pop + t.Pop <= b.PopCap && sil + t.Silver <= b.SilverCap;
                var on = s.DeployType == k;
                var card = Mat(row, on ? "mat-card unit-card on" : "mat-slot unit-card" + (!room && placed == 0 ? " out" : ""), true);
                card.name = "Roster " + k;
                main.In(card, card.name, Fx.Pop, 0.16f, 0.08f + 0.015f * i);
                main.Change(card, "picked " + k, on, on ? Fx.Rise : Fx.Sink, 0.16f);
                Pic(card, art.Icon(k));
                L(card, Loc.Text(t.Name), "unit-card-name semi");
                var cost = E(card, "unit-card-cost");
                Pic(cost, Kit.Icon.Pop);
                L(cost, t.Pop.ToString(), !full && pop + t.Pop > b.PopCap ? "short" : null);
                if (t.Silver > 0)
                {
                    Pic(cost, Kit.Icon.Silver);
                    L(cost, t.Silver.ToString(), !full && sil + t.Silver > b.SilverCap ? "short" : null);
                }
                if (placed > 0) main.In(L(card, "×" + placed, "unit-card-placed"), "placed " + k, Fx.Kick, 0.2f, 0f, placed);
                Click(card, () => a.Pick?.Invoke(k));
                card.RegisterCallback<PointerDownEvent>(e => { if (e.button == 1) a.RecallKind?.Invoke(k); });
                card.RegisterCallback<PointerEnterEvent>(_ => { HoverKind = k; KindPaper(Battle.Preview(k, st.Upgrades), () => acts?.DetailKind?.Invoke(k)); });
                card.RegisterCallback<PointerLeaveEvent>(_ => { if (HoverKind != k) return; HoverKind = null; KindPaper(); });
                if (i < 9) Tip(card, Loc.Text(t.Name) + " (" + (i + 1) + ")", 500);
            }

            // DeployHover fills it.
            kindPaper = Mat(low, "mat-night kind-paper", true);
            main.In(kindPaper, "kind", Fx.Paper(-60f, 0f, -2f, -0.5f), 0.2f, 0.12f);
            kindShown = null;
            var picked = s.DeployType;
            kindPicked = (Battle.Preview(picked, st.Upgrades), () => acts?.DetailKind?.Invoke(picked));

            var line = E(low, "deploy-row");
            main.In(line, "deploy row", Fx.Slide(0f, 24f), 0.2f, 0.16f);
            var hint = BattleScreen.Hint(s, st.EnemyPlaying);
            main.In(L(E(line, "deploy-hint"), hint, "hint"), "hint", Fx.Slide(0f, 8f), 0.15f, 0f, hint);
            Tag(line, Loc.T("battle.recallAll"), a.Clear);
            if (!b.Reinforcing) Tag(line, Loc.T("battle.sample"), a.Sample);
            Tag(line, Loc.T("battle.menu"), a.OpenMenu);

            var res = E(low, b.SilverCap > 0 ? "res two on-world" : "res on-world");
            void Used(string icon, int used, int cap, string name)
            {
                var v = E(res, "res-value", true);
                Pic(v, icon, Ui.Sun);
                main.In(v, "res " + icon, Fx.Pop, 0.16f, 0.2f);
                main.Change(L(v, (cap - used).ToString()), "used " + icon, used, Fx.Kick);
                Tip(v, name + " " + used + "/" + cap, 300);
            }
            if (b.SilverCap > 0) Used(Kit.Icon.Silver, sil, b.SilverCap, Loc.T("battle.silver"));
            Used(Kit.Icon.Pop, pop, b.PopCap, Loc.T("battle.pop"));

            BattleScreen.PrimaryLabel(b, false, out var ready);
            seal = E(low, "seal start", true);
            main.In(seal, "seal", Fx.Stamp, 0.14f, 0.3f);
            main.Change(seal, "ready", ready, ready ? Fx.Stamp : null, 0.14f);
            E(seal, "pic");
            L(seal, "", "display");
            L(seal, "", "display");
            Click(seal, a.Primary, ready);
            // Over the numbers it is about, which a tip right above the seal would cover.
            if (!ready) ToolkitKit.Tip(seal, Loc.T("hud.needAlly"), tip, 0, at: res);
        }

        VisualElement seal, kindPaper;
        (Unit unit, Action more) kindPicked;
        Unit kindShown;

        // battle-hud.md 2-2: the picked kind's numbers, or those of the card or placed ally under the pointer. Refilled in place, so the card under the pointer is not rebuilt.
        void KindPaper(Unit u = null, Action more = null)
        {
            if (u == null) (u, more) = kindPicked;
            if (u == kindShown) return;
            kindShown = u;
            while (kindPaper.childCount > 1) kindPaper.RemoveAt(1);
            var top = E(kindPaper, "kind-top");
            L(top, Loc.Text(u.Name), "paper-name");
            More(top, more, Loc.T("detail.more"));
            var stats = E(kindPaper, "kind-stats");
            Stat(stats, "hp", u.MaxHp.ToString(), "unit.card.hp");
            Stat(stats, "atk", u.Atk.ToString(), "unit.card.atk");
            Stat(stats, "def", u.Def.ToString(), "unit.card.def");
            Stat(stats, "mov", u.Mov.ToString(), "unit.card.mov");
            Stat(stats, "rng", u.Rng.ToString(), "unit.card.rng");
            main.In(top, "kind top", Fx.Slide(-14f), 0.15f, 0f, u.Type);
            main.In(stats, "kind stats", Fx.Slide(-14f), 0.15f, 0.03f, u.Type);
            if (kindPaper.panel != null) UseFonts(kindPaper);
        }

        // battle-hud.md 2-5: everyone who comes, reinforcements too, and under it when those do.
        void Foes(VisualElement hud, Battle b)
        {
            var col = E(hud, "foes on-world");
            L(col, Loc.T("battle.foes"), "foes-head");
            var list = E(col, "foes-list", true);
            ToolkitKit.Tip(list, Loc.Text(b.Stage.Brief), tip, below: true, at: col);
            foreach (var (kind, count) in b.Stage.Foes)
            {
                var boss = kind == EnemyType.Vampire;
                var look = art.Icon(kind);
                var row = E(list, "foes-row");
                L(row, Loc.Text(boss ? b.Stage.BossName : GameData.Minion(kind).Name) + " ×" + count, "semi");
                Pic(row, boss ? Kit.Icon.Boss : string.IsNullOrEmpty(look) ? Kit.Icon.Skulls : look);
            }
            WaveLine(col, b);
            Lines(new[] { col[0] }.Concat(list.Children()).Concat(col.Children().Skip(2)), "foe", main, 0.05f, 0.03f, 24f);
        }

        // battle-hud.md 2-4: one entry per wave still to come, soonest first; pointing at it lights its cells.
        void WaveLine(VisualElement parent, Battle b)
        {
            var waves = BattleScreen.Waves(b);
            if (waves.Count == 0) return;
            var line = E(parent, "waves");
            L(line, Loc.T("battle.waves"), "waves-word");
            foreach (var w in waves)
            {
                var item = E(line, "waves-item", true);
                item.name = "Wave " + w.Key;
                if (w.When == WaveWhen.Reach) Pic(item, Kit.Icon.Star, Ui.Candle);
                else if (w.When == WaveWhen.Called) Pic(item, Kit.Icon.Up, Ui.Steel);
                else if (w.When == WaveWhen.Kills)
                {
                    Pic(item, Kit.Icon.Skulls, Ui.Candle);
                    L(item, w.Done + "/" + w.Need);
                }
                else if (w.When == WaveWhen.Shut) Pic(item, Kit.Icon.Lock, Ui.Muted);
                else L(item, Loc.T(w.Every > 0 ? "battle.waveFrom" : "save.turn", b.Turn + w.Left - 1));
                L(item, "×" + w.Who.Count);
                // Inside the item, or a line that wraps would start with it.
                if (w != waves[waves.Count - 1]) L(item, "·");
                ToolkitKit.Tip(item, BattleScreen.WaveTip(w), tip, 200, below: true, at: line);
                var key = w.Key;
                item.RegisterCallback<PointerEnterEvent>(_ => LightWave(key, true));
                item.RegisterCallback<PointerLeaveEvent>(_ => LightWave(key, false));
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
                    : Icon(e, ws[1].When == WaveWhen.Reach ? Kit.Icon.Star : ws[1].When == WaveWhen.Called ? Kit.Icon.Up : ws[1].When == WaveWhen.Shut ? Kit.Icon.Lock : Kit.Icon.Skulls, ws[1].When == WaveWhen.Called ? Ui.Steel : Ui.Candle, "icon wave-next-icon");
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
            var called = w.When == WaveWhen.Called;
            var cond = w.When == WaveWhen.Reach || w.When == WaveWhen.Kills || called;
            var e = E(layer, "wave" + (ally ? " ally" : cond ? " cond" : "") + (soon ? " soon" : "") + (hot ? " hot" : ""));
            e.style.display = DisplayStyle.None;
            var shut = w.When == WaveWhen.Shut;
            if (shut) icon = Kit.Icon.Lock;
            var tint = shut ? Ui.Muted : soon ? Ui.Bone : ally ? Ui.Steel : cond ? Ui.Candle : Ui.Blood;
            // A cell that only waits on a marked hex shows the star alone, the same picture as the trigger cells (8-7 3).
            if (w.When != WaveWhen.Reach || icon != Kit.Icon.Skulls) Icon(e, icon, tint, "icon wave-icon");
            var number = w.When == WaveWhen.Kills ? w.Done + "/" + w.Need : w.Left.ToString();
            if (w.When == WaveWhen.Reach) Icon(e, Kit.Icon.Star, Ui.Candle, "icon wave-star");
            else if (called) Icon(e, Kit.Icon.Up, Ui.Steel, "icon wave-star");
            else if (!shut && (w.When == WaveWhen.Kills || !ally || !soon)) hover.Change(L(e, number, w.When == WaveWhen.Kills ? "wave-num frac" : "wave-num"), "wave " + at.Col + "," + at.Row, number, Fx.Kick);
            hover.Change(e, "hot " + at.Col + "," + at.Row, hot, hot ? (x, k) => x.style.scale = new Scale(Vector3.one * Mathf.Lerp(1f, 1.12f, k)) : (Pose)null, 0.1f);
            if (w.Every > 0) Icon(e, Kit.Icon.Loop, Ui.Bone, "icon wave-loop");
            for (var i = 1; i < e.childCount; i++) e[i].style.marginLeft = 8f;
            if (soon && !ally) e.schedule.Execute(() => e.style.backgroundColor = Fx.Bright(Ui.Blood, Fx.PulseK())).Every(16);
            tiles.Add((e, at));
            if (!waveMarks.TryGetValue(w.Key, out var marks)) waveMarks[w.Key] = marks = new List<VisualElement>();
            marks.Add(e);
            return e;
        }

        void DeployHover(VisualElement root, BattleSession s, HudState st)
        {
            var b = s.Battle;
            foreach (var enemy in b.Enemies) Head(headLayer, b, enemy, st, false, 0, 0, false);
            if (st.Covered) return;
            var cell = st.HoverCorpse != null || st.HoverTile != null || st.HoverArrival != null || st.HoverReinforce != null;
            var u = st.Hover ?? (!cell && s.InspectUnit is int id ? b.Find(id) : null);
            if (u != null && u.Side == Side.Ally) KindPaper(u, () => acts?.Detail?.Invoke(u.Id));
            else if (HoverKind == null) KindPaper();
            Cards(root, b, st, u, 0, null);
        }

        // ---------- player / enemy turn (battle-hud.md 3, 4) ----------

        void Fight(VisualElement hud, BattleSession s, HudState st, BattleActions a)
        {
            Log(hud, st, a);
            if (!st.EnemyPlaying) Plank(hud, s.SelectedUnit, BattleScreen.Slots(s, a));
            EndTurn(hud, s.Battle, st, a);
            Corner(hud, st, a);
        }

        // battle-hud.md 3-4: the picked ally's actions on the wooden plank. It slides up with them, and down with the last ones when there are none.
        void Plank(VisualElement hud, Unit who, List<ActionSlot> slots)
        {
            if (slots.Count == 0) return;
            var plank = Mat(hud, "mat-plank plank", true);
            main.In(plank, "plank", Fx.Wood(0f, 160f), 0.15f);
            main.Out(plank, "plank", Fx.Slide(0f, 160f), 0.15f);
            E(plank, "crack").generateVisualContent += Crack;
            var row = E(plank, "plank-slots");
            foreach (var x in slots)
            {
                // The two small tags hang on the cell, not on the slot: its border would shift them.
                var cell = E(row, "slot-cell");
                var slot = Mat(cell, x.On ? "mat-slot slot on" : "mat-slot slot", true);
                slot.name = "Slot " + x.Key;
                var pic = E(slot, "slot-pic");
                SlotPicture(pic, x);
                // The slot's own colour over the picture: fading the picture let the swords through the skull.
                if (!x.Ready) E(pic, "slot-veil");
                L(cell, x.Key.ToString(), "slot-key semi");
                var key = " " + x.Key;
                var after = 0.02f * row.IndexOf(cell);
                main.In(cell, "slot" + key, Fx.Pop, 0.16f, 0.04f + after);
                main.Change(cell, "whose" + key, who?.Id, Fx.Press, 0.16f, after);
                main.Change(slot, "on" + key, x.On, x.On ? Fx.Press : Fx.Cool, x.On ? 0.16f : 0.08f);
                main.Change(pic, "ready" + key, x.Ready, x.Ready ? Fx.Press : null, 0.16f);
                slot.EnableInClassList("counted", x.Count != null);
                if (x.Count != null) main.Change(L(cell, x.Count, x.Count == "0" ? "slot-count empty" : "slot-count"), "left" + key, x.Count, Fx.Kick);
                Tip(slot, x.Label, 200);
                Click(slot, x.Act, x.Ready);
            }
        }

        // battle-hud.md 3-4 2: swords alone strike a foe, swords behind a skull strike an ally.
        static void SlotPicture(VisualElement pic, ActionSlot x)
        {
            var color = x.Color == Ui.Steel ? Ui.Bone : x.Color;
            if (x.Icon == Kit.Icon.Wait) { E(pic, "slot-bar"); return; }
            if (x.Icon != Kit.Icon.Atk && x.Icon != Kit.Icon.Dead) { BarIcon(pic, BarIcons[x.Icon], color, "slot-icon"); return; }
            var swords = E(pic, "slot-swords");
            BarIcon(swords, "atk", Ui.Bone);
            BarIcon(swords, "atk", Ui.Bone, "flip");
            if (x.Icon != Kit.Icon.Dead) return;
            E(swords, "skull-back");
            BarIcon(swords, "skull", color, "skull");
        }

        void FightHover(VisualElement root, BattleSession s, HudState st, BattleActions a)
        {
            var b = s.Battle;
            var sel = s.SelectedUnit;
            if (!st.Covered)
            {
                var low = E(root, "picked-unit");
                var hint = BattleScreen.AimWhy(s, st.Hover) ?? (BattleScreen.ShowsHint(s, st.EnemyPlaying) ? BattleScreen.Hint(s, st.EnemyPlaying) : null);
                if (!string.IsNullOrEmpty(hint)) hover.In(L(low, hint, "hint"), "hint", Fx.Slide(0f, 8f), 0.15f, 0f, hint);
                var ally = st.EnemyPlaying ? null : sel ?? (st.Hover != null && st.Hover.Side == Side.Ally ? st.Hover : null);
                var group = !st.EnemyPlaying && s.Group.Count > 0;
                var paper = group ? Mat(low, "mat-night picked-paper group", true) : ally != null ? UnitPaper(low, b, st, ally) : null;
                if (group) L(paper, Loc.T("hud.group", s.Group.Count), "paper-name");
                if (paper != null)
                {
                    hover.In(paper, "paper", Fx.Paper(0f, 22f, 1.5f, -0.4f), 0.18f);
                    hover.Change(paper, "paper of", group ? -1 : ally.Id, Fx.Nudge(0f, 8f), 0.16f);
                    hover.Out(low, "paper", Fx.Slide(0f, 24f));
                }
            }

            // docs/systems/props.md 7: a worn fence or mound, or the one under the pointer, says what it has left.
            if (!st.EnemyPlaying)
                foreach (var h in b.Board.Cells.Where(h => b.Board.Breakable(h) && (st.HoverTile == h || b.Board.HpAt(h) < Board.Toughness(b.Board.At(h)))))
                    tiles.Add((Word(headLayer, b.Board.HpAt(h) + "/" + Board.Toughness(b.Board.At(h)), "head-stance coffin", Ui.Bone), h));

            var atk = new HashSet<Hex>(s.Overlay().Where(m => m.Mark == Mark.Atk).Select(m => m.Hex));
            var bolt = s.Bolting && b.CanSilver(sel, st.Hover);
            var aimed = bolt || sel != null && st.Hover != null && atk.Contains(st.Hover.Pos);
            var struck = bolt ? st.Hover : aimed ? b.Struck(st.Hover) : null;
            var (blow, tags) = bolt ? b.BoltParts(sel, st.Hover) : aimed ? b.DamageParts(sel, st.Hover, s.Approach(sel, st.Hover) ?? sel.Pos) : default;
            var cut = aimed ? tags.FirstOrDefault(t => NumberTags.Contains(t.Key)) : default;
            var also = aimed ? b.AlsoHit(sel, st.Hover, s.Approach(sel, st.Hover) ?? sel.Pos) : null;
            int Taken(Unit u) => (u == struck ? blow : 0) + (also == null ? 0 : also.Where(x => x.unit == u).Sum(x => x.damage));
            var mending = sel != null && s.Mode == SelectMode.Mend && b.CanMend(sel, st.Hover);
            foreach (var u in b.Units)
            {
                var ready = b.Phase == Phase.Player && !st.EnemyPlaying && !u.Acted &&
                    (u.Role == Role.Ally || u.Role == Role.Escort && !u.Auto && u.MovLeft > 0);
                Head(headLayer, b, u, st, u == sel || s.Group.Contains(u.Id), Taken(u), mending && st.Hover == u ? b.MendAmount(sel, u) : 0, ready, u == struck ? cut : default);
            }
            foreach (var u in new[] { st.Hover, struck }) if (u != null && heads.TryGetValue(u.Id, out var top)) top.Root.BringToFront();
            if (!st.Covered) Cards(root, b, st, st.Hover, st.Hover != null ? Taken(st.Hover) : 0, sel?.Id);
        }

        // docs/systems/boss-gimmicks.md: why the number over the boss is so small; and that it is a silver bolt's (battle-hud.md 3-4 10).
        static readonly HashSet<string> NumberTags = new HashSet<string> { "tag.reeling", "tag.front", "tag.veil", "tag.graves", "tag.bane" };

        // battle-hud.md 3-4 8: the picked, else hovered, ally on the paper over the plank.
        VisualElement UnitPaper(VisualElement low, Battle b, HudState st, Unit o)
        {
            var (warn, tint) = Warning(b, o);
            if (warn != null) hover.In(L(low, warn, "picked-warn semi", OnDark(tint)), "warn", Fx.Slide(0f, 8f), 0.15f, 0f, o.Id + warn);
            var p = Mat(low, "mat-night picked-paper", true);
            p.name = "Unit " + o.Id;
            var who = E(p, "paper-who", true);
            if (o.Type != null && art.Icon(o.Type) is string look) Pic(E(who, "paper-cell"), look);
            L(who, Loc.Text(o.Name), "paper-name");
            if (o.Role == Role.Escort) L(who, Loc.T("unit.card.escort"), "paper-escort semi");
            Tip(who, BattleScreen.Note(o), 500);
            hover.In(who, "paper who", Fx.Slide(-14f), 0.15f, 0f, o.Id);

            var left = st.Hp(o);
            var hp = E(p, left * 3 <= o.MaxHp ? "paper-hp doom" : "paper-hp");
            Stat(hp, "hp", left + "/" + o.MaxHp, "unit.card.hp", "hp" + o.Id);
            HpCells(hp, "" + o.Id, left, o.MaxHp, 0);
            hover.In(hp, "paper hp", Fx.Slide(-14f), 0.15f, 0.02f, o.Id);

            var stats = E(p, "paper-stats");
            hover.In(stats, "paper stats", Fx.Slide(-14f), 0.15f, 0.04f, o.Id);
            Stat(stats, "mov", MovText(o), "unit.card.mov", "mov" + o.Id);
            Stat(stats, "atk", o.Atk.ToString(), "unit.card.atk");
            Stat(stats, "def", o.Def.ToString(), "unit.card.def");
            Stat(stats, "rng", o.Rng.ToString(), "unit.card.rng");
            foreach (var k in BattleScreen.Passives(o))
            {
                var pic = Pic(stats, CampToolkit.IconOf(k));
                pic.AddToClassList("passive");
                Tip(pic, BattleScreen.SkillName(k), 200);
            }
            More(stats, () => acts?.Detail?.Invoke(o.Id));
            return p;
        }

        // The key that opens the detail window (unit-detail.md 2-1), with its word where there is room for it.
        void More(VisualElement row, Action open, string word = null)
        {
            var more = E(row, "more", true);
            if (word != null) L(more, word, "semi");
            L(more, "T", "key-box");
            Click(more, open);
            Tip(more, Loc.T("detail.open"), 300);
        }

        // Without a name it has no tooltip and lets the pointer through, as everything on a black card does.
        void Stat(VisualElement row, string icon, string value, string name = null, string watch = null)
        {
            var cell = E(row, "stat");
            BarIcon(cell, icon);
            var v = L(cell, value);
            if (watch != null) hover.Change(v, watch, value, Fx.Kick);
            if (name != null) Tip(cell, Loc.T(name), 300);
        }

        // One cell per point; the ones an aimed blow would take blink, and the ones just lost or won back flash white (ui-style.md 12-4).
        void HpCells(VisualElement parent, string who, int hp, int max, int lost)
        {
            var bar = E(parent, max > 20 ? "hp-cells tight" : "hp-cells");
            for (var i = 0; i < max; i++)
            {
                var c = E(bar, i < hp ? "hp-cell on" : "hp-cell");
                if (i < hp && i >= hp - lost) blink.Add(c);
            }
            hover.From(bar, "cells " + who, hp, 0.35f, (before, k) =>
            {
                for (var i = Mathf.Min(before, hp); i < Mathf.Min(max, Mathf.Max(before, hp)); i++)
                    (bar[i].childCount > 0 ? bar[i][0] : E(bar[i], "hp-flash")).style.opacity = 1f - k;
            });
        }

        // battle-hud.md 3-4: allies spend their move over the turn, so they show what is left; enemies never move in the player turn.
        static string MovText(Unit o) => o.Side == Side.Ally ? o.MovLeft + "/" + o.Mov : o.Mov.ToString();

        // battle-hud.md 3-4 (#166): the bar's own icons from the #153 mock, UI/Bar/<name>.svg through the .bi-<name> classes in Battle.uss.
        static VisualElement BarIcon(VisualElement parent, string name, Color? tint = null, string classes = "")
        {
            var e = E(parent, "bar-icon bi-" + name + " " + classes);
            if (tint is Color c) e.style.unityBackgroundImageTintColor = c;
            return e;
        }

        static readonly Dictionary<string, string> BarIcons = new Dictionary<string, string>
        {
            [Kit.Icon.Mov] = "mov", [Kit.Icon.Heal] = "heal", [Kit.Icon.Target] = "trap", [Kit.Icon.Trap] = "trap", [Kit.Icon.Lamp] = "lamp", [Kit.Icon.Fang] = "bury", [Kit.Icon.Mound] = "mound",
            [Kit.Icon.Bolt] = "bolt", [Kit.Icon.Bell] = "bell", [Kit.Icon.Chain] = "chain",
        };

        static (string, Color) Warning(Battle b, Unit o)
        {
            if (o.Side == Side.Ally && b.Marks.Contains(o.Id)) return (Loc.T("hud.warn.target"), Ui.Blood);
            if (o.Auto) { var (_, left, blocked) = b.Course(); return (Loc.T(blocked ? "hud.warn.autoBlocked" : "hud.warn.auto", left), blocked ? Ui.Blood : Ui.Steel); }
            if (o.Side == Side.Ally && b.Phase == Phase.Player && b.Watched().Contains(o)) return (Loc.T("hud.warn.gaze"), Ui.Blood);
            if (o.Side == Side.Ally && b.Board.Lit(o.Pos)) return (Loc.T("hud.warn.lit"), Ui.Candle);
            if (o.JustRisen) return (Loc.T("hud.warn.risen"), Ui.Spawn);
            if (o.Role == Role.Vampire && o.Asleep) return (Loc.T("hud.warn.coffin", Rules.MoonWake), Ui.Candle);
            if (o.Role == Role.Vampire && b.NextPerch != null) return (Loc.T("state.bats.desc"), Ui.Steel);
            if (o.Stance == Stance.Guard) return (DetailModel.GuardText(o), Ui.Candle);
            if (b.Perched(o)) return (Loc.T("state.perched.desc"), Ui.Muted);
            if (o.Stance == Stance.Hold) return (Loc.T("unit.card.stance.hold"), Ui.Muted);
            return (null, default);
        }

        // ---------- black cards (battle-hud.md 3-2, 3-3, 3-10): what the pointer is on, never in its way ----------

        void Cards(VisualElement root, Battle b, HudState st, Unit u, int damage, int? picked)
        {
            if (st.HoverCorpse != null) CorpseCard(root, st.HoverCorpse, picked);
            else if (st.HoverArrival is Placement at) ArrivalCard(root, b, at);
            else if (st.HoverReinforce is Reinforcement r)
                Term(CellCard(root, "Reinforce " + r.Trigger, r.Trigger), "zone", Kit.Icon.Up, Ui.Steel, Loc.T(r.Silver > 0 ? "unit.card.reinforceSilver" : "unit.card.reinforce", r.Pop, r.Silver), BattleScreen.WhenText(BattleScreen.When(b, r.Trigger), true));
            else if (u != null && u.Side == Side.Enemy) FoeCard(root, b, st, u, damage, picked);
            else if (st.HoverTile is Hex h)
            {
                var terms = BattleScreen.TileTerms(b, h);
                // #179: light-only cells (the campfire and its glow) cover wide areas, so their card stays in the corner.
                var card = CellCard(root, "Tile " + h.Col + "," + h.Row, string.Join(",", terms.Select(t => t.Id)), terms.Any(t => t.Id != "light"));
                foreach (var t in terms) Term(card, t.Id, t.Icon, t.Color, t.Name, t.Desc);
            }
        }

        static VisualElement Card(VisualElement root, string name, string classes)
        {
            var p = Mat(root, "mat-black " + classes);
            p.name = name;
            return p;
        }

        // what: the same from cell to cell of the same ground, over which the card only goes along.
        VisualElement CellCard(VisualElement root, string name, string what, bool trail = true)
        {
            var p = Card(root, name, trail ? "cell-card" : "cell-card still");
            hover.In(p, "cell card", Fx.Slide(0f, 6f), 0.1f, 0f, what);
            if (trail) AtPointer(p);
            return p;
        }

        // Blood and the spawn purple read under 4:1 on the black paper and the tags.
        internal static Color OnDark(Color c) => c == Ui.Blood ? Ui.Rgb(0xe0475f) : c == Ui.Spawn ? Ui.Rgb(0xd3a0ea) : c;

        void Term(VisualElement card, string id, string icon, Color color, string name, string desc)
        {
            var row = E(card, "term");
            row.name = "Term " + id;
            Pic(row, icon, OnDark(color));
            var text = E(row, "term-text");
            L(text, name, "term-name", OnDark(color));
            L(text, desc, "term-desc");
        }

        // docs/systems/waves.md 4: a reinforcement not on the board yet.
        void ArrivalCard(VisualElement root, Battle b, Placement at)
        {
            var m = Battle.Preview(at);
            var card = CellCard(root, "Arrival " + at.Col + "," + at.Row, at.Kind);
            Term(card, "arrival", Kit.Icon.Skulls, Ui.Rgb(0xf39aa7), Loc.Text(m.Name), BattleScreen.WhenText(BattleScreen.When(b, at)));
            var stats = E(card, "foe-stats");
            Stat(stats, "hp", m.Hp.ToString());
            FoeStats(stats, m.Mov, m.Atk.ToString(), m.Def, m.Rng);
            L(card, Loc.Text(GameData.Minion(at.Kind).Note), "term-desc");
            // A burrow in a grave: how to shut it matters more than what comes out.
            foreach (var t in BattleScreen.TileTerms(b, new Hex(at.Col, at.Row)).Where(t => t.Id == "grave")) Term(card, t.Id, t.Icon, t.Color, t.Name, t.Desc);
        }

        void FoeStats(VisualElement row, int mov, string atk, int def, int rng)
        {
            Stat(row, "mov", mov.ToString());
            Stat(row, "atk", atk);
            Stat(row, "def", def.ToString());
            Stat(row, "rng", rng.ToString());
        }

        void FoeCard(VisualElement root, Battle b, HudState st, Unit o, int damage, int? picked)
        {
            var spawn = o.Role == Role.Spawn;
            var card = SideCard(root, "Panel " + o.Id, spawn, o.Asleep ? (int?)null : o.Id, o.Pos, picked);
            var top = E(card, "foe-top");
            if (o.Role == Role.Vampire) Pic(top, Kit.Icon.Boss);
            L(top, spawn ? Loc.T("hud.spawnOf", o.Origin) : Loc.Text(o.Name), "foe-name");
            var left = st.Hp(o);
            hover.Change(L(top, left + "/" + o.MaxHp, "foe-hp"), "hp" + o.Id, left, Fx.Kick);
            HpCells(card, "" + o.Id, left, o.MaxHp, Mathf.Min(damage, left));
            var stats = E(card, "foe-stats");
            if (!st.EnemyPlaying) L(stats, "T", "key-box");
            FoeStats(stats, o.Mov, o.Atk.ToString(), o.Def, o.Rng);
            var (warn, tint) = Warning(b, o);
            if (warn != null) L(card, warn, "term-desc", OnDark(tint));
        }

        // battle-hud.md 3-3: the numbers of the spawn it will rise as.
        void CorpseCard(VisualElement root, Corpse c, int? picked)
        {
            var card = SideCard(root, "Corpse " + c.Id, true, null, c.Pos, picked);
            var top = E(card, "foe-top");
            L(top, Loc.T("unit.card.corpseOf", c.Name), "foe-name");
            L(top, c.MaxHp.ToString(), "foe-hp");
            HpCells(card, "of corpse " + c.Id, c.MaxHp, c.MaxHp, 0);
            FoeStats(E(card, "foe-stats"), c.Mov, c.Atk.ToString(), 0, 1);
            L(card, Loc.T("hud.warn.corpse"), "term-desc", OnDark(Ui.Spawn));
        }

        // The card on show beside a body, the line to it, whose body (or the cell of a corpse or coffin) and the picked ally to keep clear of.
        sealed class SideMark
        {
            public VisualElement Card, Tie;
            public int? Unit, Picked;
            public Hex At;
            public Vector2 Dot, Elbow, End;
            // How much of the line is drawn.
            public float K = 1f;
        }
        SideMark side;

        VisualElement SideCard(VisualElement root, string name, bool spawn, int? unit, Hex at, int? picked)
        {
            var mark = side = new SideMark { Unit = unit, At = at, Picked = picked, Tie = E(root, "tie") };
            var color = spawn ? Ui.Spawn : Ui.Rgb(0xe0475f);
            mark.Tie.generateVisualContent += c =>
            {
                var p = c.painter2D;
                p.strokeColor = p.fillColor = color;
                p.lineWidth = 3f;
                p.lineJoin = LineJoin.Round;
                var bend = Vector2.Distance(mark.Dot, mark.Elbow);
                var drawn = mark.K * (bend + Vector2.Distance(mark.Elbow, mark.End));
                p.BeginPath();
                p.MoveTo(mark.Dot);
                p.LineTo(Vector2.MoveTowards(mark.Dot, mark.Elbow, drawn));
                if (drawn > bend) p.LineTo(Vector2.MoveTowards(mark.Elbow, mark.End, drawn - bend));
                p.Stroke();
                p.BeginPath();
                p.Arc(mark.Dot, 5f, 0f, 360f);
                p.Fill();
            };
            mark.Card = Card(root, name, spawn ? "foe spawn" : "foe");
            mark.Tie.style.visibility = mark.Card.style.visibility = Visibility.Hidden;
            // ui-style.md 12-4: the line runs out to the card, and the card grows from its end.
            hover.In(mark.Tie, "tie", (e, k) => { mark.K = k; e.MarkDirtyRepaint(); }, 0.1f, 0f, name);
            hover.In(mark.Card, "side card", Fx.Grow(0.94f), 0.12f, 0.05f, name);
            return mark.Card;
        }

        // battle-hud.md 3-2: the card follows the body, to its right unless it would leave the screen there or cover the picked ally.
        void SideTick(Camera cam, BattleView view)
        {
            if (side == null) return;
            var size = side.Card.layout.size;
            var foe = side.Unit is int id ? view.ViewOf(id) : null;
            var body = foe != null ? foe.transform.position + Vector3.up * (foe.Height * 0.6f) : view.board.Stand(side.At);
            var shown = size.y > 0f && cam.WorldToScreenPoint(body).z > 0f;
            side.Tie.style.visibility = side.Card.style.visibility = shown ? Visibility.Visible : Visibility.Hidden;
            if (!shown) return;

            Vector2 On(Vector3 p) => hoverLayer.WorldToLocal(RuntimePanelUtils.CameraTransformWorldToPanel(hoverLayer.panel, p, cam));
            var room = hoverLayer.contentRect;
            var chest = On(body);
            Rect Place(float way) => new Rect(chest.x + way * 266f - (way < 0f ? size.x : 0f), Mathf.Clamp(chest.y - 114f, 12f, room.height - 218f - size.y), size.x, size.y);
            var ally = side.Picked is int k ? view.ViewOf(k) : null;
            var keep = default(Rect);
            if (ally != null)
            {
                Vector2 head = On(ally.transform.position + Vector3.up * ally.Height), foot = On(ally.transform.position);
                keep = Rect.MinMaxRect(head.x - 40f, head.y - 40f, head.x + 40f, foot.y + 20f);
            }
            bool Fits(Rect r) => r.xMin >= 12f && r.xMax <= room.width - 12f && !(ally != null && r.Overlaps(keep));
            var to = !Fits(Place(1f)) && Fits(Place(-1f)) ? -1f : 1f;
            var at = Place(to);
            at.x = Mathf.Clamp(at.x, 12f, room.width - 12f - size.x);
            side.Card.style.left = at.x;
            side.Card.style.top = at.y;
            side.Dot = chest + new Vector2(34f * to, 0f);
            var level = Mathf.Clamp(chest.y - 58f, at.y + 16f, at.yMax - 24f);
            side.Elbow = new Vector2(side.Dot.x + 48f * to, level);
            side.End = new Vector2(to > 0f ? at.x + 2f : at.xMax - 2f, level);
            side.Card.style.transformOrigin = new TransformOrigin(side.End.x - at.x, level - at.y);
            side.Tie.MarkDirtyRepaint();
        }

        // battle-hud.md 3-10 1 (#179): a cell card trails the pointer, flipping sides to stay on screen; hidden until its size is known.
        static void AtPointer(VisualElement p)
        {
            const float gap = 18f;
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

        // ---------- heads (ui-style.md 8-1, 8-3, 8-4) ----------

        const float HeadBarW = 72f;

        // ui-style.md 8-1 3 (#154): the bar keeps its height; the 22 px hp over it pokes about 6 above, so what sits over the bar goes that much higher.
        const float HpLift = 6f;

        VisualElement EnemyBadge(VisualElement parent, Battle b, Unit u, HudState st)
        {
            var tint = u.Stance switch
            {
                Stance.Guard => Ui.Candle,
                Stance.Hold => Ui.Steel,
                _ => Color.Lerp(Ui.Blood, Ui.Bone, 0.55f),
            };
            if (!st.Alt)
            {
                if (u.Blowing) return Word(parent, Loc.T("state.horn"), "head-stance", Ui.Candle);
                if (u.Stance == Stance.Hold) return Word(parent, Loc.T(b.Perched(u) ? "state.perched" : "state.hold"), "head-stance", tint);
                var badge = E(parent, "head-stance");
                BarIcon(badge, u.Stance == Stance.Guard ? "guardink" : "chargeink", tint);
                return badge;
            }
            if (st.EnemyPlaying) tint = Ui.Bone;
            var row = E(parent, "head-mov");
            Icon(row, "ICON_DarkFantasy_Stat_Speed_01_Stroke", tint);
            Rim(E(row, "head-num"), u.Mov.ToString());
            if (u.Rng >= 2)
            {
                Icon(row, "ICON_DarkFantasy_Stat_Accuracy_01_Stroke", tint);
                Rim(E(row, "head-num"), u.Rng.ToString());
            }
            return row;
        }

        static VisualElement Word(VisualElement parent, string text, string classes, Color tint)
        {
            var e = E(parent, classes);
            e.style.color = tint;
            Rim(e, text);
            return e;
        }

        void Head(VisualElement layer, Battle b, Unit u, HudState st, bool selected, int damage, int heal, bool ready, Message why = default)
        {
            // A coffin has no standing UnitView to anchor a health bar.
            if (u.Asleep)
            {
                if (!st.EnemyPlaying)
                {
                    var coffin = Word(layer, Loc.T("state.coffin", Rules.MoonWake), "head-stance coffin", Ui.Muted);
                    coffin.style.display = DisplayStyle.None;
                    tiles.Add((coffin, u.Pos));
                }
                return;
            }
            var showHp = selected || u == st.Hover;
            var enemy = u.Side == Side.Enemy;
            var cells = Mathf.Max(1, u.MaxHp);
            var full = st.Hp(u);
            var lost = damage > 0 ? full - Mathf.Max(0, full - damage) : 0;
            var color = u.Side == Side.Ally ? Ui.Steel : u.Role == Role.Spawn ? Ui.Spawn : Ui.Blood;
            var boss = u.Role == Role.Vampire;
            var rt = E(layer, boss ? "head boss-head" : "head");
            rt.style.display = DisplayStyle.None;
            E(rt, "head-back");
            VisualElement[] imgs = null;
            VisualElement fill = null;
            var pips = Array.Empty<VisualElement>();
            var kills = damage >= full && (!boss || b.BarsLeft == 1);
            if (boss)
            {
                fill = BossBar(rt, u, lost);
                // docs/systems/boss-gimmicks.md 1-1: one diamond per hp bar, the one being emptied included.
                if (b.Stage.Boss.Bars.Length > 1) pips = b.Stage.Boss.Bars.Select((_, i) => E(rt, "boss-pip")).ToArray();
                for (var i = 0; i < pips.Length; i++)
                {
                    pips[i].style.left = PipsLeft + PipStep * i;
                    pips[i].EnableInClassList("spent", i >= b.BarsLeft);
                }
                if (pips.Length > 0 && lost > 0 && lost >= u.Hp) blink.Add(pips[b.BarsLeft - 1]);
            }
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
                if (pips.Length > 0) at.style.left = PipsLeft + PipStep * pips.Length;
                hover.In(at, "damage " + u.Id, Fx.Pop, 0.16f, 0f, damage);
                if (kills) Icon(at, "ICON_DarkFantasy_Status_Dead_01_Stroke", Color.white);
                else Rim(E(at), "−" + damage);
                at.style.color = u.Side == Side.Ally ? Ui.Blood : Ui.Bone;
                if (!why.IsEmpty) L(at, Loc.Text(why), "damage-why", Ui.Steel);
            }
            if (heal > 0)
            {
                var at = E(rt, "damage");
                hover.In(at, "damage " + u.Id, Fx.Pop, 0.16f, 0f, -heal);
                at.style.color = Ui.Steel;
                Rim(E(at), "+" + heal);
            }
            var y = (boss ? (u.Def > 0 ? 36f : 20f) : u.Def > 0 ? 24f : 16f) + (showHp ? HpLift : 0f);
            if (showHp)
            {
                var hp = E(rt, "head-hp");
                Rim(hp, full + "/" + u.MaxHp);
                hover.Change(hp, "head hp" + u.Id, full, Fx.Kick);
            }
            // One row per enemy keeps Alt clear of the next unit's bar at the far zoom.
            if (enemy && (!st.EnemyPlaying || st.Alt))
            {
                EnemyBadge(rt, b, u, st).style.bottom = y + 4f;
                y += 38f;
            }
            // battle-hud.md 3-7 9 (#128): what this ally still has this turn. What it has just used rises out of its place and is gone.
            var has = (Move: ready && !u.Moved, Act: ready && u.Role == Role.Ally);
            var row = y + 4f;
            if (!enemy)
            {
                var spent = E(rt, "head-spent");
                hover.From(spent, "has " + u.Id, has, 0.35f, (before, k) =>
                {
                    if (spent.childCount == 0)
                    {
                        if (before.Move) BarIcon(spent, "movink").visible = !has.Move;
                        if (before.Act) BarIcon(spent, "atkink").visible = !has.Act;
                    }
                    spent.style.bottom = row + 24f * k;
                    spent.style.opacity = 1f - k;
                });
            }
            if (ready)
            {
                var left = E(rt, "head-ready");
                hover.In(left, "ready " + u.Id, Fx.Pop, 0.16f);
                left.style.bottom = row;
                if (has.Move) BarIcon(left, "movink");
                if (has.Act) BarIcon(left, "atkink");
                y += 40f;
            }
            void Sign(string icon, Color tint)
            {
                var e = Icon(rt, icon, tint, "icon head-target");
                hover.In(e, icon + " " + u.Id, Fx.Stamp, 0.14f);
                e.style.bottom = y;
                y += 24f;
            }
            // docs/systems/goals.md 3-6: it goes by itself, and nothing else on the board says so.
            if (u.Auto && b.Phase != Phase.Over)
            {
                var blocked = b.Course() is (_, _, true);
                Word(rt, Loc.T(blocked ? "hud.warn.autoBlocked" : "state.auto"), "head-auto", blocked ? OnDark(Ui.Blood) : Ui.Candle).style.bottom = y + 2f;
                y += 44f;
            }
            if (st.Marks.Contains(u.Id)) Sign(Kit.Icon.Target, Ui.Blood);
            if (st.Watched.Contains(u.Id)) Gaze(rt, u.Id).style.bottom = y;
            heads[u.Id] = new HeadMark { Root = rt, Cells = imgs, Fill = fill, Pips = pips, MaxHp = Mathf.Max(1, u.MaxHp), Lost = boss ? lost : 0, Color = color };
        }

        // ui-style.md 8-9 1: on the full-moon beat once the moon is full, dim one death short of it.
        VisualElement Gaze(VisualElement rt, int id)
        {
            if (!gazeT0.TryGetValue(id, out var t0)) gazeT0[id] = t0 = Time.unscaledTime;
            var eye = Icon(rt, Kit.Icon.Gaze, Ui.Blood, "icon head-target");
            void Beat() { eye.style.opacity = Mathf.Clamp01((Time.unscaledTime - t0) / 0.15f) * (0.8f + (Fx.PulseK() - 1f) * 2f); }
            Beat();
            eye.schedule.Execute(Beat).Every(16);
            return eye;
        }

        const float BossBarW = 120f, PipsLeft = 130f, PipStep = 16f;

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
            var veil = E(root, "fill", true);
            var nxt = Array.IndexOf(Campaign.Stages, o.Stage) + 1;
            // Tips open below: above, a two-line tip would cover the row it explains.
            var ending = new StageEnding(veil, art, (e, text, ms) => ToolkitKit.Tip(e, text, tip, ms, true), o, o.Won && o.Camp && o.Result.FirstClear, nxt < Campaign.Stages.Length ? Campaign.Stages[nxt] : null);

            ending.Track(0f, 0.2f, a.FadeBattle);
            ending.Track(0.14f, 0.41f, k => a.StepAside(k * k * (3f - 2f * k)));

            var acts = E(ending.Layer, "fill");
            // A press must not also skip: a retry has already rebuilt the battle by then, and the skip would fade its HUD.
            acts.RegisterCallback<ClickEvent>(e => e.StopPropagation());
            var stamp = E(acts, "over-seal");
            var seal = E(stamp, "seal", true);
            E(seal, "pic");
            var tags = E(acts, "over-tags row");
            var next = "";
            void Act(bool main, string text, Action go, string tipText = null)
            {
                var b = main ? seal : E(tags, "tag", true);
                if (main) { next = text; L(b, "", "extra"); L(b, "", "extra"); }
                else L(b, text, "semi");
                Click(b, () => { if (!ending.Held) go(); });
                ToolkitKit.Tip(b, tipText, tip);
            }
            // battle-hud.md 5-8 1: the seal is the next step, on to the map after a win (the prologue too, tutorial.md 3-7) and again after a loss.
            var toCamp = o.Camp || (o.Intro && o.Won);
            var onward = toCamp && o.Won;
            Act(!onward, Loc.T("over.redeploy"), a.Redeploy);
            if (toCamp) Act(onward, Loc.T("over.toCamp"), a.ToCamp, Loc.T("camp.toMap"));
            else if (o.Intro) Act(false, Loc.T("battle.skipIntro"), a.ToCamp);
            UseFonts(root);
            SealText(seal, next);
            foreach (var l in root.Query<Label>(className: "rp-what").ToList()) FitWidth(l, 40f * HandScale, 24f, 391f);

            void Rise(VisualElement e, float at) => ending.Track(at, 0.15f, k =>
            {
                Fade(e, k);
                e.style.translate = new Translate(0f, 8f * (1f - k));
            });
            void Fade(VisualElement e, float k)
            {
                e.style.visibility = k > 0f ? Visibility.Visible : Visibility.Hidden;
                e.style.opacity = k;
            }
            if (o.Won)
            {
                ending.Track(1.4f, 0.14f, k =>
                {
                    Fade(stamp, k);
                    stamp.style.scale = new Scale(Vector3.one * Mathf.Lerp(1.45f, 1f, k * k));
                    seal.pickingMode = k < 1f ? PickingMode.Ignore : PickingMode.Position;
                });
                ending.At(1.54f, () => Sound.Play(x => x.place));
                Rise(tags, 1.55f);
            }
            else Rise(acts, 1.3f);

            veil.RegisterCallback<ClickEvent>(e =>
            {
                if (ending.Playing) ending.Skip();
                else if (e.target == veil && !ending.Held) a.CloseOver?.Invoke();
            });
        }

        // The brush stroke of the turn band (4-1): rough top and bottom edges, thin ends, a few grain lines; wiped in along dir (1 left to right, -1 back).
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
    }
}
