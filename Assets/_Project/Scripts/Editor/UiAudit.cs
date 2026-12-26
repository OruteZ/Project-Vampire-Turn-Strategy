using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace VampireSpawn.Editor
{
    // Play-mode layout check driven from the CLI (docs/dev/ui-audit.md): what leaves the screen, its own box, or its framed panel. Units are panel px.
    public static class UiAudit
    {
        const float Slack = 2f;
        static readonly string[] Frames = { "card", "panel", "unit", "box", "window", "paper", "mat-night", "mat-page", "mat-black", "mat-card", "mat-plank", "mat-board", "mat-slot" };

        public static string Resize(int width, int height)
        {
            PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, "audit");
            return width + "x" + height;
        }

        // Hover cards open only under the pointer; the sweep moves the simulated pointer here (screen px, origin bottom-left).
        public static string HexOnScreen(int col, int row)
        {
            var bv = Object.FindFirstObjectByType<VampireSpawn.Game.BoardView>();
            var p = bv.viewCamera.WorldToScreenPoint(bv.HexToWorld(new Core.Hex(col, row)));
            return "move " + Mathf.RoundToInt(p.x) + " " + Mathf.RoundToInt(p.y);
        }

        public static bool Has(string namePrefix) => Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
            .Any(d => d.rootVisualElement != null && d.rootVisualElement.Query<VisualElement>().ToList().Any(e => e.name.StartsWith(namePrefix) && !Hidden(e)));

        public static string Report()
        {
            var found = new List<string>();
            foreach (var doc in Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)) Toolkit(doc, found);
            var board = Object.FindFirstObjectByType<VampireSpawn.Game.BoardView>();
            // A long board is scrolled by the player (stages.md 2-1), so only a board shown whole is checked for cropping, and not beside the result, which moves it aside (battle-hud.md 5-1).
            var over = Object.FindFirstObjectByType<VampireSpawn.Game.Screens.BattleFlow>();
            if (board != null && board.Board != null && (over == null || !over.OverShown) && board.Board.Rows <= VampireSpawn.Game.BoardView.WholeRows && board.viewCamera != null && board.viewCamera.targetTexture == null)
            {
                var b = board.Board;
                foreach (var h in new[] { new Core.Hex(0, 0), new Core.Hex(b.Cols - 1, 0), new Core.Hex(0, b.Rows - 1), new Core.Hex(b.Cols - 1, b.Rows - 1) })
                {
                    // The hex's outer edge, not its centre: the old crop cut edge hexes in half.
                    var side = h.Col == 0 ? -1f : 1f;
                    var v = board.viewCamera.WorldToViewportPoint(board.HexToWorld(h) + Vector3.right * side * board.art.hexSize);
                    var fr = board.Frame; if (v.x < fr.xMin - 0.005f || v.x > fr.xMax + 0.005f || v.y < fr.yMin - 0.005f || v.y > fr.yMax + 0.005f) found.Add("board-cropped\tBoardView\thex " + h.Col + "," + h.Row + " edge at viewport " + v.x.ToString("0.00") + "," + v.y.ToString("0.00"));
                }
            }
            var sb = new StringBuilder();
            sb.Append(Screen.width).Append('x').Append(Screen.height).Append(" issues=").Append(found.Count).Append('\n');
            foreach (var line in found.Distinct()) sb.Append(line).Append('\n');
            return sb.ToString();
        }

        // Off the panel, text wider than its label, outside its framed box. Ellipsized labels cut on purpose; .decor stands out on purpose; .bleed runs past the screen edge on purpose, and so does anything under .world.
        static void Toolkit(UIDocument doc, List<string> found)
        {
            var root = doc.rootVisualElement;
            if (root == null || root.panel == null) return;
            var screen = root.worldBound;
            foreach (var e in root.Query<VisualElement>().ToList())
            {
                if (Hidden(e) || e.worldBound.width <= 0f || ScrolledAway(e)) continue;
                var label = e as Label;
                var drawn = e.resolvedStyle.backgroundImage.sprite != null || e.resolvedStyle.backgroundImage.texture != null || (label != null && !string.IsNullOrWhiteSpace(label.text));
                if (!drawn) continue;
                var path = Path(e);
                if (!e.ClassListContains("bleed") && !World(e) && Spill(screen, e.worldBound) is var s && s != "") found.Add("off-screen\t" + path + "\t" + s);
                if (label != null && TextSpill(label) is var (kind, how) && kind != null) found.Add(kind + "\t" + path + "\t" + how + " \"" + Clip(label.text) + "\"");
                VisualElement slot = null;
                var scrolled = false;
                for (var p = e.parent; p != null; p = p.parent)
                    if (p.ClassListContains("decor")) break;
                    else if (Frames.Any(p.ClassListContains))
                    {
                        if (Spill(p.worldBound, e.worldBound) is var f && f != "") found.Add("out-of-frame\t" + path + "\t" + f + " frame=" + Name(p));
                        else if (label != null && Spill(p.LocalToWorld(p.contentRect), e.worldBound) is var g && g != "") found.Add("in-padding\t" + path + "\t" + g + " frame=" + Name(p));
                        // Flow content that outgrows its slot stays inside the frame but runs under the next slot (#174). Absolute pieces (ring, key tag) overhang on purpose.
                        if (slot != null && !scrolled && e.resolvedStyle.position != Position.Absolute && slot.worldBound.width > Slack && slot.worldBound.height > Slack && Spill(slot.worldBound, e.worldBound) is var o && o != "") found.Add("out-of-slot\t" + path + "\t" + o + " slot=" + Name(slot));
                        break;
                    }
                    else if (slot == null)
                    {
                        scrolled |= p is ScrollView;
                        if (p.resolvedStyle.position == Position.Absolute) slot = p;
                    }
            }
        }

        // A label's box can sit inside its frame while its text runs past the box, so the frame check alone never sees it (#129).
        static (string, string) TextSpill(Label l)
        {
            var box = l.contentRect;
            var size = l.resolvedStyle.fontSize;
            if (l.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
            {
                var need = l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                if (need.x <= box.width + 4f) return (null, null);
                if (l.resolvedStyle.textOverflow != TextOverflow.Ellipsis) return ("text>box", "R" + (need.x - box.width).ToString("0"));
                // Ellipsis cuts on purpose, but not down to nothing (a long tag squeezed the unit name away, #129).
                return box.width < size * 2f ? ("text-hidden", "w" + box.width.ToString("0")) : (null, null);
            }
            // Only lines the wrap added count: one line taller than a tight box was already accepted (docs/dev/ui-audit.md slack).
            var line = l.MeasureTextSize(l.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined).y;
            var wrapped = l.MeasureTextSize(l.text, box.width + 4f, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y;
            var room = Mathf.Max(box.height, line) + Mathf.Max(4f, size * 0.4f);
            return wrapped > room ? ("text>box", "B" + (wrapped - box.height).ToString("0")) : (null, null);
        }

        static bool Hidden(VisualElement e)
        {
            for (var p = e; p != null; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden || p.resolvedStyle.opacity < 0.02f) return true;
            return false;
        }

        // A row past its scroll view's viewport along the scroll axis is cut by the scroll, not by the layout.
        static bool ScrolledAway(VisualElement e)
        {
            for (var p = e.parent; p != null; p = p.parent)
                if (p is ScrollView v && Spill(v.contentViewport.worldBound, e.worldBound).IndexOfAny(v.mode == ScrollViewMode.Horizontal ? new[] { 'L', 'R' } : new[] { 'T', 'B' }) >= 0) return true;
            return false;
        }

        // Marks pinned to board cells follow the camera and cross the screen edge with it.
        static bool World(VisualElement e) { for (var p = e.parent; p != null; p = p.parent) if (p.ClassListContains("world")) return true; return false; }

        static string Path(VisualElement e)
        {
            var names = new List<string>();
            for (var p = e; p != null && p.parent != null; p = p.parent) names.Add(string.IsNullOrEmpty(p.name) ? p.GetClasses().FirstOrDefault() ?? p.GetType().Name : p.name);
            names.Reverse();
            return string.Join("/", names);
        }

        static string Spill(Rect outer, Rect inner)
        {
            var parts = new List<string>();
            void Add(string side, float px) { if (px > Slack) parts.Add(side + px.ToString("0")); }
            Add("L", outer.xMin - inner.xMin);
            Add("R", inner.xMax - outer.xMax);
            Add("T", outer.yMin - inner.yMin);
            Add("B", inner.yMax - outer.yMax);
            return string.Join(",", parts);
        }

        static string Name(VisualElement e) => string.IsNullOrEmpty(e.name) ? e.GetClasses().FirstOrDefault() : e.name;

        static string Clip(string s) { s = s.Replace("\n", " "); return s.Length > 40 ? s.Substring(0, 40) + "…" : s; }
    }
}
