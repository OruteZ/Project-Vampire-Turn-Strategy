using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using VampireSpawn.Game.Data;

namespace VampireSpawn.Game.Screens
{
    // The Battle scene: deploy, turns and the result window (docs/ui/battle-hud.md). Play started in this scene runs the demo stage.
    public sealed class BattleFlow : MonoBehaviour
    {
        public BoardInput input;
        [Tooltip("게임이 쓰는 데이터. 비었거나 문제가 있으면 콘솔에 오류가 뜬다")] public GameDataAsset data;
        public Camera viewCamera;

        public bool OverShown => overRoot != null && overRoot.ClassListContains("shown");

        bool demo, intro, rulesOpen, logOpen, menuOpen, settingsOpen, finished, enemyPlaying, fullMoon, moonFading, altDown, wasQuiet;
        // docs/ui/tutorial.md: this battle's guide windows and line; none in the demo.
        Tutorial tutorial;
        HowtoWindow howto;
        // Sweep steps 8f-guide, 8g-guide-now: a named window or line shown without touching seen.
        bool swept;
        Pages sweptWindow;
        Moment sweptLine;
        Ask asking;
        int askSlot;
        readonly SlotPicker slots = new SlotPicker();
        // battle-hud.md 6-3: the menu's rows as last drawn, the picked one, and whether any slot held a save when the list opened.
        MenuRow[] rows;
        int pick;
        bool anySave;
        static BattleFlow live;
        IReadOnlyList<int> eatBefore = System.Array.Empty<int>();
        Vector2Int fittedSize;
        Stage stage;
        PlayLog playLog;
        OverInfo over;
        UIDocument doc;
        VisualElement overRoot, hudRoot, sweepBox;
        BattleHud hud;
        UnitDetail detail;
        int? hoverId, hoverCorpse;
        Hex? hoverArrival, hoverTile;
        TurnBand banner;
        BattleActions actions;
        readonly KeyEdges keys = new KeyEdges();
        List<string> cards = new List<string>();
        int cardAt;
        // docs/ui/rule-cards.md 5: the cell a first meeting is about, and the turn that already had its card.
        Hex? metAt;
        int metTurn;
        // The turn whose start is already in auto1, so a load or a repaint does not write it twice (battle-hud.md 6-5 1-1).
        int autoTurn;
        // The moon and vampire as played so far; the model runs ahead during playback (docs/audio/sounds.md 2).
        int playedMoon;
        bool playedAwake;

        public bool CardOpen => cardAt < cards.Count;

        // The camera and the board's keys rest under the menu (battle-hud.md 6-3 5) and the result (5-8 4).
        public static bool ViewHeld => live != null && (live.VeilOpen || live.OverShown);

        BattleSession Session => input.Session;
        BattleView View => input.battle;
        Campaign Campaign => App.Campaign;

        // battle-hud.md 1: the battle HUD draws at this fraction of the shared 1920x1080 panel, picked in the settings window.
        public static float HudZoom => GameSettings.HudZoom;

        void Start()
        {
            App.Ensure(data);
            live = this;
            Sound.Use(View.board.art.sound);
            doc = ToolkitKit.Document(transform, "Battle (UI Toolkit)", ToolkitKit.Zoomed(View.board.art.panel, HudZoom), View.board.art.battleDocument);
            var root = doc.rootVisualElement;
            banner = new TurnBand(root.Q("banner"));
            hudRoot = root.Q("hud");
            sweepBox = root.Q("sweep");
            Popup.Layer = root.Q("floaters");
            overRoot = root.Q("over");
            hud = new BattleHud(View.board.art, root.Q<Label>("tip"));
            detail = new UnitDetail(transform, View.board.art, RenderBattle);
            howto = new HowtoWindow(transform, View.board.art, () => TurnHowto(false), () => { tutorial?.Clear(); RenderBattle(); });
            if (viewCamera != null)
            {
                viewCamera.clearFlags = CameraClearFlags.SolidColor;
                viewCamera.backgroundColor = Ui.Ink;
            }
            input.Changed += OnBattleChanged;
            View.Played += OnPlayed;
            // The guide window is its own document, which PointerOverUi(doc) cannot see.
            input.PointerBlocked = () => Frozen || UnitDetail.IsOpen || ToolkitKit.PointerOverUi(doc);
            input.EscapeFirst = CloseBattlePopup;
            actions = new BattleActions
            {
                Primary = Primary,
                Clear = () => input.Run(s => s.ClearAllies()),
                Sample = () => input.Run(s => s.UseSample()),
                Pick = k => input.Act(s => s.Pick(k)),
                RecallKind = k => input.Run(s => s.ClearAllies(k)),
                Move = () => input.Act(s => s.Toggle(SelectMode.Move)),
                Attack = () => input.Act(s => s.Toggle(SelectMode.Attack)),
                StrikeAlly = () => input.Act(s => s.Toggle(SelectMode.StrikeAlly)),
                Bury = () => input.Act(s => s.Toggle(SelectMode.Bury)),
                Mend = () => input.Act(s => s.Toggle(SelectMode.Mend)),
                Trap = () => input.Act(s => s.Toggle(SelectMode.Trap)),
                Lamp = () => input.Act(s => s.Toggle(SelectMode.Lamp)),
                Mound = () => input.Act(s => s.Toggle(SelectMode.Mound)),
                Silver = () => input.Act(s => s.Toggle(SelectMode.Silver)),
                Wait = () => input.Run(s => s.Wait()),
                ToggleLog = () => { logOpen = !logOpen; RenderBattle(); },
                OpenMenu = OpenMenu,
                CloseWindow = CloseWindow,
                PressRow = PressRow,
                SettingsChanged = SettingsChanged,
                Retry = () => StartBattle(stage, Session.Battle.StartFormation, true),
                Redeploy = () => StartBattle(stage, Session.Battle.StartFormation, false),
                ToCamp = ToCamp,
                CloseOver = () => ShowOver(false),
                FadeBattle = FadeBattle,
                StepAside = k => View.StepAside(k),
                LookAtGoal = () => View.LookAtGoal(),
                Detail = ShowDetail,
                DetailKind = ShowDetailOf,
                NextCard = () => NextCard(),
                ReopenHowto = ReopenHowto,
                PressSlot = PressSlot,
                ConfirmAsk = ConfirmAsk,
                CancelAsk = () => { asking = Ask.None; RenderBattle(); },
            };
            demo = App.BattleStage == null || App.Demo;
            if (App.TakeResume(out var loaded, out var said)) Restore(loaded, said);
            else StartBattle(App.BattleStage ?? GameData.Stages[0], App.Formation, App.StartNow);
            Fx.FadeIn(root);
        }

        public void StartBattle(Stage s, IEnumerable<Placement> formation, bool startNow)
        {
            DropLog("restart");
            ShowBattle(demo ? new Battle(s, App.DemoUpgrades, formation) : Campaign.NewBattle(s, formation));
            // rule-cards.md 2: the demo saves nothing and a retry has just seen them.
            ShowCards(demo || startNow ? new string[0] : Campaign.UnseenRules(System.Array.FindIndex(Campaign.Stages, x => x.Id == s.Id)));
            // The deploy screen drawn on the way was never on show, so none of it leaves.
            if (startNow) { hud.Forget(); playLog.Started(); input.Run(x => x.Start()); }
        }

        void ShowBattle(Battle battle)
        {
            stage = battle.Stage;
            autoTurn = battle.Phase == Phase.Player ? battle.Turn : -1;
            intro = !demo && stage.Id == Guide.Intro;
            // Made in ShowCards, which always follows, so this battle's rule cards come first (tutorial.md 1-5).
            tutorial = null;
            metTurn = 0;
            swept = false;
            wasQuiet = false;
            View.speed = GameSettings.Speed;
            HearModel(battle);
            Sound.Music(x => x.battle, PlayedMood);
            Sound.Ambience(x => x.battleAmbience);
            finished = enemyPlaying = rulesOpen = logOpen = menuOpen = settingsOpen = false;
            slots.Show(SlotWindow.Closed);
            asking = Ask.None;
            hoverId = hoverCorpse = null;
            hoverArrival = hoverTile = null;
            over = null;
            banner.Hide();
            hudRoot.Clear();
            overRoot.Clear();
            ShowOver(false);
            FitCameraRect();
            input.Begin(new BattleSession(battle));
            playLog = new PlayLog(stage.Id);
        }

        // docs/ui/battle-hud.md 6-4 1: the player's moment in a campaign battle, the same for F5 and the save window.
        bool CanSave => !demo && !View.IsBusy && !enemyPlaying && !finished && (Session.Battle.Phase == Phase.Deploy || Session.Battle.Phase == Phase.Player);

        void QuickSaveNow()
        {
            if (!CanSave) return;
            SaveSlots.Write(SaveSlots.Quick, Session.Battle);
            input.Act(x => x.Tell(new Message("battle.quickSaved")));
        }

        void AutoSave()
        {
            var b = Session.Battle;
            if (!CanSave || b.Phase != Phase.Player || b.Turn == autoTurn) return;
            autoTurn = b.Turn;
            SaveSlots.WriteAuto(b);
        }

        void QuickLoad()
        {
            if (demo || View.IsBusy || enemyPlaying) return;
            var save = SaveSlots.Read(SaveSlots.Quick);
            if (save == null || save.battle.stage != stage.Id) { input.Act(x => x.Tell(new Message("battle.noQuickSave"))); return; }
            var loaded = Battle.Load(save.battle);
            if (loaded == null)
            {
                SaveSlots.Delete(SaveSlots.Quick);
                input.Act(x => x.Tell(new Message("battle.quickSaveBroken")));
                return;
            }
            Restore(loaded, new Message("battle.quickLoaded"));
        }

        // 6-4 3: selection, modes and windows close, the camera frames the board and the rule cards stay away.
        void Restore(Battle loaded, Message said)
        {
            if (UnitDetail.IsOpen) detail.Close();
            DropLog("load");
            ShowBattle(loaded);
            if (loaded.Phase != Phase.Deploy) playLog.Started();
            ShowCards(new string[0]);
            input.Act(x => x.Tell(said));
        }

        void OpenMenu()
        {
            if (Frozen) return;
            pick = 0;
            OpenWindow();
        }

        // ui-style.md 5-3 3: the list, with one window beside it or none.
        void OpenWindow(bool rules = false, bool settings = false, SlotWindow saves = SlotWindow.Closed)
        {
            menuOpen = true;
            rulesOpen = rules;
            settingsOpen = settings;
            slots.Show(saves);
            asking = Ask.None;
            anySave = !demo && SaveSlots.ReadAll().Any(f => f != null);
            RenderBattle();
        }

        // Public for the UI sweep.
        public void ShowSlots(SlotWindow w) => OpenWindow(saves: w);

        // Esc, the ribbon and the veil: the window gives way to the list, the list to the board.
        void CloseWindow()
        {
            if (rulesOpen || settingsOpen || slots.Open) OpenWindow();
            else CloseMenu();
        }

        void CloseMenu()
        {
            menuOpen = rulesOpen = settingsOpen = false;
            slots.Show(SlotWindow.Closed);
            asking = Ask.None;
            RenderBattle();
        }

        void PressRow(int i)
        {
            pick = i;
            rows[i].Press();
        }

        // battle-hud.md 6-3 3. A row that waits for the enemy turn to end stays greyed, so the others keep their places.
        MenuRow[] MenuRows()
        {
            var b = Session.Battle;
            System.Action Idle(System.Action press) => enemyPlaying ? null : press;
            var list = new List<MenuRow>
            {
                new MenuRow { Name = Loc.T("battle.resume"), Sub = Standing(b), Big = true, Press = CloseMenu },
                new MenuRow { Name = Loc.T("battle.rules"), Open = rulesOpen, Press = () => OpenWindow(rules: true) },
            };
            if (!demo)
            {
                if (enemyPlaying || b.Phase == Phase.Deploy || b.Phase == Phase.Player)
                    list.Add(new MenuRow { Name = Loc.T("save.save"), Open = slots.Window == SlotWindow.Save, Press = Idle(() => ShowSlots(SlotWindow.Save)) });
                // The last save may turn out broken and go while this window is up (6-5 12).
                var load = slots.Window == SlotWindow.Load;
                list.Add(new MenuRow { Name = Loc.T("save.load"), Open = load, Tip = anySave ? null : Loc.T("menu.loadNone"), Press = anySave || load ? Idle(() => ShowSlots(SlotWindow.Load)) : null });
            }
            list.Add(new MenuRow { Name = Loc.T("settings.open"), Open = settingsOpen, Press = () => OpenWindow(settings: true) });
            var fighting = !demo && (enemyPlaying || b.Phase == Phase.Player);
            if (fighting)
            {
                list.Add(new MenuRow { Name = Loc.T("battle.restart"), Red = true, Line = true, Press = Idle(Restart) });
                list.Add(new MenuRow { Name = Loc.T("over.redeploy"), Red = true, Press = Idle(BackToDeploy) });
            }
            list.Add(new MenuRow { Name = BattleHud.LeaveText(b, demo), Line = !fighting, Press = Idle(Leave) });
            return list.ToArray();
        }

        // The model has already played the enemy turn out, so its numbers are the ones the HUD last told.
        string Standing(Battle b) => enemyPlaying || b.Phase == Phase.Player ? Loc.T("battle.resumeSub", hud.Turn, hud.Allies)
            : b.Phase == Phase.Deploy ? Loc.T(b.Reinforcing ? "save.reinforce" : "save.deploy") : null;

        // 6-5 9, 10: a row press; overwriting and loading over a battle still in play ask first (6-6).
        void PressSlot(int slot)
        {
            if (!slots.Open || View.IsBusy || enemyPlaying) return;
            slots.Pick = slot;
            slots.Note = null;
            if (!slots.CanPress(slot)) { RenderBattle(); return; }
            if (slots.Window == SlotWindow.Save)
            {
                if (!CanSave) return;
                if (slots.Rows[slot].State != SlotState.Empty) { AskFor(Ask.Overwrite, slot); return; }
                Overwrite(slot);
                return;
            }
            if (!finished || slots.Rows[slot].Progress) { AskFor(Ask.Load, slot); return; }
            Load(slot);
        }

        void AskFor(Ask what, int slot = -1)
        {
            asking = what;
            askSlot = slot;
            RenderBattle();
        }

        void ConfirmAsk()
        {
            var what = asking;
            asking = Ask.None;
            switch (what)
            {
                case Ask.Restart: actions.Retry(); break;
                case Ask.Redeploy: actions.Redeploy(); break;
                case Ask.Leave: if (demo) App.GoMenu(); else ToCamp(); break;
                case Ask.Overwrite: Overwrite(askSlot); break;
                case Ask.Load: Load(askSlot); break;
                case Ask.EndTurn: EndTurn(); break;
            }
        }

        void Overwrite(int slot)
        {
            SaveSlots.Write(slot, Session.Battle);
            CloseMenu();
            input.Act(x => x.Tell(new Message("battle.saved", slot)));
        }

        void Load(int slot)
        {
            if (SlotPicker.Progress(slot) is Campaign saved) { App.GoCamp(saved); return; }
            var loaded = slots.Load(slot);
            if (loaded == null) RenderBattle();
            else if (loaded.Stage.Id == stage.Id) Restore(loaded, SlotPicker.Said(slot));
            else App.GoBattle(loaded, SlotPicker.Said(slot));
        }

        void SlotKeys(int dir, bool enter)
        {
            if (dir != 0)
            {
                slots.Step(dir);
                RenderBattle();
            }
            if (enter) PressSlot(slots.Pick);
        }

        public void ShowCards(IEnumerable<string> ids)
        {
            cards = ids.ToList();
            cardAt = 0;
            metAt = null;
            if (!demo && tutorial == null) tutorial = new Tutorial(Campaign, id => HowtoWindow.HasClip(id));
            // Here and not in ShowBattle: Begin has drawn the HUD once already, and behind the cards it is not there yet.
            hud.Forget();
            RenderBattle();
        }

        // Each card is remembered as it is passed, so leaving halfway still shows the rest next time.
        void NextCard(bool all = false)
        {
            if (!CardOpen) return;
            do
            {
                if (!demo) Campaign.SeeRule(cards[cardAt]);
                cardAt++;
            } while (all && CardOpen);
            if (!CardOpen && metAt != null) { View.LookBack(); metAt = null; }
            if (!demo) CampaignStore.Save(Campaign);
            RenderBattle();
        }

        Pages Window => swept ? sweptWindow : tutorial?.Window;
        Moment Line => swept ? sweptLine : tutorial?.Line;

        // docs/ui/tutorial.md 3-2: while the guide window is up no game input acts. Every Keyboard or Mouse reader in Game checks this (InputGateTests).
        public static bool Frozen => live != null && live.Window != null;

        // window: the bundle's moments, first page on show (two or more show the next button and the page count).
        public void ShowHowto(string[] window, string line)
        {
            swept = window != null || line != null;
            sweptWindow = window == null ? null : new Pages(window.Select(id => new Page(Guide.Of(id), Pin.None)).ToArray());
            sweptLine = line == null ? null : Guide.Of(line);
            RenderBattle();
        }

        // battle-hud.md 6-3: the menu with whatever it opened. The log is not part of it: it unfolds in place.
        bool VeilOpen => menuOpen || rulesOpen || settingsOpen || slots.Open || asking != Ask.None;

        // tutorial.md 1-3: the screen is the player's and nothing plays.
        bool Quiet => !View.IsBusy && !View.Staging && !enemyPlaying && !finished && !OverShown && !CardOpen && !VeilOpen
            && !UnitDetail.IsOpen && !banner.Shown && !input.Dragging
            && Session.Battle.Phase is Phase.Deploy or Phase.Player;

        // Runs with the guide off too, so an ended turn still marks the end guide seen (tutorial.md 2).
        void StepTutorial()
        {
            if (tutorial != null && tutorial.Step(Session, GameSettings.Guide && Quiet, Time.unscaledTime)) CampaignStore.Save(Campaign);
        }

        // Guide windows go first; the look of the board comes before its rule (rule-cards.md 5).
        void Meet()
        {
            if (demo || HowtoWindow.Muted || Window != null || !Quiet) return;
            var b = Session.Battle;
            if (!(Meeting.Next(b, Campaign.Saw, metTurn != b.Turn) is (string, Hex) met)) return;
            metTurn = b.Turn;
            ShowCards(new[] { met.Item1 });
            metAt = met.Item2;
            View.LookAt(met.Item2);
            RenderBattle();
        }

        void SyncHowto() => howto.Show(Window, !swept && tutorial != null && Window != null && !tutorial.CanTurn(Time.unscaledTime));

        // tutorial.md 3-3: the button, Space and Enter turn the page; Esc (skip) closes. Nothing during the first second of a page that opened by itself.
        void TurnHowto(bool skip)
        {
            if (swept) { swept = false; RenderBattle(); return; }
            if (tutorial == null || !tutorial.CanTurn(Time.unscaledTime)) return;
            if (tutorial.Turn(Session, Time.unscaledTime, skip)) CampaignStore.Save(Campaign);
            RenderBattle();
        }

        // tutorial.md 4-6: the line reopens its window, with no lock and nothing remembered on close.
        void ReopenHowto()
        {
            if (Frozen || tutorial == null) return;
            tutorial.Reopen(Time.unscaledTime);
            RenderBattle();
        }

        // tutorial.md 2 look, camera: line endings only the Game layer sees. Rebuilds only when the line or window changed, since steering raises this every frame.
        public static void Raise(Sign what)
        {
            var t = live != null ? live.tutorial : null;
            if (t?.Line == null || live.swept) return;
            var line = t.Line;
            t.Raise(what);
            live.StepTutorial();
            if (t.Line != line || t.Window != null) live.RenderBattle();
        }

        // docs/ui/tutorial.md 3-3: winning or skipping the prologue is what lets the map open from then on.
        void ToCamp()
        {
            if (!intro) { App.GoCamp(Back()); return; }
            Campaign.SeeRule(Guide.Intro);
            CampaignStore.Save(Campaign);
            App.GoCamp(CampNav.FromMenu(Campaign, App.Nav));
        }

        // stage-select.md 5-3 2: the stage just played; a first clear that opened the next one shows it on the map.
        CampNav Back()
        {
            var i = System.Array.FindIndex(Campaign.Stages, x => x.Id == stage?.Id);
            return CampNav.FromBattle(Campaign, Mathf.Max(0, i), over != null && over.Won && over.Result.FirstClear, App.Nav?.Tab ?? -1);
        }

        // settings.md 4-2: speed and HUD size picked in the settings window take hold in this battle.
        void SettingsChanged()
        {
            View.speed = GameSettings.Speed;
            if (!GameSettings.Guide) tutorial?.Clear();
            ToolkitKit.Rezoom(doc.panelSettings, HudZoom);
            FitCameraRect();
            RenderBattle();
        }

        void FitCameraRect()
        {
            if (viewCamera == null) return;
            fittedSize = new Vector2Int(Screen.width, Screen.height);
            // stage-dressing.md 1-4: the world fills the screen behind the HUD; only the board is framed into the board area
            // (.board-area in Battle.uss: 360/150/360/190 px, ui-style.md 1-3), in viewport units with y up.
            var size = ToolkitKit.PanelSize(HudZoom);
            viewCamera.rect = new Rect(0f, 0f, 1f, 1f);
            // Tighter than .board-area (150/190): the top edge clears the moon gauge, its two lines and a tall prop (the boss coffin) on the top row, the bottom the deploy count and hint, or a tight fit puts rows behind them (battle-camera.md 1).
            View.board.FrameInto(new Rect(360f / size.x, 380f / size.y, (size.x - 720f) / size.x, (size.y - 700f) / size.y));
        }

        void RenderBattle()
        {
            if (Session == null) return;
            StepTutorial();
            var st = HudNow();
            hud.Build(hudRoot, Session, st, actions);
            TurnVampire(st.Watched.Count > 0 ? st.Watched[0] : (int?)null);
            SyncHowto();
        }

        int? turnedTo;

        // docs/art/ui-style.md 8-9 1: the vampire turns toward the ally it watches. Again after every move: only once it has played do the models stand where they will.
        void TurnVampire(int? watched)
        {
            if (View.IsBusy) watched = null;
            if (watched == turnedTo) return;
            turnedTo = watched;
            var v = Session.Battle.Vampire;
            var prey = watched is int id ? View.ViewOf(id) : null;
            // A shielded boss looks where its shield is (docs/systems/boss-gimmicks.md 2-5).
            if (v != null && prey != null && v.Facing == null) View.ViewOf(v.Id)?.TurnTo(prey.transform.position, 0.3f);
        }

        HudState HudNow()
        {
            var b = Session.Battle;
            if (VeilOpen) pick = MenuToolkit.Picked(rows = MenuRows(), pick);
            var covered = VeilOpen || CardOpen || UnitDetail.IsOpen || Window != null;
            return new HudState
            {
                Hover = hoverId is int id ? b.Find(id) : null,
                HoverCorpse = hoverCorpse is int cid ? b.Corpses.FirstOrDefault(c => c.Id == cid) : null,
                HoverArrival = hoverArrival is Hex ah && b.Pending.Any(p => p.Col == ah.Col && p.Row == ah.Row)
                    ? b.Pending.First(p => p.Col == ah.Col && p.Row == ah.Row) : (Placement?)null,
                HoverTile = hoverTile,
                HoverReinforce = hoverArrival is Hex rh && !b.Reinforcing ? b.Upcoming.FirstOrDefault(r => r.Hexes.Contains(rh)) : null,
                Speed = View.speed,
                Alt = altDown, EnemyPlaying = enemyPlaying, Playing = View.IsBusy, Asking = asking, RulesOpen = rulesOpen, LogOpen = logOpen, SettingsOpen = settingsOpen, Demo = demo,
                Covered = covered, Rows = VeilOpen ? rows : null, Pick = pick, Slots = slots, AskSlot = askSlot,
                FullMoon = fullMoon, MoonFading = moonFading, Moon = playedMoon,
                Hp = u => View.ViewOf(u.Id) is UnitView v ? Mathf.RoundToInt(v.HpFraction * u.MaxHp) : u.Hp,
                Marks = enemyPlaying ? eatBefore : b.Marks,
                Watched = enemyPlaying || b.Phase != Phase.Player ? System.Array.Empty<int>() : b.Watched().Select(u => u.Id).ToArray(),
                Upgrades = Upgrades,
                Card = CardOpen ? BattleScreen.Card(cards[cardAt]) : null,
                CardAt = cardAt, CardCount = cards.Count, CardAside = CardOpen && metAt != null,
                Line = enemyPlaying || b.Phase == Phase.Over ? null : Line,
                Ring = CardOpen && metAt != null ? metAt : covered || enemyPlaying || b.Phase == Phase.Over || swept ? null : tutorial?.Ring(b),
            };
        }

        IEnumerable<string> Upgrades => (demo ? App.DemoUpgrades : Campaign.Upgrades) ?? Enumerable.Empty<string>();

        // unit-detail.md 2-3: only while the player can act, and not over another window.
        bool DetailAllowed => !View.IsBusy && !enemyPlaying && !OverShown && !VeilOpen && !CardOpen && (Session.Battle.Phase == Phase.Deploy || Session.Battle.Phase == Phase.Player);

        public void ShowDetail(int unitId)
        {
            var u = Session.Battle.Find(unitId);
            if (u != null && DetailAllowed) detail.Show(DetailModel.Of(Session.Battle, u, Upgrades));
        }

        public void ShowDetailOf(string kind)
        {
            var kinds = Session.Battle.Kinds;
            var at = System.Array.IndexOf(kinds, kind);
            if (at >= 0 && DetailAllowed) detail.Browse(kinds, at, k => DetailModel.OfType(k, Upgrades));
        }

        // The T key: the roster row or unit under the pointer, else the selected or inspected unit, else the picked unit type.
        void DetailAtPointer()
        {
            var deploying = Session.Battle.Phase == Phase.Deploy;
            if (deploying && hud.HoverKind != null && ToolkitKit.PointerOverUi(doc)) { ShowDetailOf(hud.HoverKind); return; }
            var id = hoverId ?? Session.SelectedUnit?.Id ?? Session.InspectUnit;
            if (id is int unit) ShowDetail(unit);
            else if (deploying && Session.DeployType != null) ShowDetailOf(Session.DeployType);
        }

        // battle-hud.md 6: Esc closes what is on top, then turns the slot mode off, and only then drops the selection.
        bool CloseBattlePopup()
        {
            if (Window != null) { TurnHowto(true); return true; }
            if (asking != Ask.None) { asking = Ask.None; RenderBattle(); return true; }
            if (UnitDetail.IsOpen) { detail.Close(); return true; }
            if (CardOpen) { NextCard(true); return true; }
            if (VeilOpen) { CloseWindow(); return true; }
            if (logOpen) { logOpen = false; RenderBattle(); return true; }
            // battle-hud.md 6 Esc: with nothing left to close, cancel or deselect, Esc opens the menu.
            if (Session.Mode == SelectMode.None && (Session.Selected != null || Session.Group.Count > 0 || finished)) return false;
            if (Session.Mode == SelectMode.None) { OpenMenu(); return true; }
            input.Act(x => x.ClearMode());
            return true;
        }

        void OnBattleChanged()
        {
            if (!View.IsBusy)
            {
                if (enemyPlaying) playLog?.EnemyEnds(Session.Battle);
                enemyPlaying = false;
                if (fullMoon) { fullMoon = false; moonFading = true; }
                AutoSave();
                // Feeding resets the moon without an event, so catch up with the model once playback is done.
                HearModel(Session.Battle);
                Sound.Mood(PlayedMood);
            }
            RenderBattle();
            moonFading = false;
            if (!finished && Session.Battle.Phase == Phase.Over && !View.IsBusy) Finish();
        }

        void HearModel(Battle b)
        {
            playedMoon = b.Moon;
            playedAwake = b.Vampire != null && !b.Vampire.Asleep;
        }

        MusicMood PlayedMood => BattleSounds.Mood(playedMoon, Rules.MoonWake, playedAwake);

        void OnPlayed(BattleEvent e)
        {
            var previousMoon = playedMoon;
            playedMoon = BattleLight.Played((playedMoon, false), e, Rules.MoonMax).Moon;
            if (previousMoon != playedMoon && !fullMoon) hud.ShowMoonValue(playedMoon);
            if (e.Kind == BattleEventKind.Woke) playedAwake = true;
            Sound.Mood(PlayedMood);
            // The figure takes its new hp right after this.
            if (e.Kind == BattleEventKind.HpChanged) hudRoot.schedule.Execute(RenderBattle);
            if (e.Kind != BattleEventKind.Banner || banner == null) return;
            // The model has already left the full-moon turn while it plays back, so the banner is the only cue (ui-style.md 7-2).
            if (e.BannerKind == BannerKind.FullMoon) { fullMoon = true; RenderBattle(); }
            banner.Show(e.BannerKind, Loc.Text(e.Text));
        }

        void Update()
        {
            if (Session == null) return;
            banner?.Tick();
            if (Screen.width != fittedSize.x || Screen.height != fittedSize.y) FitCameraRect();
            var quiet = Quiet;
            // Banners and camera staging end on a timer, not on a battle change.
            if (quiet && !wasQuiet)
            {
                StepTutorial();
                if (Window != null) RenderBattle();
                Meet();
            }
            wasQuiet = quiet;
            if (Window != null) SyncHowto();
            TrackHover();
            Hotkeys();
        }

        void Hotkeys()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null) return;
            // Every key is read every frame, so one held while a window opened or closed never counts as a press there (KeyEdges).
            var f5 = keys.Pressed("f5", kb.f5Key.isPressed);
            var f8 = keys.Pressed("f8", kb.f8Key.isPressed);
            var enter = keys.Pressed("enter", kb.enterKey.isPressed || kb.numpadEnterKey.isPressed);
            var space = keys.Pressed("space", kb.spaceKey.isPressed);
            var info = keys.Pressed("t", kb.tKey.isPressed);
            var fast = keys.Pressed("f", kb.fKey.isPressed);
            var step = (keys.Pressed("right", kb.rightArrowKey.isPressed) ? 1 : 0) - (keys.Pressed("left", kb.leftArrowKey.isPressed) ? 1 : 0);
            var rowStep = (keys.Pressed("down", kb.downArrowKey.isPressed) ? 1 : 0) - (keys.Pressed("up", kb.upArrowKey.isPressed) ? 1 : 0);
            var digits = new[] { kb.digit1Key, kb.digit2Key, kb.digit3Key, kb.digit4Key, kb.digit5Key, kb.digit6Key, kb.digit7Key, kb.digit8Key, kb.digit9Key };
            var digit = 0;
            for (var i = 0; i < digits.Length; i++) if (keys.Pressed((i + 1).ToString(), digits[i].isPressed)) digit = i + 1;
            if (Window != null) { if (space || enter) TurnHowto(false); return; }
            if (asking != Ask.None) { if (enter || space && asking == Ask.EndTurn) ConfirmAsk(); return; }
            if (slots.Open) { SlotKeys(rowStep, enter); return; }
            // battle-hud.md 6-3 5: the arrows and Enter are the list's while no window is up beside it.
            if (VeilOpen)
            {
                if (rulesOpen || settingsOpen) return;
                if (rowStep != 0) { pick = MenuToolkit.Step(rows, pick, rowStep); RenderBattle(); }
                else if (enter) PressRow(pick);
                return;
            }
            if (f5) QuickSaveNow();
            if (f8) { QuickLoad(); return; }
            if (OverShown) return;
            if (CardOpen)
            {
                if (space || enter) NextCard();
                return;
            }
            if (info) { if (UnitDetail.IsOpen) detail.Close(); else DetailAtPointer(); }
            if (UnitDetail.IsOpen) { detail.Step(step); return; }
            // docs/ui/battle-hud.md 4-5: F cycles enemy playback 1x, 2x, 4x and is remembered.
            if (fast)
            {
                View.speed = View.speed >= 4f ? 1f : View.speed * 2f;
                GameSettings.Speed = View.speed;
                RenderBattle();
            }
            if (View.IsBusy || enemyPlaying) return;
            var b = Session.Battle;
            var kinds = b.Kinds;
            if (digit > 0 && b.Phase == Phase.Deploy) { if (digit <= kinds.Length) actions.Pick(kinds[digit - 1]); }
            else if (digit > 0) BattleScreen.Slots(Session, actions).FirstOrDefault(x => x.Key == digit && x.Ready)?.Act?.Invoke();
            if (space && (b.Phase == Phase.Deploy ? b.Reinforcing || b.Allies.Any() : b.Phase == Phase.Player)) Primary();
        }

        void TrackHover()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            var alt = !Frozen && kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            if (alt && !altDown) Raise(Sign.Alt);
            var m = UnityEngine.InputSystem.Mouse.current;
            var at = m != null && !input.PointerBlocked() ? input.HexAt(m.position.ReadValue()) : null;
            var over = at is Hex h ? Session.Battle.UnitAt(h)?.Id : null;
            var corpse = at is Hex hc && over == null ? Session.Battle.CorpseAt(hc)?.Id : null;
            var arrival = at is Hex ha && over == null && corpse == null && (Session.Battle.Pending.Any(p => p.Col == ha.Col && p.Row == ha.Row)
                || (!Session.Battle.Reinforcing && Session.Battle.Upcoming.Any(r => r.Hexes.Contains(ha)))) ? at : null;
            var tile = at is Hex ht && BattleScreen.TileTerms(Session.Battle, ht).Count > 0 ? at : null;
            input.overlay.SetHover(View.IsBusy || View.Staging || enemyPlaying || input.Dragging ? null : at, alt);
            if (over == hoverId && corpse == hoverCorpse && arrival == hoverArrival && tile == hoverTile && alt == altDown) return;
            var altChanged = alt != altDown;
            hoverId = over;
            hoverCorpse = corpse;
            hoverArrival = arrival;
            hoverTile = tile;
            altDown = alt;
            if (altChanged) RenderBattle();
            else hud.RebuildHover(Session, HudNow(), actions);
        }

        void LateUpdate()
        {
            if (hud == null) return;
            hud.Tick(viewCamera != null ? viewCamera : Camera.main, View);
            sweepBox.style.display = input.Sweep.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            if (!(input.Sweep is Rect box)) return;
            var from = RuntimePanelUtils.ScreenToPanel(sweepBox.panel, new Vector2(box.xMin, Screen.height - box.yMax));
            var to = RuntimePanelUtils.ScreenToPanel(sweepBox.panel, new Vector2(box.xMax, Screen.height - box.yMin));
            sweepBox.style.left = from.x;
            sweepBox.style.top = from.y;
            sweepBox.style.width = to.x - from.x;
            sweepBox.style.height = to.y - from.y;
        }

        void Primary()
        {
            if (View.IsBusy) return;
            var b = Session.Battle;
            if (b.Phase == Phase.Deploy) { if (!b.Reinforcing) playLog.Started(); input.Run(s => s.Start()); input.overlay.Show(Session); }
            else if (b.Phase == Phase.Player)
            {
                if (b.MovesLeft > 0) AskFor(Ask.EndTurn);
                else EndTurn();
            }
            else if (b.Phase == Phase.Over && over != null) ShowOver(true);
        }

        void EndTurn()
        {
            eatBefore = Session.Battle.Marks.ToArray();
            enemyPlaying = true;
            playLog.EnemyBegins();
            input.overlay.EndSelection(Session);
            input.Run(s => s.EndTurn());
        }

        // battle-hud.md 5-8 3: closing the result gives the battle back at once, and it opens again as it ended.
        void ShowOver(bool on)
        {
            overRoot.EnableInClassList("shown", on);
            FadeBattle(on ? 1f : 0f);
            View.StepAside(on ? 1f : 0f);
        }

        void FadeBattle(float k)
        {
            hudRoot.style.opacity = 1f - k;
            input.overlay.Hide(k);
        }

        void Leave()
        {
            if (Session.Battle.Phase == Phase.Player) { AskFor(Ask.Leave); return; }
            if (demo) App.GoMenu(); else ToCamp();
        }

        // battle-hud.md 6-2: the same as the result window's retry, from the turn-one start.
        void Restart()
        {
            if (!View.IsBusy) AskFor(Ask.Restart);
        }

        // battle-hud.md 6-3 (#156): the result window's redeploy, from the menu mid-battle.
        void BackToDeploy()
        {
            if (!View.IsBusy) AskFor(Ask.Redeploy);
        }

        void DropLog(string how)
        {
            if (playLog != null && playLog.Begun && !finished) Debug.Log("플레이 기록: " + playLog.Finish(Session.Battle, how));
        }

        // Leaving for the menu or the camp, and closing the game.
        void OnDestroy() => DropLog("quit");

        void Finish()
        {
            finished = true;
            over = OverInfo.From(Session.Battle, demo, Campaign);
            if (over.Won && intro) Campaign.SeeRule(Guide.Intro);
            if (over.Won && !demo) CampaignStore.Save(Campaign);
            if (!demo) SaveSlots.End();
            Debug.Log("플레이 기록: " + playLog.Finish(Session.Battle, over.Won ? "won" : "lost"));
            Sound.Music(null);
            if (over.Won) Sound.Play(x => x.victory); else Sound.Play(x => x.defeat);
            // The enemy turn plays on behind an open menu, and the result takes the screen from it.
            if (VeilOpen) CloseMenu();
            hud.Over(overRoot, over, actions);
            overRoot.AddToClassList("shown");
        }
    }

    // battle-hud.md 4-1: the turn band, a short rough brush stroke on the HUD's zoomed panel.
    sealed class TurnBand
    {
        // The prototype's 1300 ms phase banner.
        const float Life = 1.3f, W = 1600f, H = 180f, Wipe = 0.18f, Slide = 40f, Drift = 12f, Swap = 0.1f;

        struct Shot { public VisualElement Text; public Color Fill; public float Dir, T0; }

        readonly VisualElement band;
        Shot cur, old;
        float swapAt = -99f;

        public TurnBand(VisualElement band)
        {
            this.band = band;
            cur = new Shot { Text = band.Q("banner-text"), T0 = -99f };
            old = new Shot { Text = band.Q("banner-old"), T0 = -99f };
            band.generateVisualContent += Draw;
        }

        public bool Shown => Time.unscaledTime - cur.T0 < Life;

        public void Show(BannerKind kind, string text)
        {
            var now = Time.unscaledTime;
            if (Shown) { (old, cur) = (cur, old); swapAt = now; }
            var ally = kind is BannerKind.PlayerTurn or BannerKind.Reinforce;
            cur.Fill = Ui.Alpha(ally ? Ui.SteelDim : kind == BannerKind.FullMoon ? Ui.MoonBlood : Ui.BloodDim, 0.92f);
            cur.Dir = ally ? 1f : -1f;
            cur.T0 = now;
            ToolkitKit.Rim(cur.Text, text);
            cur.Text.style.unityFontDefinition = old.Text.style.unityFontDefinition = ToolkitKit.Heavy;
            band.style.display = DisplayStyle.Flex;
            Tick();
        }

        public void Hide() { cur.T0 = old.T0 = swapAt = -99f; band.style.display = DisplayStyle.None; }

        public void Tick()
        {
            if (cur.T0 < 0f) return;
            if (!Shown) { Hide(); return; }
            Pose(cur, 1f);
            Pose(old, OldK);
            band.MarkDirtyRepaint();
        }

        float OldK => 1f - Mathf.Clamp01((Time.unscaledTime - swapAt) / Swap);

        static float Out(float t) => 1f - Mathf.Clamp01((t - 1f) / 0.3f);

        static float Flow(Shot s, float t) => s.Dir * Drift * Mathf.Clamp01((t - Wipe) / (1f - Wipe));

        static void Pose(Shot s, float k)
        {
            var t = Time.unscaledTime - s.T0;
            var w = Mathf.Clamp01(t / Wipe);
            var x = Flow(s, t) - s.Dir * Slide * (1f - w) * (1f - w);
            s.Text.style.translate = new Translate(x, 0f);
            s.Text.style.scale = new Scale(Vector3.one * (t < Wipe ? 1f : Mathf.Lerp(1.08f, 1f, (t - Wipe) / 0.1f)));
            s.Text.style.opacity = k * Mathf.Min(w, Out(t));
        }

        void Draw(MeshGenerationContext ctx)
        {
            var c = ctx.visualElement.contentRect.center;
            if (OldK > 0f) Stroke(ctx.painter2D, c, old, OldK);
            Stroke(ctx.painter2D, c, cur, 1f);
        }

        static void Stroke(Painter2D p, Vector2 c, Shot s, float k)
        {
            var t = Time.unscaledTime - s.T0;
            if (t < 0f || t >= Life) return;
            var a = k * Out(t);
            var at = c + new Vector2(Flow(s, t), 0f);
            var h = H * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01((t - 1f) / 0.3f));
            BattleHud.Brush(p, at, W, h, t / Wipe, s.Dir, Ui.Alpha(s.Fill, s.Fill.a * a), Ui.Alpha(Ui.Ink, 0.35f * a));
            var flash = 0.5f * (1f - (t - Wipe) / 0.2f);
            if (t >= Wipe && flash > 0f) BattleHud.Brush(p, at, W, h, 1f, s.Dir, new Color(1f, 1f, 1f, flash * a), default);
        }
    }
}
