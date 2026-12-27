using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace VampireSpawn.Game.Screens
{
    // Shared UI Toolkit pieces (docs/areas/ui.md). Shared classes live in Assets/_Project/UI/Theme.uss; colours are the Ui tokens.
    public static class ToolkitKit
    {
        public const string Ring = "SPR_DarkFantasyMenus_Frame_Ring_01", RingBack = "SPR_DarkFantasyMenus_Frame_Ring_01_Background";

        // UIDocument builds its tree in OnEnable, so the assets go in before the object wakes.
        public static UIDocument Document(Transform host, string name, PanelSettings panel, VisualTreeAsset tree)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(host, false);
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            doc.visualTreeAsset = tree;
            go.AddComponent<FitPanels>();
            go.SetActive(true);
            // The root and the template container cover the whole screen; left pickable they make every click "over UI".
            doc.rootVisualElement.pickingMode = PickingMode.Ignore;
            foreach (var c in doc.rootVisualElement.Children()) c.pickingMode = PickingMode.Ignore;
            UseFonts(doc.rootVisualElement);
            // With Input System as the only input backend, runtime panels get pointer events only through an EventSystem (measured: no clicks without it).
            if (UnityEngine.EventSystems.EventSystem.current == null)
                new GameObject("EventSystem", typeof(UnityEngine.EventSystems.EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule)).transform.SetParent(host, false);
            return doc;
        }

        // ui-style.md 15-1 on Panel.asset (Scale With Screen Size, Expand, 1920x1080): the panel never shrinks below 1920x1080, the spare axis grows.
        // Computed, not read from layout, so the first frame (before UI Toolkit lays out) already knows it.
        public static Vector2 PanelSize(float zoom = 1f)
        {
            var scale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f) * zoom * Fit();
            return scale > 0f ? new Vector2(Screen.width / scale, Screen.height / scale) : new Vector2(1920f, 1080f) / zoom;
        }

        // ui-style.md 15-1 2-1 (#171): above 1080p the UI grows slower than the screen, down to 0.8 of the plain scale (4K draws at 1.6 instead of 2);
        // 1080p and below keep the plain scale, or small text drops under readable size there.
        const float LargeScreenZoom = 0.8f;

        static float Fit()
        {
            var s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            return s > 0f ? Mathf.Clamp(1f / s, LargeScreenZoom, 1f) : 1f;
        }

        static readonly List<(PanelSettings copy, Vector2 reference, float zoom)> fitted = new List<(PanelSettings, Vector2, float)>();
        static Vector2Int fittedScreen;
        static PanelSettings shared;

        // One copy shared by the menu and camp documents, as Panel.asset itself was.
        public static PanelSettings Shared(PanelSettings panel) => shared != null ? shared : shared = Zoomed(panel, 1f);

        // A runtime copy lets one screen draw smaller without touching the shared Panel.asset; a bigger reference resolution shrinks every px.
        public static PanelSettings Zoomed(PanelSettings panel, float zoom)
        {
            var p = UnityEngine.Object.Instantiate(panel);
            p.textSettings = Words();
            fitted.Add((p, panel.referenceResolution, zoom));
            Size(fitted[fitted.Count - 1]);
            return p;
        }

        static PanelTextSettings words;

        // The engine's default breaks a Korean line between any two letters; this one only at spaces (docs/areas/ui.md).
        static PanelTextSettings Words()
        {
            if (words != null) return words;
            words = ScriptableObject.CreateInstance<PanelTextSettings>();
            words.lineBreakingRules.useModernHangulLineBreakingRules = true;
            return words;
        }

        // settings.md 4-2: the battle HUD size picked mid-battle.
        public static void Rezoom(PanelSettings copy, float zoom)
        {
            var i = fitted.FindIndex(f => f.copy == copy);
            if (i < 0) return;
            fitted[i] = (copy, fitted[i].reference, zoom);
            Size(fitted[i]);
        }

        static void Size((PanelSettings copy, Vector2 reference, float zoom) f)
        {
            var z = f.zoom * Fit();
            f.copy.referenceResolution = new Vector2Int(Mathf.RoundToInt(f.reference.x / z), Mathf.RoundToInt(f.reference.y / z));
        }

        // Fit changes with the screen size, which Scale With Screen Size alone cannot follow; every document's FitPanels calls this.
        static void Refit()
        {
            var now = new Vector2Int(Screen.width, Screen.height);
            if (now == fittedScreen) return;
            fittedScreen = now;
            fitted.RemoveAll(f => f.copy == null);
            foreach (var f in fitted) Size(f);
        }

        sealed class FitPanels : MonoBehaviour
        {
            void Update() => Refit();
        }

        // True when the mouse is over an element that takes clicks; the screen-wide root and layers are Ignore.
        public static bool PointerOverUi(UIDocument doc)
        {
            var panel = doc != null ? doc.rootVisualElement.panel : null;
            if (!(Pointer(panel) is Vector2 p)) return false;
            var hit = panel.Pick(p);
            return hit != null && hit.pickingMode == PickingMode.Position;
        }

        // The mouse in panel (world) coordinates; null without a mouse or panel.
        public static Vector2? Pointer(IPanel panel)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (panel == null || mouse == null) return null;
            return RuntimePanelUtils.ScreenToPanel(panel, new Vector2(mouse.position.x.ReadValue(), Screen.height - mouse.position.y.ReadValue()));
        }

        public static void UseFonts(VisualElement root)
        {
            root.style.unityFontDefinition = FontDefinition.FromSDFFont(OsFont("font.body"));
            void Use(string name, FontDefinition font) { foreach (var e in root.Query(className: name).ToList()) e.style.unityFontDefinition = font; }
            // The root's own font, for a label FitWidth measures before the style pass hands the root's down.
            Use("body", FontDefinition.FromSDFFont(OsFont("font.body")));
            foreach (var name in new[] { "display", "semi", "extra" }) Use(name, Heavy);
            Use("hand", FontDefinition.FromSDFFont(OsFont("font.hand")));
        }

        // Half of the engine's outline falls inside the letters and leaves nothing of a minus or a thin stroke, so the same words lie on top without one.
        // Side by side in a box, because a label loses its own size once it has a child.
        public static void Rim(VisualElement box, string text)
        {
            box.Clear();
            L(box, text, "rim");
            L(box, text, "whole");
        }

        public static FontDefinition Heavy => FontDefinition.FromSDFFont(OsFont("font.display"));

        // localization.md 19: brush sizes in the specs are the Korean ones.
        public static float HandScale => float.TryParse(Loc.T("font.handScale"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var percent) ? percent / 100f : 1f;

        // ui-style.md 15-2 3: the few lines that shrink to their width. Step by step, because the engine draws whole px sizes and one scaled step can round back up.
        public static float FitWidth(Label l, float max, float min, float width)
        {
            // Tests build screens without a panel, and text measures nothing there.
            if (l.panel == null) return max;
            float Need(float size)
            {
                l.style.fontSize = size;
                return l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).x;
            }
            var need = Need(max);
            // Not a number while the label has no font of its own (UseFonts) and no style pass yet; a font size of NaN draws nothing.
            if (!(need > width)) return max;
            var s = Mathf.Max(min, Mathf.Floor(max * width / need));
            while (Need(s) > width && s > min) s--;
            return s;
        }

        // ui-style.md 6 btn.seal: two words take two lines, both in the size the wider one needs inside the pressed ring.
        public static void SealText(VisualElement seal, string text)
        {
            var words = text.Split(new[] { ' ' }, 2);
            var lines = seal.Query<Label>().ToList();
            var size = 31f;
            for (var i = 0; i < lines.Count; i++)
            {
                lines[i].text = i < words.Length ? words[i] : "";
                lines[i].style.display = i < words.Length ? DisplayStyle.Flex : DisplayStyle.None;
                size = Mathf.Min(size, FitWidth(lines[i], 31f, 18f, 80f));
            }
            // Theme.uss gives a line 35 at 31, and the two stay as close when they shrink.
            foreach (var l in lines) { l.style.fontSize = size; l.style.height = size * 35f / 31f; }
        }

        public static VisualElement E(VisualElement parent, string classes = null, bool pick = false)
        {
            var e = new VisualElement { pickingMode = pick ? PickingMode.Position : PickingMode.Ignore };
            Classes(e, classes);
            parent?.Add(e);
            return e;
        }

        public static Label L(VisualElement parent, string text, string classes = null, Color? color = null)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            Classes(l, classes);
            if (color.HasValue) l.style.color = color.Value;
            parent?.Add(l);
            return l;
        }

        static void Classes(VisualElement e, string classes)
        {
            if (classes == null) return;
            foreach (var c in classes.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
        }

        // ui-style.md 5-2: paper, plank and slot (Theme.uss .mat-*). The picture is larger than its box by the shadow, so .decor keeps UiAudit off it.
        public static VisualElement Mat(VisualElement parent, string classes, bool pick = false)
        {
            var e = E(parent, classes, pick);
            E(E(e, "decor"), "pic bleed");
            return e;
        }

        // ui-style.md 5-3: a window's sheet at the right of the screen with the ribbon that closes it. The wrapper around both (.parent) carries the name.
        // key: for one window whose name changes with what it shows.
        public static VisualElement Window(VisualElement parent, string mat, string name, Motion motion, Action close, string key = null)
        {
            key ??= name;
            var win = E(parent, "win");
            win.name = name;
            var sheet = Mat(win, mat, true);
            var ribbon = E(win, "ribbon", true);
            E(ribbon, "pic");
            L(ribbon, "Esc", "semi");
            Click(ribbon, close);
            motion.In(win, key, mat.StartsWith("mat-board") ? Fx.Wood(40f, 0f) : Fx.Paper(40f, 0f, 1.2f), 0.24f);
            motion.In(ribbon, key + " ribbon", Fx.Unroll, 0.2f, 0.1f);
            motion.Out(win, key, Fx.Slide(24f));
            return sheet;
        }

        // 12-4: the rows of a window come in one after the other, from the top.
        public static void Lines(IEnumerable<VisualElement> rows, string name, Motion motion, float from = 0.06f, float step = 0.012f, float x = 14f, object value = null)
        {
            var i = 0;
            foreach (var row in rows)
            {
                motion.In(row, name + " " + i, Fx.Slide(x), 0.15f, from + step * i, value);
                i++;
            }
        }

        // 5-3 6: the alpha that looks like a, because the UI mixes light, not colours (5-2 5). A click on the bare veil closes.
        public static VisualElement Veil(VisualElement parent, float a, Motion motion, Action close, string key = "veil")
        {
            var veil = E(parent, "fill", true);
            veil.style.backgroundColor = Ui.Alpha(Ui.Rgb(0x090a10), 1f - Mathf.Pow(1f - a, 2.2f));
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) close(); });
            motion.In(veil, key, Fx.Fade, 0.15f);
            motion.Out(veil, key, Fx.Fade);
            return veil;
        }

        // 5-2 mat.board: planks one above the other, meeting at the cuts, nailed up a little to the left and right in turn.
        public static void Planks(VisualElement board, float height, params float[] cuts)
        {
            board.style.height = height;
            for (var i = 0; i <= cuts.Length; i++)
            {
                var top = i == 0 ? 0f : cuts[i - 1];
                var plank = E(board[0], "board-plank");
                plank.style.top = top;
                plank.style.height = (i == cuts.Length ? height : cuts[i]) - top;
                plank.style.left = i % 2 == 0 ? -2f : 3f;
            }
        }

        // 6 btn.cell.
        public static VisualElement Cell(VisualElement parent, string text, bool on, string key, Motion motion, Action click, bool enabled = true)
        {
            var cell = Mat(parent, on ? "mat-slot btn-cell on" : "mat-slot btn-cell", true);
            L(cell, text, "semi");
            Click(cell, click, enabled);
            motion.Change(cell, key, on, on ? Fx.Press : Fx.Cool, on ? 0.16f : 0.08f);
            return cell;
        }

        // 6 confirm window: the paper that asks before anything that cannot be undone, over a veil of its own. price only when buying.
        public static VisualElement AskPaper(VisualElement screen, ArtCatalog art, string name, Motion motion, (string Title, string Ask, string Warn, string Ok) t, Action cancel, Action ok, int price = 0)
        {
            name = "Ask " + name;
            var veil = Veil(screen, 0.5f, motion, cancel, name + " veil");
            var ask = E(veil, "ask");
            ask.name = name;
            var paper = Mat(ask, "mat-page", true);
            var title = L(paper, t.Title, "ask-title hand");
            var text = E(paper, "ask-text");
            L(text, t.Ask, "ask-ask");
            if (!string.IsNullOrEmpty(t.Warn)) L(text, t.Warn, "ask-warn semi");
            if (price > 0)
            {
                var row = E(text, "ask-price");
                Icon(E(row, "icon"), art, Kit.Icon.Gold);
                L(row, price.ToString());
            }
            var no = L(paper, Loc.T("camp.cancel"), "btn-ink extra");
            no.pickingMode = PickingMode.Position;
            Click(no, cancel);
            var seal = E(ask, "seal", true);
            E(seal, "pic");
            L(seal, "", "display");
            L(seal, "", "display");
            Click(seal, ok);
            UseFonts(veil);
            FitWidth(title, 76f * HandScale, 48f * HandScale, 616f);
            SealText(seal, t.Ok);
            motion.In(ask, name, Fx.Paper(0f, -40f, 3f, -0.5f), 0.22f);
            motion.In(seal, name + " seal", Fx.Stamp, 0.14f, 0.14f);
            return ask;
        }

        // A brush line to the end of its box, uneven the same way every time.
        public static void Scrawl(MeshGenerationContext c)
        {
            var p = c.painter2D;
            p.lineWidth = 3.5f;
            p.lineCap = LineCap.Round;
            p.strokeColor = Ui.Alpha(ReportPaper.Ink, 0.78f);
            p.BeginPath();
            p.MoveTo(new Vector2(2f, 6f));
            for (var x = 20f; x < c.visualElement.contentRect.width; x += 24f)
            {
                var r = Mathf.Repeat(Mathf.Sin(x * 12.9898f) * 43758.5453f, 1f);
                p.QuadraticCurveTo(new Vector2(x - 12f, 3f + 6f * r), new Vector2(x, 4f + 4f * r));
            }
            p.Stroke();
        }

        // The crack across a plank, drawn because the stretched picture would bend it.
        public static void Crack(MeshGenerationContext c)
        {
            var p = c.painter2D;
            var r = c.visualElement.contentRect;
            p.lineWidth = 4f;
            p.strokeColor = Ui.Alpha(Ui.Rgb(0x0c0a10), 0.83f);
            p.BeginPath();
            p.MoveTo(new Vector2(4f, r.height * 0.5f));
            p.LineTo(new Vector2(r.width * 0.34f, r.height * 0.47f));
            p.LineTo(new Vector2(r.width, r.height * 0.52f));
            p.Stroke();
        }

        public static void Picture(VisualElement e, Sprite s, Color? tint = null)
        {
            if (e == null) return;
            e.style.backgroundImage = new StyleBackground(s);
            if (tint.HasValue) e.style.unityBackgroundImageTintColor = tint.Value;
        }

        static readonly Dictionary<Sprite, Sprite> drawn = new Dictionary<Sprite, Sprite>();

        // ui-style.md 9: the pack leaves an empty margin around a drawing (a star fills half of its picture). textureRect is the drawn part, measured on import.
        public static void Icon(VisualElement e, ArtCatalog art, string sprite)
        {
            // The pack has no moon (art-assets.md), so Theme.uss gives it ours.
            if (sprite == Kit.Icon.Moon) { e.AddToClassList("i-moon"); return; }
            var s = art.Ui(sprite);
            if (s != null && !(drawn.TryGetValue(s, out var d) && d != null))
                drawn[s] = s.name.StartsWith("ICON_SM_") ? Outline(s) : Sprite.Create(s.texture, s.textureRect, Vector2.one / 2f, 100f, 0, SpriteMeshType.FullRect);
            Picture(e, s == null ? null : drawn[s]);
        }

        // ui-style.md 9: the pack's weapon pictures are painted, and a tint only darkens paint, so what is kept is their outline in white.
        // Read back through the GPU because their pixels are locked. A shield is a blob without the dark cross on it.
        static Sprite Outline(Sprite s)
        {
            var k = 256f / s.texture.width;
            int w = 256, h = Mathf.RoundToInt(s.texture.height * k);
            var small = RenderTexture.GetTemporary(w, h);
            var was = RenderTexture.active;
            Graphics.Blit(s.texture, small);
            RenderTexture.active = small;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true);
            t.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(small);
            var shield = s.name.Contains("_Shield_");
            t.SetPixels32(Array.ConvertAll(t.GetPixels32(), p =>
                new Color32(255, 255, 255, shield ? (byte)(p.a * Mathf.Clamp01(Mathf.Max(p.r, p.g, p.b) / 28f - 4.2f)) : p.a)));
            t.Apply(true, true);
            var r = s.textureRect;
            return Sprite.Create(t, new Rect(Mathf.Floor(r.x * k), Mathf.Floor(r.y * k), Mathf.Ceil(r.width * k), Mathf.Ceil(r.height * k)), Vector2.one / 2f, 100f, 0, SpriteMeshType.FullRect);
        }

        public static VisualElement Pic(VisualElement parent, ArtCatalog art, string sprite, Color tint, string classes = "icon")
        {
            var e = E(parent, classes);
            Picture(e, art.Ui(sprite), tint);
            return e;
        }

        // ui-style.md 14-3-2: a number in a ring.
        public static VisualElement RingBadge(VisualElement parent, ArtCatalog art, string text, float d, Color ring, Color fill, Color ink)
        {
            var b = E(parent, "ring-badge");
            b.style.width = d;
            b.style.height = d;
            Picture(E(b, "ring-fill"), art.Ui(RingBack), fill);
            Picture(E(b, "ring"), art.Ui(Ring), ring);
            if (text != null) L(b, text, "ring-text", ink).style.fontSize = Mathf.Max(13f, d * 0.45f);
            return b;
        }

        // docs/ui/tutorial.md 6-1: one element per word so the row wraps between words; bold runs, key caps and mouse pictures sit inline. Sizes are each screen's USS.
        public static VisualElement Rich(VisualElement parent, string line, string classes)
        {
            var row = E(parent, "rich " + classes);
            foreach (var word in VampireSpawn.Core.HowtoText.Words(line))
            {
                var w = E(row, "rich-word");
                foreach (var run in word)
                    switch (run.Kind)
                    {
                        case VampireSpawn.Core.HowtoText.Kind.Text: L(w, run.Text, "rich-text"); break;
                        case VampireSpawn.Core.HowtoText.Kind.Bold: L(w, run.Text, "rich-text rich-bold"); break;
                        case VampireSpawn.Core.HowtoText.Kind.Key: L(w, run.Text, "rich-key"); break;
                        default: E(w, "rich-mouse mouse-" + run.Text.ToLowerInvariant()); break;
                    }
            }
            return row;
        }

        public static void Click(VisualElement b, Action click, bool enabled = true)
        {
            b.EnableInClassList("disabled", !enabled);
            UiSound.Add(b);
            // Only Unity's own Clickable sets :active, and it would swallow the ClickEvent.
            b.RegisterCallback<PointerDownEvent>(e =>
            {
                var off = b.ClassListContains("disabled");
                b.SetActivePseudoState(e.button == 0 && !off);
                if (e.button == 0 && off) Fx.Run(b, 0.18f, Fx.Shake);
            });
            b.RegisterCallback<PointerUpEvent>(_ => b.SetActivePseudoState(false));
            b.RegisterCallback<PointerLeaveEvent>(_ => b.SetActivePseudoState(false));
            if (click != null) b.RegisterCallback<ClickEvent>(_ => { if (!b.ClassListContains("disabled")) click(); });
        }

        // frame.tip: shown above the owner after the pointer rests; kept on screen. beside: past its right end, or left of it at the screen's right side, for rows stacked with no gap. at: placed as if that were the owner.
        public static void Tip(VisualElement owner, string text, Label tip, long delayMs = 600, bool below = false, bool beside = false, VisualElement at = null)
        {
            if (!string.IsNullOrEmpty(text)) Tip(owner, () => text, tip, delayMs, below, beside, at);
        }

        // text is read when the tip opens, so a screen that refills in place can change it without binding again.
        public static void Tip(VisualElement owner, Func<string> text, Label tip, long delayMs = 600, bool below = false, bool beside = false, VisualElement at = null)
        {
            if (tip == null) return;
            if (owner.pickingMode == PickingMode.Ignore) owner.pickingMode = PickingMode.Position;
            IVisualElementScheduledItem pending = null;
            owner.RegisterCallback<PointerEnterEvent>(_ => pending = owner.schedule.Execute(() => ShowTip(at ?? owner, text(), tip, below, beside)).StartingIn(delayMs));
            owner.RegisterCallback<PointerLeaveEvent>(_ => { pending?.Pause(); tip.style.display = DisplayStyle.None; });
            owner.RegisterCallback<DetachFromPanelEvent>(_ => { pending?.Pause(); tip.style.display = DisplayStyle.None; });
        }

        public static void ShowTip(VisualElement owner, string text, Label tip, bool below = false, bool beside = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            tip.text = text;
            tip.style.display = DisplayStyle.Flex;
            tip.BringToFront();
            Fx.Run(tip, 0.1f, Fx.Slide(0f, 4f));
            var b = owner.worldBound;
            var at = tip.parent.WorldToLocal(new Vector2(b.xMin, b.yMin));
            var room = tip.parent.contentRect;
            // Pinned by the edges next to the owner, so a long text grows away from it and a short one near the right side stays beside it.
            var last = room.width - tip.resolvedStyle.maxWidth.value - 20f;
            var left = at.x <= last;
            var above = !below && at.y > 120f;
            var free = new StyleLength(StyleKeyword.Auto);
            tip.style.left = left ? Mathf.Max(8f, at.x) : free;
            tip.style.right = left ? free : Mathf.Max(8f, room.width - at.x - b.width);
            tip.style.top = above ? free : at.y + b.height + 8f;
            tip.style.bottom = above ? room.height - at.y + 6f : free;
            if (!beside) return;
            var past = at.x + b.width <= last;
            tip.style.left = past ? at.x + b.width : free;
            tip.style.right = past ? free : room.width - at.x + 12f;
            tip.style.top = at.y + 12f;
            tip.style.bottom = free;
        }

        // A Synty INTERFACE uGUI prefab redrawn as stacked VisualElements: same sprites, tints, rects, mirroring, scaled into the host's box.
        // The prefabs are only read as data; nothing of uGUI is drawn.
        public static void Prefab(VisualElement host, GameObject prefab, Color? tint = null)
        {
            if (host == null || prefab == null) return;
            var root = (RectTransform)prefab.transform;
            var size = root.rect.size;
            host.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                host.Clear();
                var scale = Mathf.Min(host.contentRect.width / size.x, host.contentRect.height / size.y);
                if (scale <= 0f) return;
                foreach (var img in prefab.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                {
                    if (img.sprite == null || img.color.a <= 0f || !img.gameObject.activeSelf) continue;
                    var rt = (RectTransform)img.transform;
                    var center = (Vector2)root.InverseTransformPoint(rt.TransformPoint(rt.rect.center));
                    var x = (Vector2)root.InverseTransformVector(rt.right);
                    var y = (Vector2)root.InverseTransformVector(rt.up);
                    var w = rt.rect.width * x.magnitude * scale;
                    var h = rt.rect.height * y.magnitude * scale;
                    var e = new VisualElement { pickingMode = PickingMode.Ignore };
                    e.style.position = Position.Absolute;
                    e.style.width = w;
                    e.style.height = h;
                    e.style.left = host.contentRect.width * 0.5f + center.x * scale - w * 0.5f;
                    e.style.top = host.contentRect.height * 0.5f - center.y * scale - h * 0.5f;
                    e.style.backgroundImage = new StyleBackground(img.sprite);
                    e.style.unityBackgroundImageTintColor = tint.HasValue ? img.color * tint.Value : img.color;
                    var mirrored = x.x * y.y - x.y * y.x < 0f;
                    if (mirrored) e.style.scale = new Scale(new Vector2(-1f, 1f));
                    e.style.rotate = new Rotate(-Vector2.SignedAngle(Vector2.right, mirrored ? -x : x));
                    host.Add(e);
                }
            });
        }

        static Texture2D wideFade;

        // stage-dressing.md 1-6: the world runs behind the HUD, so the outer quarter darkens to keep HUD text readable.
        public static void Shade(VisualElement e)
        {
            if (e == null) return;
            e.style.backgroundImage = new StyleBackground(wideFade ??= FadeTexture(64, (u, v) => Mathf.Clamp01(1f - Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)) / 0.25f)));
            e.style.unityBackgroundImageTintColor = Ui.Alpha(Ui.Ink, 0.55f);
            e.style.backgroundSize = new BackgroundSize(BackgroundSizeType.Length) { x = Length.Percent(100), y = Length.Percent(100) };
        }

        // Half floats, so that alpha is rounded to 8 bits only once, by the blend.
        public static Texture2D FadeTexture(int n, Func<float, float, float> alpha)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBAHalf, false) { wrapMode = TextureWrapMode.Clamp };
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    var a = alpha((x + 0.5f) / n, (y + 0.5f) / n);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            tex.Apply();
            return tex;
        }

        static readonly Dictionary<string, FontAsset> fonts = new Dictionary<string, FontAsset>();

        // The language's chain (Text table font.body / font.display): bundled fonts in Resources/Fonts first, then installed OS fonts; the first that resolves draws, the rest are its fallbacks for missing glyphs.
        static FontAsset OsFont(string key)
        {
            var chain = Loc.T(key);
            if (fonts.TryGetValue(chain, out var cached) && cached != null) return cached;
            var found = chain.Split(',').Select(n => Resolve(n.Trim())).Where(f => f != null).ToList();
            if (found.Count == 0) return fonts[chain] = null;
            found[0].fallbackFontAssetTable = found.Skip(1).ToList();
            // ui-style.md 4-8: without a bold face of its own a font fakes one by swelling the strokes. Index 7 is weight 700.
            if (key != "font.hand") found[0].fontWeightTable[7].regularTypeface = Bold();
            return fonts[chain] = found[0];
        }

        // A text puts the letters its font has not drawn yet into the atlas one by one, 0.5 ms each, and a window stood still for 0.15 s when it first opened.
        // Eight together take a third of that, so the main menu puts the syllables in, eight a frame. Not Latin: put in this way it has no kerning.
        public static IEnumerator DrawSyllables()
        {
            var all = Loc.Syllables();
            var faces = new[] { OsFont("font.body"), OsFont("font.display"), Bold() };
            for (var i = 0; i < all.Length; i += 8)
            {
                foreach (var f in faces) f.TryAddCharacters(all.Substring(i, Mathf.Min(8, all.Length - i)));
                yield return null;
            }
        }

        // Its own copy: the display chain starts with the same file, and a font that is its own bold face loops.
        static FontAsset Bold() => fonts.TryGetValue("bold", out var f) && f != null ? f : fonts["bold"] = Resolve("SourceHanSerifK-Heavy");

        // One variable file holds every weight of the serif. The face index names the weight in its upper half, and the only maker that takes both a Font and a face index is not public.
        static FontAsset Serif(int weight) => (FontAsset)typeof(FontAsset).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .First(m => m.Name == "CreateFontAsset" && m.GetParameters().Length == 9 && m.GetParameters()[0].ParameterType == typeof(Font))
            .Invoke(null, new object[] { Resources.Load<Font>("Fonts/SourceHanSerifK-VF"), weight << 16, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true });

        static FontAsset Resolve(string name)
        {
            if (name == "SourceHanSerifK-Bold") return Serif(6);
            if (name == "SourceHanSerifK-Heavy") return Serif(7);
            var bundled = Resources.Load<Font>("Fonts/" + name);
            if (bundled != null) return FontAsset.CreateFontAsset(bundled);
            if (!Font.GetOSInstalledFontNames().Contains(name)) return null;
            // By name works for static faces (Malgun Gothic); variable fonts (NotoSerifKR-VF) only load from their file.
            var byName = FontAsset.CreateFontAsset(name, "Regular");
            if (byName != null) return byName;
            var file = Font.GetPathsToOSFonts()
                .Where(p => System.IO.Path.GetFileNameWithoutExtension(p).Replace(" ", "").StartsWith(name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => System.IO.Path.GetFileNameWithoutExtension(p).Length).FirstOrDefault();
            return file == null ? null : FontAsset.CreateFontAsset(new Font(file));
        }
    }
}
