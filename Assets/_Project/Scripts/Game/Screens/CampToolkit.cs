using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/stage-select.md 2, 3 and docs/ui/upgrade.md 3-6 on UI Toolkit. Layout is Assets/_Project/UI/Camp.uxml/.uss;
    // Build wires the fixed controls once, Fill redraws what the CampNav state shows. Every input goes out as a CampKey.
    public sealed class CampToolkit
    {
        const string Cancel = "ICON_DarkFantasyMenus_Menu_Cancel_01_Clean", Break = "Component_DarkFantasyMenus_Section_Break_02";

        public readonly UIDocument Doc;
        readonly ArtCatalog art;
        readonly VisualElement root;
        readonly Label tip;
        readonly Action<CampInput> send;

        public VisualElement Root => root;

        // unit-detail.md 2: a unit type asked for from the stage roster or the barracks; HoverKind is the roster row under the pointer.
        public Action<string> Detail;
        public string HoverKind { get; private set; }
        string barracksKind;

        CampToolkit(UIDocument doc, ArtCatalog art, Action<CampInput> send)
        {
            Doc = doc;
            this.art = art;
            this.send = send;
            root = doc.rootVisualElement.Q("camp");
            tip = root.Q<Label>("tip");
        }

        public static CampToolkit Build(Transform host, ArtCatalog art, Func<CampKey, CampInput> input, Action<CampInput> send)
        {
            var doc = ToolkitKit.Document(host, "Camp (UI Toolkit)", ToolkitKit.Shared(art.panel), art.campDocument);
            var ui = new CampToolkit(doc, art, send);
            var r = ui.root;
            Tag(r.Q("menu"), art, Kit.Icon.Home, () => send(input(CampKey.Menu)));
            r.Q<Label>("menu-text").text = Loc.T("camp.menu");
            r.Q<Label>("title").text = Loc.T("camp.expedition");
            Tag(r.Q("barracks"), art, Kit.Icon.Up, () => send(input(CampKey.Barracks)));
            r.Q<Label>("barracks-text").text = Loc.T("camp.barracksName");
            Tag(r.Q("face"), art, Kit.Icon.Flag, () => send(input(CampKey.Face)));
            var floors = r.Q("floors");
            foreach (var floor in CampNav.CastleFloors)
            {
                var button = ToolkitKit.E(floors, "tag floor", true);
                button.name = "floor-" + floor;
                ToolkitKit.Pic(button, art, Kit.Icon.Lock, Ui.Muted, "floor-lock");
                ToolkitKit.L(button, Loc.T("camp.floor" + floor), "semi");
                ToolkitKit.Click(button, () => send(CampInput.Floor(floor, Time.unscaledTime)));
            }
            ToolkitKit.Click(r.Q("info-close"), () => send(input(CampKey.Close)));
            ToolkitKit.Click(r.Q("info-march"), () => send(input(CampKey.Enter)));
            ui.Wire(r.Q("bk-close"), BtnKind.Ghost, () => send(input(CampKey.Close)));
            ToolkitKit.Picture(r.Q("bk-close").Q(className: "icon"), art.Ui(Cancel));
            foreach (var close in new[] { r.Q("info-close"), r.Q("bk-close") }) ToolkitKit.Tip(close, Loc.T("camp.toMap"), ui.tip, 300);
            Dress(r);
            ToolkitKit.Frame(r.Q("barracks-panel"), art, Ui.Steel);
            ToolkitKit.Prefab(r.Q("bk-break"), art.UiPrefab(Break), Ui.Line);
            ToolkitKit.Picture(r.Q(className: "bk-icon"), art.Ui(Kit.Icon.Up), Ui.Steel);
            var info = r.Q("bk-info");
            ToolkitKit.Picture(info.Q(className: "icon"), art.Ui(Kit.Icon.Rules));
            UiSound.Add(info);
            info.RegisterCallback<ClickEvent>(_ => { if (!info.ClassListContains("disabled")) ui.Detail?.Invoke(ui.barracksKind); });
            ToolkitKit.Tip(info, Loc.T("detail.open"), ui.tip, 300);
            ToolkitKit.Frame(r.Q("buy-box"), art, Ui.Steel);
            ui.Wire(r.Q("buy-cancel"), BtnKind.Normal, () => send(input(CampKey.Close)));
            ui.Wire(r.Q("buy-ok"), BtnKind.Primary, () => send(input(CampKey.Enter)));
            var veil = r.Q("buy-dialog");
            veil.RegisterCallback<ClickEvent>(e => { if (e.target == veil) send(input(CampKey.Close)); });
            return ui;
        }

        static void Tag(VisualElement tag, ArtCatalog art, string icon, Action click)
        {
            ToolkitKit.Picture(tag.Q(className: "icon"), art.Ui(icon));
            ToolkitKit.Click(tag, click);
        }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        CampLayer? shown;

        public void Fill(Campaign c, CampNav nav)
        {
            if (shown.HasValue && shown != nav.Layer) { Leave(PanelOf(shown.Value)); Enter(PanelOf(nav.Layer)); }
            shown = nav.Layer;
            if (nav.Layer != CampLayer.Barracks) shownGold = -1f;
            root.EnableInClassList("l-map", nav.Layer == CampLayer.Map);
            root.EnableInClassList("l-info", nav.Layer == CampLayer.Info);
            root.EnableInClassList("l-barracks", nav.Layer == CampLayer.Barracks);
            tip.style.display = DisplayStyle.None;
            root.Q<Label>("count").text = Loc.T("camp.clearedCount", Campaign.Stages.Length, Campaign.Stages.Count(c.IsCleared));

            var barracks = root.Q("barracks");
            barracks.EnableInClassList("on", nav.Barracks);
            var buyable = CampNav.Affordable(c);
            var upgradable = root.Q<Label>("upgradable");
            upgradable.text = Loc.T("camp.upgradable", buyable);
            Show(upgradable, buyable > 0);
            SetTip(barracks, buyable > 0 ? Loc.T("camp.affordable", buyable) : null);

            var face = root.Q("face");
            Show(face, nav.Layer == CampLayer.Map && c.StageOpen(CampNav.CastleFrom));
            var toCastle = nav.Face == CampFace.Road;
            root.Q<Label>("face-text").text = Loc.T(toCastle ? "camp.toCastle" : "camp.toRoad");
            ToolkitKit.Picture(face.Q(className: "icon"), art.Ui(toCastle ? Kit.Icon.Boss : Kit.Icon.Flag));
            var floors = root.Q("floors");
            var showFloors = nav.Layer == CampLayer.Map && nav.Face == CampFace.Castle;
            Show(floors, showFloors);
            if (showFloors)
            {
                foreach (var floor in CampNav.CastleFloors)
                {
                    var button = floors.Q("floor-" + floor);
                    var stage = CampNav.DefaultStage(c, CampFace.Castle, floor);
                    var locked = stage < 0 || !c.StageOpen(stage);
                    button.EnableInClassList("on", floor == nav.Floor);
                    button.EnableInClassList("locked", locked);
                    SetTip(button, locked ? Loc.T("camp.floorPreview") : null);
                }
            }

            if (nav.Layer == CampLayer.Info) Info(c, nav.Stage);
            if (nav.Layer == CampLayer.Barracks) Barracks(c, nav);
            Dialog(nav);
            ToolkitKit.UseFonts(root);
        }

        string asking;

        // upgrade.md 6-1: buttons and veil are wired once in Build.
        void Dialog(CampNav nav)
        {
            var up = GameData.Upgrades.FirstOrDefault(u => u.Id == nav.BuyArmed);
            root.EnableInClassList("asking", up != null);
            if (up != null && asking != up.Id) Enter(root.Q("buy-box"));
            asking = up?.Id;
            if (up == null) return;
            root.Q<Label>("buy-name").text = Loc.Text(up.Name);
            root.Q<Label>("buy-ask").text = Loc.T("camp.buyAsk");
            root.Q<Label>("buy-warn").text = Loc.T("camp.buyWarn", Loc.Text(GameData.Type(up.Unit).Name));
            var price = root.Q("buy-price");
            price.Clear();
            ToolkitKit.Value(price, art, Kit.Icon.Gold, up.Cost.ToString(), Ui.Candle, Ui.Candle);
            root.Q("buy-cancel").Q<Label>(className: "btn-text").text = Loc.T("camp.cancel");
            root.Q("buy-ok").Q<Label>(className: "btn-text").text = Loc.T("camp.buy");
        }

        VisualElement PanelOf(CampLayer layer) => layer == CampLayer.Info ? root.Q("info") : layer == CampLayer.Barracks ? root.Q("barracks-panel") : null;

        // ui-style.md 12 / stage-select.md 5-1: panels fade in rising 8 px and fade out over 0.15 s (USS transition on .panel).
        static void Enter(VisualElement p)
        {
            if (p == null) return;
            p.RemoveFromClassList("leave");
            p.SetEnabled(true);
            p.AddToClassList("enter");
            Fx.Later(p, () => p.RemoveFromClassList("enter"));
        }

        static void Leave(VisualElement p)
        {
            if (p == null) return;
            p.SetEnabled(false);
            p.AddToClassList("leave");
            p.schedule.Execute(() => { p.RemoveFromClassList("leave"); p.SetEnabled(true); }).StartingIn(150);
        }

        // stage-select.md 3-2.
        void Info(Campaign c, int i)
        {
            var s = Campaign.Stages[i];
            var clear = c.IsCleared(s);
            var bonusGot = c.BonusDone.Contains(s.Id);
            string Got(string text, bool got) => got ? text + " · " + Loc.T("camp.got") : text;
            root.Q("info").EnableInClassList("last", i == Campaign.Stages.Length - 1);
            root.Q<Label>("info-no").text = Loc.Text(s.Label);
            var doc = root.Q<Label>("info-doc");
            doc.text = Loc.T("camp.orderTitle");
            doc.style.fontSize = 35f * ToolkitKit.HandScale;

            var name = root.Q<Label>("info-name");
            name.text = Loc.Text(s.Title);
            ToolkitKit.FitWidth(name, 120f * ToolkitKit.HandScale, 56f, 490f);
            SetTip(name, Loc.Text(s.Brief));

            Line(root.Q("info-goal"), s.Goal == Goal.Defense ? Kit.Icon.Home : s.Goal == Goal.Escort ? Kit.Icon.Flag : Kit.Icon.Boss, Loc.Text(s.Objective), 28f, 20f, 388f, clear, Loc.T("camp.objective"));
            Line(root.Q("info-bonus"), Kit.Icon.Star, Loc.Text(s.Bonus.Text), 22f, 18f, 288f, bonusGot, Got(Loc.T("camp.bonusGoal"), bonusGot));
            root.Q<Label>("info-bonus-gold").text = Loc.T("camp.gold") + " +" + s.Bonus.Gold;

            var foes = s.Foes;
            var stats = root.Q("info-stats");
            stats.Clear();
            stats.EnableInClassList("four", s.Silver > 0);
            Stat(stats, "first", Kit.Icon.Pop, Loc.T("battle.pop"), s.Pop.ToString(), Loc.T("battle.pop"));
            if (s.Silver > 0) Stat(stats, "after", Kit.Icon.Silver, Loc.T("battle.silver"), s.Silver.ToString(), Loc.T("battle.silver"));
            Stat(stats, "after enemies", Kit.Icon.Skulls, Loc.T("camp.enemies"), foes.Sum(f => f.count).ToString(), Kit.EnemyList(s));
            Stat(stats, clear ? "after reward got" : "after reward", Kit.Icon.Gold, Loc.T("camp.clearReward"), clear ? Loc.T("camp.got") : "+" + s.Reward, Got(Loc.T("camp.rewardClear", s.Reward), clear));

            var list = root.Q("info-foes");
            list.Clear();
            list.EnableInClassList("tight", foes.Length >= 7);
            var columns = new[] { ToolkitKit.E(list, "foe-col"), ToolkitKit.E(list, "foe-col right") };
            for (var n = 0; n < foes.Length; n++)
            {
                var (kind, count) = foes[n];
                var boss = kind == EnemyType.Vampire;
                var look = art.Icon(kind);
                var cell = ToolkitKit.E(columns[n % 2], "foe");
                ToolkitKit.Picture(ToolkitKit.E(cell, "icon"), art.Ui(boss ? Kit.Icon.Boss : string.IsNullOrEmpty(look) ? Kit.Icon.Skulls : look));
                var text = ToolkitKit.E(cell);
                ToolkitKit.L(text, "×" + count, "foe-count display");
                ToolkitKit.L(text, Loc.Text(boss ? s.BossName : GameData.Minion(kind).Name), "foe-name semi");
            }

            var unlocks = Campaign.UnlocksAt(i);
            Show(root.Q("info-roster-dots"), unlocks.Length > 0);
            var roster = root.Q("info-roster");
            roster.Clear();
            HoverKind = null;
            if (unlocks.Length > 0) ToolkitKit.L(roster, Loc.T("camp.roster"), "unlocks-name semi");
            foreach (var k in unlocks)
            {
                var t = GameData.Type(k);
                var cell = ToolkitKit.E(roster, "unlock", true);
                ToolkitKit.Picture(ToolkitKit.E(cell, "icon"), art.Ui(art.Icon(k)));
                ToolkitKit.L(cell, Loc.Text(t.Name), "display");
                SetTip(cell, Loc.T("camp.new", t.Name));
                UiSound.Add(cell);
                cell.RegisterCallback<ClickEvent>(_ => Detail?.Invoke(k));
                cell.RegisterCallback<PointerEnterEvent>(_ => HoverKind = k);
                cell.RegisterCallback<PointerLeaveEvent>(_ => { if (HoverKind == k) HoverKind = null; });
            }

            // ui-style.md 6 btn.seal: two words take two lines.
            var march = Loc.T(clear ? "camp.marchAgain" : "camp.march").Split(new[] { ' ' }, 2);
            root.Q<Label>("march-1").text = march[0];
            var second = root.Q<Label>("march-2");
            Show(second, march.Length > 1);
            second.text = march.Length > 1 ? march[1] : "";
            SetTip(root.Q("info-march"), clear ? Loc.T(bonusGot ? "camp.allClaimed" : "camp.replayNote") : null);
        }

        void Line(VisualElement line, string icon, string text, float size, float min, float width, bool done, string tipText)
        {
            ToolkitKit.Picture(line.Q(className: "icon"), art.Ui(icon));
            var l = line.Q<Label>(className: "line-text");
            l.text = text;
            ToolkitKit.FitWidth(l, size, min, width);
            var mark = line.Q(className: "mark");
            mark.EnableInClassList("done", done);
            mark.MarkDirtyRepaint();
            SetTip(line, tipText);
        }

        void Stat(VisualElement row, string classes, string icon, string name, string value, string tipText)
        {
            var cell = ToolkitKit.E(row, "stat " + classes, true);
            ToolkitKit.L(cell, name, "stat-name semi");
            var line = ToolkitKit.E(cell, "stat-row");
            ToolkitKit.Picture(ToolkitKit.E(line, "icon"), art.Ui(icon));
            ToolkitKit.L(line, value, "display");
            ToolkitKit.Tip(cell, tipText, tip, 300);
        }

        static Texture2D sideFade, bandFade, lineFade;

        // The panel blends in linear light, so this is the alpha that looks like the spec's a (ui-style.md 5-2 5). FadeTexture squares what it gets.
        static float Seen(float a) => Mathf.Sqrt(1f - Mathf.Pow(1f - a, 2.2f));

        // The parts of the order sheet no picture or USS can draw: the shades (stage-select.md 3-1 3), the row tint, the boxes and the dotted lines (3-2).
        static void Dress(VisualElement r)
        {
            void Fade(VisualElement e, Texture2D fade, Color tint)
            {
                e.style.backgroundImage = new StyleBackground(fade);
                e.style.unityBackgroundImageTintColor = tint;
            }
            Fade(r.Q("side"), sideFade ??= ToolkitKit.FadeTexture(64, (u, _) => Seen(0.86f * Mathf.InverseLerp(0f, 430f / 1240f, u))), Ui.Rgb(0x09080c));
            bandFade ??= ToolkitKit.FadeTexture(64, (_, v) => Seen(0.6f * v));
            foreach (var band in r.Query(className: "band").ToList()) Fade(band, bandFade, Ui.Rgb(0x090a10));
            // 13% seen: brown over paper is not black, and works out at 0.2.
            lineFade ??= ToolkitKit.FadeTexture(64, (u, _) => Mathf.Sqrt(Mathf.InverseLerp(0.3f, 1f, u)));
            foreach (var line in r.Query(className: "line").ToList()) Fade(line, lineFade, Ui.Alpha(Ui.Rgb(0x4a2e18), 0.2f));
            foreach (var mark in r.Query(className: "mark").ToList()) mark.generateVisualContent += Mark;
            foreach (var dots in r.Query(className: "dots").ToList()) dots.generateVisualContent += Dots;
        }

        // The battle report's box, with its brush tick once .done.
        static void Mark(MeshGenerationContext c)
        {
            var p = c.painter2D;
            void Path(float width, Color color, params float[] xy)
            {
                p.lineWidth = width;
                p.strokeColor = color;
                p.BeginPath();
                p.MoveTo(new Vector2(xy[0], xy[1]));
                for (var i = 2; i < xy.Length; i += 2) p.LineTo(new Vector2(xy[i], xy[i + 1]));
            }
            Path(2.6f, Ui.Alpha(ReportPaper.Ink, 0.85f), 3f, 4f, 31f, 2f, 32f, 31f, 4f, 32f);
            p.ClosePath();
            p.Stroke();
            if (!c.visualElement.ClassListContains("done")) return;
            p.lineCap = LineCap.Round;
            Path(6f, ReportPaper.Blood, -1f, 17f, 12f, 29f, 36f, 0f);
            p.Stroke();
        }

        static void Dots(MeshGenerationContext c)
        {
            var p = c.painter2D;
            p.lineWidth = 2f;
            p.strokeColor = Ui.Alpha(ReportPaper.Ink, 0.55f);
            p.BeginPath();
            for (var x = 0f; x < c.visualElement.contentRect.width; x += 4f)
            {
                p.MoveTo(new Vector2(x, 1f));
                p.LineTo(new Vector2(x + 2f, 1f));
            }
            p.Stroke();
        }

        void Barracks(Campaign c, CampNav nav)
        {
            var panel = root.Q("barracks-panel");
            var name = panel.Q<Label>("bk-name");
            name.text = Loc.T("camp.barracksName");
            var anyOpen = GameData.Types.Any(t => c.UpgradesOpen(t.Key));
            SetTip(name, Loc.T(anyOpen ? "camp.barracksHelp" : "camp.noUpgrades") + "\n" + Loc.T("camp.branchRule"));
            var gold = panel.Q("bk-gold");
            gold.Clear();
            RollGold(ToolkitKit.Value(gold, art, Kit.Icon.Gold, "", Ui.Candle, Ui.Candle, Loc.T("camp.gold"), tip).Q<Label>(className: "value-text"), c.Gold);

            var tabs = panel.Q("bk-tabs");
            tabs.Clear();
            var types = GameData.Types;
            string LockedBy(UnitType t) => Loc.T("camp.lockedBy", Loc.Text(Campaign.Stages[Mathf.Clamp(t.UnlockAt - 1, 0, Campaign.Stages.Length - 1)].Title));
            for (var i = 0; i < types.Length; i++)
            {
                var t = types[i];
                var state = CampNav.TabOf(c, t.Key);
                var chip = ToolkitKit.Chip(tabs, art, nav.Tab == i ? Ui.Steel : state == TabState.Open ? Ui.SteelDim : Ui.Line,
                    art.Ui(state == TabState.Hidden ? Kit.Icon.Lock : art.Icon(t.Key)), state == TabState.Open ? Ui.Steel : Ui.Dim, state == TabState.Hidden ? 28f : 36f);
                chip.EnableInClassList("on", nav.Tab == i);
                if (state == TabState.Locked) ToolkitKit.Pic(chip, art, Kit.Icon.Lock, Ui.Dim, "tab-lock");
                if (CampNav.Affordable(c, t.Key) > 0) ToolkitKit.E(chip, "tab-dot");
                SetTip(chip, state == TabState.Open ? Loc.Text(t.Name) : LockedBy(t));
                var index = i;
                UiSound.Add(chip);
                chip.RegisterCallback<ClickEvent>(_ => send(CampInput.Tab(index, Time.unscaledTime)));
            }

            var sel = Mathf.Clamp(nav.Tab, 0, types.Length - 1);
            var kind = types[sel].Key;
            var tabState = CampNav.TabOf(c, kind);
            barracksKind = tabState == TabState.Hidden ? null : kind;
            panel.Q("bk-info").EnableInClassList("disabled", barracksKind == null);
            var unit = panel.Q("bk-unit");
            ToolkitKit.Picture(unit.Q(className: "bk-unit-icon"), art.Ui(art.Icon(kind)), Ui.Steel);
            unit.Q<Label>().text = Loc.Text(types[sel].Name);
            var cost = unit.Q("bk-cost");
            cost.Clear();
            ToolkitKit.Value(cost, art, Kit.Icon.Pop, types[sel].Pop.ToString(), Ui.Candle, Ui.Bone, Loc.T("battle.pop"), tip);
            if (types[sel].Silver > 0) ToolkitKit.Value(cost, art, Kit.Icon.Silver, types[sel].Silver.ToString(), Ui.Candle, Ui.Bone, Loc.T("battle.silver"), tip);
            var stats = panel.Q("bk-stats");
            var now = Battle.Preview(kind, c.Upgrades);
            Stats(stats, now, null);

            var lockedBy = LockedBy(types[sel]);

            var ups = panel.Q<ScrollView>("bk-ups");
            ups.Clear();
            foreach (var up in GameData.Branches(kind))
            {
                var own = c.Owns(up);
                var row = ToolkitKit.E(ups, "up", true);
                row.EnableInClassList("owned", own);
                ToolkitKit.Frame(row, art, Ui.Steel);
                if (own) ToolkitKit.Picture(row.Q(className: "panel-frame"), art.Ui(ToolkitKit.FrameBox), Color.Lerp(Color.white, Ui.Candle, 0.6f));
                SetTip(row, Loc.T(up.Inherit ? "camp.inherit" : "camp.noInherit"));
                // upgrade.md 5-1: the fang alone was missed, so an inherited upgrade also gets a spawn strip and tag.
                if (up.Inherit) ToolkitKit.E(row, "up-strip").style.backgroundColor = Ui.Spawn;
                var head = ToolkitKit.E(row, "up-name");
                if (up.Inherit) ToolkitKit.Pic(head, art, Kit.Icon.Fang, Ui.Spawn, "up-fang");
                ToolkitKit.L(head, Loc.Text(up.Name));
                if (up.Inherit) ToolkitKit.L(head, Loc.T("camp.inheritTag"), "up-tag", Ui.Spawn);
                if (own) ToolkitKit.L(row, "✓", "up-owned");
                var effect = Effect(kind, up, c.Upgrades);
                ToolkitKit.L(row, effect ?? Loc.Text(up.Desc), effect != null ? "up-desc up-change" : "up-desc");
                if (own) continue;
                var act = ToolkitKit.E(row, "up-act");
                if (tabState != TabState.Open)
                {
                    SetTip(ToolkitKit.Pic(act, art, Kit.Icon.Lock, Ui.Dim, "up-lock"), lockedBy);
                    continue;
                }
                var can = c.CanBuy(up);
                SetTip(ToolkitKit.Value(ToolkitKit.E(row, "up-price"), art, Kit.Icon.Gold, up.Cost.ToString(), Ui.Candle, can ? Ui.Candle : Ui.Blood),
                    can ? null : Loc.T("camp.needGold", c.Gold, up.Cost));
                var id = up.Id;
                var b = ToolkitKit.Btn(act, art, Loc.T("camp.upgrade"), can ? BtnKind.Primary : BtnKind.Normal, () => send(CampInput.Buy(id, Time.unscaledTime)), can);
                if (!can) SetTip(b, Loc.T("camp.needGold", c.Gold, up.Cost));
                var next = Battle.Preview(kind, c.Upgrades.Append(up.Id));
                row.RegisterCallback<PointerEnterEvent>(_ => Stats(stats, now, next));
                row.RegisterCallback<PointerLeaveEvent>(_ => Stats(stats, now, null));
            }
            // USS has no :last-child; the gap belongs only between rows, or three rows overflow the 480 viewport by 12.
            if (ups.contentContainer.childCount > 0) ups.contentContainer[ups.contentContainer.childCount - 1].style.marginBottom = 0;
        }

        const float GoldRollSeconds = 0.8f;
        float shownGold = -1f;

        // upgrade.md 6-3: spent gold counts down to the new total; a gain or the first look shows at once. Fill may rebuild the label mid-roll.
        void RollGold(Label l, int to)
        {
            if (shownGold < 0f || shownGold <= to) shownGold = to;
            l.text = Mathf.RoundToInt(shownGold).ToString();
            if (shownGold == to) return;
            var from = shownGold;
            var start = Time.unscaledTime;
            l.schedule.Execute(() =>
            {
                var t = Mathf.Clamp01((Time.unscaledTime - start) / GoldRollSeconds);
                shownGold = Mathf.Lerp(from, to, 1f - (1f - t) * (1f - t));
                l.text = Mathf.RoundToInt(shownGold).ToString();
            }).Every(16).Until(() => shownGold <= to);
        }

        // upgrade.md 5-2: a stat upgrade reads as before → after; a skill upgrade (null here) keeps its sentence.
        public static string Effect(string kind, Upgrade up, System.Collections.Generic.IEnumerable<string> owned)
        {
            if (up.Ability != Ability.None) return null;
            var others = owned.Where(id => id != up.Id).ToList();
            var a = Battle.Preview(kind, others);
            var b = Battle.Preview(kind, others.Append(up.Id));
            var parts = new System.Collections.Generic.List<string>();
            void Part(string key, int from, int to) { if (from != to) parts.Add(Loc.T(key) + " " + from + " → " + to); }
            Part("unit.card.hp", a.MaxHp, b.MaxHp);
            Part("unit.card.atk", a.Atk, b.Atk);
            Part("detail.bane", a.Bane, b.Bane);
            Part("unit.card.def", a.Def, b.Def);
            Part("unit.card.mov", a.Mov, b.Mov);
            Part("unit.card.rng", a.Rng, b.Rng);
            Part("skill.mend", a.Heal, b.Heal);
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }

        // upgrade.md 3 stat row; with a hovered branch (5-5) the numbers it would change turn light.
        void Stats(VisualElement stats, Unit u, Unit next)
        {
            stats.Clear();
            void Cell(string icon, string value, string nextValue, string label)
            {
                var changed = nextValue != null && nextValue != value;
                ToolkitKit.Value(stats, art, icon, changed ? nextValue : value, Ui.Steel, changed ? Ui.Candle : Ui.Bone, label, tip);
            }
            Cell(Kit.Icon.Hp, u.Hp.ToString(), next?.Hp.ToString(), Loc.T("unit.card.hp"));
            Cell(Kit.Icon.Atk, BattleScreen.Atk(u), next != null ? BattleScreen.Atk(next) : null, Loc.T("unit.card.atk"));
            Cell(Kit.Icon.Def, u.Def.ToString(), next?.Def.ToString(), Loc.T("unit.card.def"));
            Cell(Kit.Icon.Mov, u.Mov.ToString(), next?.Mov.ToString(), Loc.T("unit.card.mov"));
            Cell(Kit.Icon.Rng, u.Rng.ToString(), next?.Rng.ToString(), Loc.T("unit.card.rng"));
            if (u.Heal > 0 || next?.Heal > 0) Cell(Kit.Icon.Heal, u.Heal.ToString(), next?.Heal.ToString(), Loc.T("skill.mend"));
        }

        void Wire(VisualElement b, BtnKind kind, Action click)
        {
            ToolkitKit.Style(b, art, kind);
            ToolkitKit.Click(b, click);
        }

        // Fill runs again on every state change, so a fixed element binds its tooltip once and reads the text from userData.
        void SetTip(VisualElement e, string text)
        {
            if (!(e.userData is TipText t))
            {
                t = new TipText();
                e.userData = t;
                ToolkitKit.Tip(e, () => t.Text, tip, 400);
            }
            t.Text = text;
        }

        sealed class TipText { public string Text; }
    }
}
