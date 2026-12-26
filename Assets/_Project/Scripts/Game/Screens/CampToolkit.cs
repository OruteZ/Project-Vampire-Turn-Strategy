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
        public readonly UIDocument Doc;
        readonly ArtCatalog art;
        readonly VisualElement root;
        readonly Label tip;
        readonly Action<CampInput> send;
        readonly Func<CampKey, CampInput> input;

        public VisualElement Root => root;

        // unit-detail.md 2: a unit type asked for from the stage roster or the barracks; HoverKind is the roster row under the pointer.
        public Action<string> Detail;
        public string HoverKind { get; private set; }
        string barracksKind;

        CampToolkit(UIDocument doc, ArtCatalog art, Func<CampKey, CampInput> input, Action<CampInput> send)
        {
            Doc = doc;
            this.art = art;
            this.input = input;
            this.send = send;
            root = doc.rootVisualElement.Q("camp");
            tip = root.Q<Label>("tip");
        }

        public static CampToolkit Build(Transform host, ArtCatalog art, Func<CampKey, CampInput> input, Action<CampInput> send)
        {
            var doc = ToolkitKit.Document(host, "Camp (UI Toolkit)", ToolkitKit.Shared(art.panel), art.campDocument);
            var ui = new CampToolkit(doc, art, input, send);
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
                ToolkitKit.Icon(ToolkitKit.E(button, "floor-lock"), art, Kit.Icon.Lock);
                ToolkitKit.L(button, Loc.T("camp.floor" + floor), "semi");
                ToolkitKit.Click(button, () => send(CampInput.Floor(floor, Time.unscaledTime)));
            }
            ToolkitKit.Click(r.Q("info-close"), () => send(input(CampKey.Close)));
            ToolkitKit.Click(r.Q("info-march"), () => send(input(CampKey.Enter)));
            ToolkitKit.Tip(r.Q("info-close"), Loc.T("camp.toMap"), ui.tip, 300);
            Tag(r.Q("bk-close"), art, Kit.Icon.Flag, () => send(input(CampKey.Close)));
            r.Q<Label>("bk-close-text").text = Loc.T("camp.toMap");
            r.Q<Label>("bk-name").text = Loc.T("camp.barracksName");
            r.Q<Label>("bk-gold-name").text = Loc.T("camp.goldHave");
            ToolkitKit.Icon(r.Q(className: "bk-gold").Q(className: "icon"), art, Kit.Icon.Gold);
            r.Q<Label>("bk-more-text").text = Loc.T("detail.more");
            ToolkitKit.Click(r.Q("bk-more"), () => ui.Detail?.Invoke(ui.barracksKind));
            Dress(r);
            return ui;
        }

        static void Tag(VisualElement tag, ArtCatalog art, string icon, Action click)
        {
            ToolkitKit.Icon(tag.Q(className: "icon"), art, icon);
            ToolkitKit.Click(tag, click);
        }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        CampLayer? shown;
        // ui-style.md 12-4. The confirm window has its own: it is built once, not at every Fill.
        readonly Motion motion = new Motion(), asks = new Motion();

        public void Fill(Campaign c, CampNav nav)
        {
            motion.Next();
            // To the barracks the camera cuts under a black cover, so the sheet is simply gone (upgrade.md 9-5).
            var opened = shown != nav.Layer;
            if (shown == CampLayer.Info && nav.Layer == CampLayer.Map) Leave(root.Q("info"));
            else if (opened) Fx.End(root.Q("info"));
            shown = nav.Layer;
            if (nav.Layer != CampLayer.Barracks)
            {
                motion.In(root.Q("head"), "head", Fx.Slide(0f, -16f), 0.2f);
                motion.In(root.Q("corner"), "corner", Fx.Slide(0f, 16f), 0.2f);
            }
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
            ToolkitKit.Icon(face.Q(className: "icon"), art, toCastle ? Kit.Icon.Boss : Kit.Icon.Flag);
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
                    motion.In(button, "floor " + floor, Fx.Pop, 0.16f, 0.1f + 0.04f * floors.IndexOf(button));
                    SetTip(button, locked ? Loc.T("camp.floorPreview") : null);
                }
            }

            if (nav.Layer == CampLayer.Info) Info(c, nav.Stage, opened);
            if (nav.Layer == CampLayer.Barracks) Barracks(c, nav, opened);
            Dialog(nav);
            ToolkitKit.UseFonts(root);
        }

        string asking;

        // upgrade.md 6-1.
        void Dialog(CampNav nav)
        {
            if (asking == nav.BuyArmed) return;
            asking = nav.BuyArmed;
            asks.Next();
            root.Q("Ask buy")?.parent.RemoveFromHierarchy();
            if (GameData.Upgrades.FirstOrDefault(u => u.Id == asking) is Upgrade up)
                ToolkitKit.AskPaper(root, art, "buy", asks,
                    (Loc.Text(up.Name), Loc.T("camp.buyAsk"), Loc.T("camp.buyWarn", Loc.Text(GameData.Type(up.Unit).Name)), Loc.T("camp.buy")),
                    () => send(input(CampKey.Close)), () => send(input(CampKey.Enter)), up.Cost);
            asks.End(root);
        }

        // The sheet goes back to the right; .leave keeps it on screen though its layer is off.
        static void Leave(VisualElement p)
        {
            var slide = Fx.Slide(24f);
            p.SetEnabled(false);
            p.AddToClassList("leave");
            Fx.Run(p, 0.12f, (e, k) => slide(e, 1f - k), () => { p.RemoveFromClassList("leave"); p.SetEnabled(true); });
        }

        // stage-select.md 3-2. opened: the sheet has just come out; for another stage only its words come in again, 0.1 s earlier.
        void Info(Campaign c, int i, bool opened)
        {
            var early = opened ? 0f : 0.1f;
            void In(VisualElement e, string key, Pose pose, float at) => motion.In(e, key, pose, 0.16f, Mathf.Max(0f, at - early), i);
            motion.In(root.Q("paper"), "paper", Fx.Paper(60f, 0f, 3f, -0.8f), 0.24f);
            motion.Change(root.Q("paper"), "stage", i, Fx.Nudge(8f), 0.16f);
            motion.In(root.Q("info-close"), "ribbon", Fx.Unroll, 0.2f, 0.1f);
            motion.In(root.Q("info-march"), "march", Fx.Stamp, 0.14f, 0.36f);
            In(root.Q("info-no"), "no", Fx.Stamp, 0.1f);
            In(root.Q("info-name"), "name", Fx.Slide(20f), 0.13f);
            In(root.Q("info-goal"), "goal", Fx.Slide(20f), 0.16f);
            In(root.Q("info-bonus"), "bonus", Fx.Slide(20f), 0.19f);
            var dotted = root.Q("paper").Query(className: "dots").ToList();
            for (var n = 0; n < dotted.Count; n++) In(dotted[n], "dots " + n, Fx.Spread, 0.18f + 0.04f * n);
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

            Line(root.Q("info-goal"), Kit.GoalIcon(s), Loc.Text(s.Objective), 28f, 20f, 388f, clear, Loc.T("camp.objective"));
            Line(root.Q("info-bonus"), Kit.Icon.Star, Loc.Text(s.Bonus.Text), 22f, 18f, 288f, bonusGot, Got(Loc.T("camp.bonusGoal"), bonusGot));
            root.Q<Label>("info-bonus-gold").text = Loc.T("camp.gold") + " +" + s.Bonus.Gold;

            foreach (var line in new[] { "info-goal", "info-bonus" })
                if (root.Q(line).Q(className: "mark") is var mark && mark.userData is 1f)
                    In(mark, line + " mark", (e, k) => { e.userData = k; e.MarkDirtyRepaint(); }, 0.28f);

            var foes = s.Foes;
            var stats = root.Q("info-stats");
            stats.Clear();
            stats.EnableInClassList("four", s.Silver > 0);
            Stat(stats, "first", Kit.Icon.Pop, Loc.T("battle.pop"), s.Pop.ToString(), Loc.T("battle.pop"));
            if (s.Silver > 0) Stat(stats, "after", Kit.Icon.Silver, Loc.T("battle.silver"), s.Silver.ToString(), Loc.T("battle.silver"));
            Stat(stats, "after enemies", Kit.Icon.Skulls, Loc.T("camp.enemies"), foes.Sum(f => f.count).ToString(), Kit.EnemyList(s));
            Stat(stats, clear ? "after reward got" : "after reward", Kit.Icon.Gold, Loc.T("camp.clearReward"), clear ? Loc.T("camp.got") : "+" + s.Reward, Got(Loc.T("camp.rewardClear", s.Reward), clear));
            foreach (var cell in stats.Children()) In(cell, "stat " + stats.IndexOf(cell), Fx.Pop, 0.22f + 0.04f * stats.IndexOf(cell));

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
                ToolkitKit.Icon(ToolkitKit.E(cell, "icon"), art, boss ? Kit.Icon.Boss : string.IsNullOrEmpty(look) ? Kit.Icon.Skulls : look);
                var text = ToolkitKit.E(cell);
                ToolkitKit.L(text, "×" + count, "foe-count display");
                ToolkitKit.L(text, Loc.Text(boss ? s.BossName : GameData.Minion(kind).Name), "foe-name semi");
                In(cell, "foe " + n, Fx.Slide(14f), 0.24f + 0.02f * n);
            }

            var unlocks = Campaign.UnlocksAt(i);
            Show(root.Q("info-roster-dots"), unlocks.Length > 0);
            var roster = root.Q("info-roster");
            roster.Clear();
            HoverKind = null;
            if (unlocks.Length > 0) In(ToolkitKit.L(roster, Loc.T("camp.roster"), "unlocks-name semi"), "unlocks", Fx.Slide(14f), 0.24f + 0.02f * foes.Length);
            foreach (var k in unlocks)
            {
                var t = GameData.Type(k);
                var cell = ToolkitKit.E(roster, "unlock", true);
                ToolkitKit.Icon(ToolkitKit.E(cell, "icon"), art, art.Icon(k));
                ToolkitKit.L(cell, Loc.Text(t.Name), "display");
                SetTip(cell, Loc.T("camp.new", t.Name));
                UiSound.Add(cell);
                cell.RegisterCallback<ClickEvent>(_ => Detail?.Invoke(k));
                cell.RegisterCallback<PointerEnterEvent>(_ => HoverKind = k);
                cell.RegisterCallback<PointerLeaveEvent>(_ => { if (HoverKind == k) HoverKind = null; });
                In(cell, "unlock " + roster.childCount, Fx.Slide(14f), 0.24f + 0.02f * (foes.Length + roster.childCount));
            }

            ToolkitKit.SealText(root.Q("info-march"), Loc.T(clear ? "camp.marchAgain" : "camp.march"));
            SetTip(root.Q("info-march"), clear ? Loc.T(bonusGot ? "camp.allClaimed" : "camp.replayNote") : null);
        }

        void Line(VisualElement line, string icon, string text, float size, float min, float width, bool done, string tipText)
        {
            ToolkitKit.Icon(line.Q(className: "icon"), art, icon);
            var l = line.Q<Label>(className: "line-text");
            l.text = text;
            ToolkitKit.FitWidth(l, size, min, width);
            // How much of its tick is drawn (Dress).
            var mark = line.Q(className: "mark");
            mark.userData = done ? 1f : 0f;
            mark.MarkDirtyRepaint();
            SetTip(line, tipText);
        }

        void Stat(VisualElement row, string classes, string icon, string name, string value, string tipText)
        {
            var cell = ToolkitKit.E(row, "stat " + classes, true);
            ToolkitKit.L(cell, name, "stat-name semi");
            var line = ToolkitKit.E(cell, "stat-row");
            ToolkitKit.Icon(ToolkitKit.E(line, "icon"), art, icon);
            ToolkitKit.L(line, value, "display");
            ToolkitKit.Tip(cell, tipText, tip, 300);
        }

        static Texture2D sideFade, bandFade, footFade;

        // The panel blends in linear light, so this is the alpha that looks like the spec's a (ui-style.md 5-2 5). FadeTexture squares what it gets.
        public static float Seen(float a) => Mathf.Sqrt(1f - Mathf.Pow(1f - a, 2.2f));

        // What no picture or USS can draw: the shades (stage-select.md 3-1 3, upgrade.md 3), the order sheet's row tint, boxes and dotted lines (stage-select.md 3-2), the plank's crack.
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
            footFade ??= ToolkitKit.FadeTexture(64, (_, v) => Seen(v < 190f / 300f ? Mathf.Lerp(0.96f, 0.6f, (v * 300f - 40f) / 150f) : 0.6f * (1f - v) / (110f / 300f)));
            Fade(r.Q("bk-shade"), footFade, Ui.Rgb(0x090a10));
            r.Q("bk-crack").generateVisualContent += ToolkitKit.Crack;
            foreach (var line in r.Query(className: "line").ToList()) ReportPaper.Band(line);
            foreach (var mark in r.Query(className: "mark").ToList()) mark.generateVisualContent += c => ReportPaper.Mark(c.painter2D, c.visualElement.userData is float part ? part : 0f);
            foreach (var dots in r.Query(className: "dots").ToList()) dots.generateVisualContent += ReportPaper.Dots;
        }

        // upgrade.md 3-5. opened: just walked in, so the parts wait for each other; another unit's words come in at once.
        void Barracks(Campaign c, CampNav nav, bool opened)
        {
            var anyOpen = GameData.Types.Any(t => c.UpgradesOpen(t.Key));
            SetTip(root.Q("bk-name"), Loc.T(anyOpen ? "camp.barracksHelp" : "camp.noUpgrades") + "\n" + Loc.T("camp.branchRule"));
            RollGold(root.Q<Label>("bk-gold"), c.Gold);

            var types = GameData.Types;
            var sel = Mathf.Clamp(nav.Tab, 0, types.Length - 1);
            string LockedBy(UnitType t) => Loc.T("camp.lockedBy", Loc.Text(Campaign.Stages[Mathf.Clamp(t.UnlockAt - 1, 0, Campaign.Stages.Length - 1)].Title));
            float After(float seconds) => opened ? seconds : 0f;
            motion.In(root.Q("bk").Q(className: "head"), "bk head", Fx.Slide(0f, -16f), 0.2f);
            motion.In(root.Q(className: "bk-gold"), "bk gold", Fx.Slide(0f, -16f), 0.2f);
            motion.In(root.Q("bk-unit"), "bk unit", Fx.Paper(60f, 0f, 2f, -0.3f), 0.24f);
            // The row's own translate centres it, so its wood moves alone.
            motion.In(root.Q("bk-row").Q(className: "decor"), "bk row", Fx.Wood(0f, 60f), 0.2f);
            var cards = root.Q("bk-cards");
            cards.Clear();
            for (var i = 0; i < types.Length; i++)
            {
                var t = types[i];
                var state = CampNav.TabOf(c, t.Key);
                var card = ToolkitKit.Mat(cards, i == sel ? "mat-card bk-card on" : "mat-slot bk-card", true);
                card.EnableInClassList("closed", state != TabState.Open);
                SetTip(card, state == TabState.Open ? Loc.Text(t.Name) : LockedBy(t));
                var index = i;
                ToolkitKit.Click(card, () => send(CampInput.Tab(index, Time.unscaledTime)), state != TabState.Hidden);
                motion.In(card, "card " + i, Fx.Pop, 0.16f, 0.1f + 0.015f * i);
                motion.Change(card, "picked card " + i, i == sel, i == sel ? Fx.Rise : Fx.Sink, 0.16f);
                if (state == TabState.Hidden) { Pic(card, Kit.Icon.Lock, "hidden-lock"); continue; }
                Pic(card, art.Icon(t.Key));
                ToolkitKit.L(card, Loc.Text(t.Name), "semi");
                if (state == TabState.Locked) { Pic(card, Kit.Icon.Lock, "card-lock"); continue; }
                var pips = ToolkitKit.E(card, "pips");
                foreach (var up in GameData.Branches(t.Key))
                    motion.Change(ToolkitKit.E(pips, c.Owns(up) ? "pip own" : c.CanBuy(up) ? "pip can" : "pip"), "pip " + up.Id, c.Owns(up), Fx.Kick);
            }

            var kind = types[sel].Key;
            var tabState = CampNav.TabOf(c, kind);
            barracksKind = tabState == TabState.Hidden ? null : kind;
            root.Q("bk-more").EnableInClassList("disabled", barracksKind == null);
            var name = root.Q<Label>("bk-unit-name");
            name.text = Loc.Text(types[sel].Name);
            ToolkitKit.FitWidth(name, 98f * ToolkitKit.HandScale, 56f, 560f);
            motion.In(name, "bk name", Fx.Slide(20f), 0.16f, After(0.08f), kind);
            motion.In(root.Q(className: "bk-unit-side"), "bk side", Fx.Slide(20f), 0.16f, After(0.12f), kind);
            var cost = root.Q("bk-cost");
            cost.Clear();
            Num(cost, Kit.Icon.Pop, types[sel].Pop.ToString(), Loc.T("battle.pop"));
            if (types[sel].Silver > 0) Num(cost, Kit.Icon.Silver, types[sel].Silver.ToString(), Loc.T("battle.silver"));
            var stats = root.Q("bk-stats");
            var now = Battle.Preview(kind, c.Upgrades);
            Stats(stats, now, null);
            foreach (var cell in stats.Children()) motion.In(cell, "bk stat " + stats.IndexOf(cell), Fx.Pop, 0.16f, After(0.12f) + 0.03f * stats.IndexOf(cell), kind);

            var ups = root.Q<ScrollView>("bk-ups");
            ups.Clear();
            foreach (var up in GameData.Branches(kind))
            {
                var own = c.Owns(up);
                var row = ToolkitKit.Mat(ups, "mat-plank up", true);
                SetTip(row, Loc.T(up.Inherit ? "camp.inherit" : "camp.noInherit"));
                motion.In(row, "up " + up.Id, Fx.Wood(40f, 0f), 0.2f, After(0.08f) + 0.05f * (ups.childCount - 1));
                motion.Change(row, "bought " + up.Id, own, Fx.Nudge(8f), 0.18f);
                if (up.Inherit) ToolkitKit.E(row, "up-strip");
                var pic = ToolkitKit.Mat(row, own ? "mat-slot on up-pic" : "mat-slot up-pic");
                Pic(pic, IconOf(up));
                motion.Change(pic, "lit " + up.Id, own, Fx.Press, 0.16f);
                var text = ToolkitKit.E(row, "up-text");
                ToolkitKit.L(text, Loc.Text(up.Name), "up-name display");
                ToolkitKit.L(text, Effect(kind, up, c.Upgrades) ?? Loc.Text(up.Desc), "up-effect");
                if (up.Inherit)
                {
                    var tag = ToolkitKit.E(text, "up-tag");
                    Pic(tag, Kit.Icon.Fang);
                    ToolkitKit.L(tag, Loc.T("camp.inheritTag"), "semi");
                }
                motion.Change(own ? ToolkitKit.L(row, "✓", "up-owned") : row, "tick " + up.Id, own, Fx.Stamp, 0.14f);
                if (own) continue;
                var next = Battle.Preview(kind, c.Upgrades.Append(up.Id));
                row.RegisterCallback<PointerEnterEvent>(_ => Stats(stats, now, next));
                row.RegisterCallback<PointerLeaveEvent>(_ => Stats(stats, now, null));
                if (tabState != TabState.Open) { SetTip(Pic(row, Kit.Icon.Lock, "up-lock"), LockedBy(types[sel])); continue; }
                var can = c.CanBuy(up);
                var buy = ToolkitKit.Mat(row, "mat-slot up-buy", true);
                ToolkitKit.L(buy, Loc.T("camp.upgrade"), "display");
                Pic(buy, Kit.Icon.Gold);
                ToolkitKit.L(buy, up.Cost.ToString(), "up-price display");
                var id = up.Id;
                ToolkitKit.Click(buy, () => send(CampInput.Buy(id, Time.unscaledTime)), can);
                if (!can) SetTip(buy, Loc.T("camp.needGold", c.Gold, up.Cost));
            }
        }

        VisualElement Pic(VisualElement parent, string icon, string classes = null)
        {
            var e = ToolkitKit.E(parent, "icon " + classes);
            ToolkitKit.Icon(e, art, icon);
            return e;
        }

        // upgrade.md 5-1.
        public static string IconOf(Upgrade up) => IconOf(up.Ability, up.Mod);

        public static string IconOf(Ability a, StatMod m = default)
        {
            switch (a)
            {
                case Ability.None:
                    return m.Def != 0 ? Kit.Icon.Def : m.Rng != 0 ? Kit.Icon.Rng : m.Bane != 0 ? Kit.Icon.Fang : m.Heal != 0 ? Kit.Icon.Heal
                        : m.Atk != 0 ? Kit.Icon.Atk : m.Mov != 0 ? Kit.Icon.Mov : Kit.Icon.Hp;
                case Ability.Pike: return Kit.Icon.Def;
                case Ability.ShieldWall: return Kit.Icon.BoardDef;
                case Ability.Offering: return Kit.Icon.Target;
                case Ability.Charge:
                case Ability.Kin: return Kit.Icon.Atk;
                case Ability.Pierce: return Kit.Icon.Sword;
                case Ability.Spite: return Kit.Icon.Dead;
                case Ability.Cleave:
                case Ability.Twice: return Kit.Icon.Turn;
                case Ability.Barbs: return Kit.Icon.Trap;
                case Ability.Lamp: return Kit.Icon.Lamp;
                case Ability.Mound: return Kit.Icon.Mound;
                default: return Kit.Icon.Up;
            }
        }

        const float GoldRollSeconds = 0.8f;
        float shownGold = -1f;
        IVisualElementScheduledItem roll;

        // upgrade.md 6-3: spent gold counts down to the new total; a gain or the first look shows at once. A redraw mid-count goes on from the number shown, in place of the count before it.
        void RollGold(Label l, int to)
        {
            roll?.Pause();
            if (shownGold < 0f || shownGold <= to) shownGold = to;
            l.text = Mathf.RoundToInt(shownGold).ToString();
            if (shownGold == to) return;
            var from = shownGold;
            var start = Time.unscaledTime;
            roll = l.schedule.Execute(() =>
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

        // upgrade.md 3-1 stat row; with a hovered upgrade (5-4) the numbers it would change read as after it, underlined, and jump both ways (ui-style.md 12-4).
        void Stats(VisualElement stats, Unit u, Unit next)
        {
            stats.Clear();
            void Cell(string icon, string value, string nextValue, string label)
            {
                var changed = nextValue != null && nextValue != value;
                motion.Change(Num(stats, icon, changed ? nextValue : value, label, changed), barracksKind + " " + icon, changed ? nextValue : value, Fx.Kick);
            }
            Cell(Kit.Icon.Hp, u.Hp.ToString(), next?.Hp.ToString(), Loc.T("unit.card.hp"));
            Cell(Kit.Icon.Atk, BattleScreen.Atk(u), next != null ? BattleScreen.Atk(next) : null, Loc.T("unit.card.atk"));
            Cell(Kit.Icon.Def, u.Def.ToString(), next?.Def.ToString(), Loc.T("unit.card.def"));
            Cell(Kit.Icon.Mov, u.Mov.ToString(), next?.Mov.ToString(), Loc.T("unit.card.mov"));
            Cell(Kit.Icon.Rng, u.Rng.ToString(), next?.Rng.ToString(), Loc.T("unit.card.rng"));
            if (u.Heal > 0 || next?.Heal > 0) Cell(Kit.Icon.Heal, u.Heal.ToString(), next?.Heal.ToString(), Loc.T("skill.mend"));
            stats.EnableInClassList("six", stats.childCount > 5);
            ToolkitKit.UseFonts(stats);
        }

        Label Num(VisualElement row, string icon, string value, string name, bool changed = false)
        {
            var cell = ToolkitKit.E(row, "num");
            Pic(cell, icon);
            // The stroke sits beside the label in a box: a label with a child stops measuring its own text.
            var box = ToolkitKit.E(cell);
            var number = ToolkitKit.L(box, value, "num-value extra");
            if (changed)
            {
                var stroke = ToolkitKit.E(box, "num-stroke");
                stroke.generateVisualContent += Stroke;
                Fx.Run(stroke, 0.12f, Fx.Spread);
            }
            ToolkitKit.L(cell, name, "num-name semi");
            return number;
        }

        static void Stroke(MeshGenerationContext c)
        {
            var p = c.painter2D;
            var w = c.visualElement.contentRect.width;
            p.lineWidth = 4f;
            p.lineCap = LineCap.Round;
            p.strokeColor = Ui.Rgb(0x120c07);
            p.BeginPath();
            p.MoveTo(new Vector2(2f, 6f));
            p.LineTo(new Vector2(w * 0.55f, 3.5f));
            p.LineTo(new Vector2(w - 2f, 5f));
            p.Stroke();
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
