using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/stage-select.md 4: region markers are screen UI pinned to the map's 3D points. Built once; Fill sets the state classes (Camp.uss .marker), each frame only moves them.
    // After CinemachineBrain (LateUpdate) has placed the camera, so markers never trail it by a frame.
    [DefaultExecutionOrder(1000)]
    public sealed class CampMarkers : MonoBehaviour
    {
        sealed class Marker
        {
            public VisualElement Root, Badge, Star, Ripple;
            public Label Number;
            public bool Open, Pulse;
        }

        static Texture2D glow;

        Marker[] markers;
        CampaignMapView map;
        VisualElement layer;
        Rect empty;
        CampLayer shownLayer;
        int focus;
        CampFloor floor;
        readonly Motion motion = new Motion();

        public static CampMarkers Build(Transform host, VisualElement layer, ArtCatalog art, CampaignMapView map, Action<int> pick)
        {
            var view = host.gameObject.AddComponent<CampMarkers>();
            view.map = map;
            view.layer = layer;
            view.markers = new Marker[Campaign.Stages.Length];
            // 45% at the badge fading to nothing at the rim. Light adds in linear space, so the seen a needs a^2.2; FadeTexture squares what it gets.
            glow ??= ToolkitKit.FadeTexture(170, (u, v) => Mathf.Pow(0.45f * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 85f, 170f * new Vector2(u - 0.5f, v - 0.5f).magnitude))), 1.1f));
            for (var i = 0; i < view.markers.Length; i++)
            {
                var m = new Marker { Root = ToolkitKit.E(layer, i == view.markers.Length - 1 ? "marker last" : "marker", true) };
                m.Root.name = "Marker " + (i + 1);
                var light = ToolkitKit.E(m.Root, "marker-glow");
                light.style.backgroundImage = new StyleBackground(glow);
                light.style.unityBackgroundImageTintColor = Ui.Rgb(0xffd682);
                m.Ripple = ToolkitKit.E(m.Root, "ripple");
                m.Badge = ToolkitKit.E(m.Root, "marker-badge");
                m.Number = ToolkitKit.L(m.Badge, (i + 1).ToString(), "display");
                ToolkitKit.Icon(m.Star = ToolkitKit.E(m.Root, "marker-star"), art, Kit.Icon.Star);
                ToolkitKit.L(m.Root, Loc.Text(Campaign.Stages[i].Title), "marker-name semi");
                var index = i;
                ToolkitKit.Click(m.Root, () => pick(index));
                view.markers[i] = m;
            }
            return view;
        }

        // empty is in normalized viewport units (stage-select.md 2-3).
        public void Fill(Campaign c, CampNav nav, Rect empty)
        {
            shownLayer = nav.Layer;
            focus = nav.Stage;
            this.empty = empty;
            var stayed = floor == nav.Floor;
            floor = nav.Floor;
            motion.Next();
            var shown = 0;
            for (var i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                var s = Campaign.Stages[i];
                var clear = c.IsCleared(s);
                var picked = nav.Layer == CampLayer.Info && i == focus;
                m.Open = c.StageOpen(i);
                m.Pulse = m.Open && !clear;
                if (!m.Pulse) Border(m.Badge, StyleKeyword.Null);
                m.Root.EnableInClassList("cleared", clear);
                m.Root.EnableInClassList("bonus", c.BonusDone.Contains(s.Id));
                m.Root.EnableInClassList("picked", picked);
                m.Number.EnableInClassList("extra", picked);
                m.Root.EnableInClassList("focused", nav.Layer == CampLayer.Map && i == focus);
                // ui-style.md 12-4: in stage order, on coming to this map and on turning it over.
                if (!m.Open || nav.Layer == CampLayer.Barracks || CampNav.FloorOf(i) != floor) continue;
                var after = 0.03f * shown++;
                motion.In(m.Badge, "badge " + i, Fx.Pop, 0.16f, after);
                motion.In(m.Star, "star " + i, Fx.Pop, 0.16f, after + 0.06f);
                if (i == focus) motion.In(m.Ripple, "here", Fx.Ripple, 0.5f, after, floor);
                if (i == focus) motion.Change(m.Ripple, "focus", i, stayed ? Fx.Ripple : null, 0.5f);
                if (picked) motion.In(m.Ripple, "picked", Fx.Ripple, 0.5f, 0f, i);
            }
            LateUpdate();
        }

        static void Border(VisualElement e, StyleColor c)
        {
            e.style.borderTopColor = c;
            e.style.borderRightColor = c;
            e.style.borderBottomColor = c;
            e.style.borderLeftColor = c;
        }

        void LateUpdate()
        {
            if (markers == null || map == null) return;
            var size = ToolkitKit.PanelSize();
            var pulse = Fx.Bright(Ui.Bone, Fx.PulseK());
            for (var i = 0; i < markers.Length; i++)
            {
                var m = markers[i];
                var p = shownLayer == CampLayer.Barracks || CampNav.FloorOf(i) != floor ? null : map.ScreenPoint(i);
                var show = m.Open && p.HasValue && empty.Contains(p.Value);
                m.Root.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) continue;
                m.Root.style.left = p.Value.x * size.x;
                m.Root.style.top = (1f - p.Value.y) * size.y;
                if (m.Pulse) Border(m.Badge, pulse);
            }
            // 4-3: far markers (higher on screen) first, hovered/focused/picked on top.
            layer.Sort((a, b) => Rank(Array.FindIndex(markers, x => x.Root == a)).CompareTo(Rank(Array.FindIndex(markers, x => x.Root == b))));
        }

        float Rank(int i)
        {
            var root = markers[i].Root;
            return root.style.top.value.value + (root.hasHoverPseudoState || i == focus ? 10000f : 0f);
        }
    }
}
