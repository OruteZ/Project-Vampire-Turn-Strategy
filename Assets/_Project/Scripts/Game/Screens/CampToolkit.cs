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
        const string Ring = ToolkitKit.Ring, RingBack = ToolkitKit.RingBack, Cancel = "ICON_DarkFantasyMenus_Menu_Cancel_01_Clean",
            Break = "Component_DarkFantasyMenus_Section_Break_02", Crest = "Crest_DarkFantasyMenus_Large_01";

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
            ui.Wire(r.Q("menu"), BtnKind.Normal, () => send(input(CampKey.Esc)));
            ToolkitKit.Picture(r.Q("menu").Q(className: "icon"), art.Ui(Kit.Icon.Home));
            r.Q("menu").Q<Label>(className: "btn-text").text = Loc.T("camp.menu");
            ui.Wire(r.Q("reset"), BtnKind.Ghost, () => send(input(CampKey.Reset)));
            ui.Wire(r.Q("barracks"), BtnKind.Normal, () => send(input(CampKey.Barracks)));
            ToolkitKit.Picture(r.Q("barracks").Q(className: "icon"), art.Ui(Kit.Icon.Up));
            ui.Wire(r.Q("face"), BtnKind.Normal, () => send(input(CampKey.Face)));
            var floors = r.Q("floors");
            ToolkitKit.Frame(floors, art, Ui.Steel);
            foreach (var floor in CampNav.CastleFloors)
            {
                var button = ToolkitKit.E(floors, "floor", true);
                button.name = "floor-" + floor;
                ToolkitKit.Pic(button, art, Kit.Icon.Lock, Ui.Muted, "floor-lock");
                ToolkitKit.L(button, Loc.T("camp.floor" + floor), "floor-name");
                ToolkitKit.Click(button, () => send(CampInput.Floor(floor, Time.unscaledTime)));
            }
            foreach (var close in new[] { r.Q("info-close"), r.Q("bk-close") })
            {
                ui.Wire(close, BtnKind.Ghost, () => send(input(CampKey.Close)));
                ToolkitKit.Picture(close.Q(className: "icon"), art.Ui(Cancel));
                ToolkitKit.Tip(close, Loc.T("camp.toMap"), ui.tip, 300);
            }
            foreach (var p in new[] { r.Q("info"), r.Q("barracks-panel") }) ToolkitKit.Frame(p, art, Ui.Steel);
            ToolkitKit.Prefab(r.Q("info-break"), art.UiPrefab(Break), Ui.Line);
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

        CampLayer? shown;

        public void Fill(Campaign c, CampNav nav, Func<CampKey, CampInput> input)
        {
            if (shown.HasValue && shown != nav.Layer) { Leave(PanelOf(shown.Value)); Enter(PanelOf(nav.Layer)); }
            shown = nav.Layer;
            if (nav.Layer != CampLayer.Barracks) shownGold = -1f;
            root.EnableInClassList("l-map", nav.Layer == CampLayer.Map);
            root.EnableInClassList("l-info", nav.Layer == CampLayer.Info);
            root.EnableInClassList("l-barracks", nav.Layer == CampLayer.Barracks);
            tip.style.display = DisplayStyle.None;
            root.Q<Label>("title").text = Loc.T("camp.expedition");

            var reset = root.Q("reset");
            reset.Q<Label>(className: "btn-text").text = Loc.T("camp.reset");

            var barracks = root.Q("barracks");
            barracks.Q<Label>(className: "btn-text").text = Loc.T("camp.barracksName");
            barracks.EnableInClassList("on", nav.Barracks);
            ToolkitKit.Style(barracks, art, nav.Barracks ? BtnKind.Primary : BtnKind.Normal);
            var buyable = CampNav.Affordable(c);
            var badge = barracks.Q("badge");
            badge.EnableInClassList("shown", buyable > 0);
            badge.Q<Label>().text = buyable.ToString();
            SetTip(barracks, buyable > 0 ? Loc.T("camp.affordable", buyable) : null);

            var face = root.Q("face");
            face.style.display = c.StageOpen(CampNav.CastleFrom) ? DisplayStyle.Flex : DisplayStyle.None;
            var toCastle = nav.Face == CampFace.Road;
            face.Q<Label>(className: "btn-text").text = Loc.T(toCastle ? "camp.toCastle" : "camp.toRoad");
            ToolkitKit.Picture(face.Q(className: "icon"), art.Ui(toCastle ? Kit.Icon.Boss : Kit.Icon.Flag));
            var floors = root.Q("floors");
            var showFloors = nav.Layer == CampLayer.Map && nav.Face == CampFace.Castle;
            floors.style.display = showFloors ? DisplayStyle.Flex : DisplayStyle.None;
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

            if (nav.Layer == CampLayer.Info) Info(c, nav.Stage, input);
            if (nav.Layer == CampLayer.Barracks) Barracks(c, nav, input);
            Dialog(nav);
        }

        string asking;

        // upgrade.md 6-1 and ui-style.md 6: one dialog asks for a buy or a reset; buttons and veil are wired once in Build.
        void Dialog(CampNav nav)
        {
            var up = nav.BuyArmed != null ? GameData.Upgrades.FirstOrDefault(u => u.Id == nav.BuyArmed) : null;
            var id = nav.ResetArmed ? "reset" : up?.Id;
            root.EnableInClassList("asking", id != null);
            if (id != null && asking != id) Enter(root.Q("buy-box"));
            asking = id;
            if (id == null) return;
            var price = root.Q("buy-price");
            price.Clear();
            price.style.display = up != null ? DisplayStyle.Flex : DisplayStyle.None;
            root.Q("buy-cancel").Q<Label>(className: "btn-text").text = Loc.T("camp.cancel");
            var ok = root.Q("buy-ok");
            ToolkitKit.Style(ok, art, up != null ? BtnKind.Primary : BtnKind.Danger);
            if (up == null)
            {
                root.Q<Label>("buy-name").text = Loc.T("camp.reset");
                root.Q<Label>("buy-ask").text = Loc.T("camp.resetConfirm");
                root.Q<Label>("buy-warn").text = Loc.T("camp.resetWarn");
                ok.Q<Label>(className: "btn-text").text = Loc.T("camp.resetOk");
                return;
            }
            root.Q<Label>("buy-name").text = Loc.Text(up.Name);
            root.Q<Label>("buy-ask").text = Loc.T("camp.buyAsk");
            root.Q<Label>("buy-warn").text = Loc.T("camp.buyWarn", Loc.Text(GameData.Type(up.Unit).Name));
            ToolkitKit.Value(price, art, Kit.Icon.Gold, up.Cost.ToString(), Ui.Candle, Ui.Candle);
            ok.Q<Label>(className: "btn-text").text = Loc.T("camp.buy");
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

        void Info(Campaign c, int i, Func<CampKey, CampInput> input)
        {
            var s = Campaign.Stages[i];
            var last = i == Campaign.Stages.Length - 1;
            var clear = c.IsCleared(s);
            var bonusGot = c.BonusDone.Contains(s.Id);
            var panel = root.Q("info");
            ToolkitKit.Frame(panel, art, last ? Ui.Blood : Ui.Steel);
            panel.EnableInClassList("last", last);
            var crest = panel.Q("info-crest");
            crest.Clear();
            crest.style.display = last ? DisplayStyle.Flex : DisplayStyle.None;
            if (last) ToolkitKit.Prefab(crest, art.UiPrefab(Crest), Ui.Blood);

            var badge = panel.Q("info-badge");
            var (ring, fill, ink) = BadgeColors(c, i);
            ToolkitKit.Picture(badge.Q(className: "ring-fill"), art.Ui(RingBack), fill);
            ToolkitKit.Picture(badge.Q(className: "ring"), art.Ui(Ring), ring);
            badge.Q<Label>().text = (i + 1).ToString();
            badge.Q<Label>().style.color = ink;

            var name = panel.Q<Label>("info-name");
            name.text = Loc.Text(s.Title);
            name.style.color = last ? Ui.Blood : Ui.Bone;
            SetTip(name, Loc.Text(s.Brief));

            panel.Q<Label>("info-goal-name").text = Loc.T("camp.objective");
            Line(panel.Q("info-goal"), Kit.Icon.Boss, Ui.Blood, Loc.Text(s.Objective), Ui.Bone, Loc.T("camp.objective"));
            Line(panel.Q("info-bonus"), Kit.Icon.Star, bonusGot ? Ui.Candle : Ui.Muted, Loc.Text(s.Bonus.Text), bonusGot ? Ui.Candle : Ui.Bone,
                Loc.T("camp.bonusGoal") + (bonusGot ? " · " + Loc.T("camp.got") : ""));

            // stage-select.md 3-1 (#154): rewards and battle terms as two named columns, then each enemy kind and each unit with its name written out.
            var stats = panel.Q("info-stats");
            stats.Clear();
            VisualElement Group(string name)
            {
                var g = ToolkitKit.E(stats, "stat-group");
                ToolkitKit.L(g, name, "sec-name");
                return ToolkitKit.E(g, "stat-group-values");
            }
            void Stat(VisualElement g, string icon, string value, Color iconColor, Color textColor, string name, string tipText) =>
                ToolkitKit.L(ToolkitKit.Value(g, art, icon, value, iconColor, textColor, tipText, tip), name, "value-name");
            var reward = Group(Loc.T("camp.groupReward"));
            Stat(reward, Kit.Icon.Gold, "+" + s.Reward, clear ? Ui.Dim : Ui.Candle, clear ? Ui.Dim : Ui.Bone, Loc.T("camp.cleared"), Loc.T("camp.rewardClear", s.Reward) + (clear ? " · " + Loc.T("camp.got") : ""));
            Stat(reward, Kit.Icon.Star, "+" + s.Bonus.Gold, bonusGot ? Ui.Dim : Ui.Candle, bonusGot ? Ui.Dim : Ui.Bone, Loc.T("camp.bonusGoal"), Loc.T("camp.rewardBonus", s.Bonus.Gold) + (bonusGot ? " · " + Loc.T("camp.got") : ""));
            var fight = Group(Loc.T("camp.groupBattle"));
            Stat(fight, Kit.Icon.Pop, s.Pop.ToString(), Ui.Candle, Ui.Candle, Loc.T("battle.pop"), Loc.T("battle.pop"));
            if (s.Silver > 0) Stat(fight, Kit.Icon.Silver, s.Silver.ToString(), Ui.Candle, Ui.Candle, Loc.T("battle.silver"), Loc.T("battle.silver"));
            Stat(fight, Kit.Icon.Skulls, s.Minions.Length.ToString(), Ui.Blood, Ui.Bone, Loc.T("camp.enemies"), Kit.EnemyList(s));

            var foes = panel.Q("info-foes");
            foes.Clear();
            ToolkitKit.L(foes, Loc.T("camp.groupFoes"), "sec-name");
            var foeGrid = ToolkitKit.E(foes, "foe-grid");
            foreach (var kind in s.Enemies.Where(e => e.Kind != EnemyType.Corpse).GroupBy(e => e.Kind))
            {
                var boss = kind.Key == EnemyType.Vampire;
                var look = art.Icon(kind.Key);
                var icon = boss ? Kit.Icon.Boss : string.IsNullOrEmpty(look) ? Kit.Icon.Skulls : look;
                var foe = Loc.Text(boss ? s.BossName : GameData.Minion(kind.Key).Name);
                var row = ToolkitKit.E(foeGrid, "foe", true);
                ToolkitKit.Picture(ToolkitKit.E(row, "foe-icon"), art.Ui(icon), Ui.Blood);
                ToolkitKit.L(row, foe, "foe-name");
                ToolkitKit.L(row, "×" + kind.Count(), "foe-count");
                ToolkitKit.Tip(row, foe, tip, 300);
            }

            var roster = panel.Q("info-roster");
            roster.Clear();
            ToolkitKit.L(roster, Loc.T("camp.roster"), "sec-name");
            var unitGrid = ToolkitKit.E(roster, "unit-grid");
            HoverKind = null;
            foreach (var k in c.Roster(s))
            {
                var t = GameData.Type(k);
                var isNew = t.UnlockAt == i + 1;
                var cell = ToolkitKit.E(unitGrid, "unit-cell", true);
                ToolkitKit.Chip(cell, art, isNew ? Ui.Candle : Ui.SteelDim, art.Ui(art.Icon(k)), isNew ? Ui.Candle : Ui.Steel, 24f);
                ToolkitKit.L(cell, Loc.Text(t.Name), "unit-name", isNew ? Ui.Candle : (Color?)null);
                SetTip(cell, isNew ? Loc.T("camp.new", t.Name) : Loc.Text(t.Name));
                UiSound.Add(cell);
                cell.RegisterCallback<ClickEvent>(_ => Detail?.Invoke(k));
                cell.RegisterCallback<PointerEnterEvent>(_ => HoverKind = k);
                cell.RegisterCallback<PointerLeaveEvent>(_ => { if (HoverKind == k) HoverKind = null; });
            }

            var march = panel.Q("info-march");
            march.Clear();
            var btn = ToolkitKit.Btn(march, art, Loc.T(clear ? "camp.marchAgain" : "camp.march"), clear ? BtnKind.Normal : BtnKind.Primary, () => send(input(CampKey.Enter)));
            if (clear) SetTip(btn, Loc.T(bonusGot ? "camp.allClaimed" : "camp.replayNote"));
        }

        void Barracks(Campaign c, CampNav nav, Func<CampKey, CampInput> input)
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

        internal static (Color ring, Color fill, Color ink) BadgeColors(Campaign c, int i)
        {
            if (c.IsCleared(Campaign.Stages[i])) return (Ui.Bone, Ui.Bone, Ui.Ink);
            if (c.StageOpen(i)) return (Ui.Bone, Ui.Ink, Ui.Bone);
            return (Ui.Line, Ui.Deep, Ui.Dim);
        }

        void Line(VisualElement line, string icon, Color iconColor, string text, Color color, string tipText)
        {
            ToolkitKit.Picture(line.Q(className: "line-icon"), art.Ui(icon), iconColor);
            var t = line.Q<Label>(className: "line-text");
            t.text = text;
            t.style.color = color;
            SetTip(line, tipText);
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
