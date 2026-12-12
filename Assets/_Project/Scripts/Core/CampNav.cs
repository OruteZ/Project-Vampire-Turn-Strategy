using System.Linq;

namespace VampireSpawn.Core
{
    public enum CampLayer { Map, Info, Barracks }

    public enum CampKey { Up, Down, Left, Right, Enter, Esc, Barracks, PickStage, EmptyMap, Close, Reset, Buy, Tab, Face, Floor }

    // stage-select.md 5-4: the map's two faces, the road (1~10) and the castle (11~20).
    public enum CampFace { Road, Castle }
    public enum CampFloor { Road, Exterior, Basement, First, Second }

    public enum CampDo { None, Redraw, Buy, Reset, March, Menu }

    public enum TabState { Hidden, Locked, Open }

    public enum CampConfirm { None, Reset, Buy }

    public readonly struct CampInput
    {
        public readonly CampKey Key;
        public readonly int Index;
        public readonly string Id;
        public readonly float Now;

        CampInput(CampKey key, int index = -1, string id = null, float now = 0f) { Key = key; Index = index; Id = id; Now = now; }

        public static CampInput Of(CampKey key, float now) => new CampInput(key, now: now);
        public static CampInput Pick(int stage, float now) => new CampInput(CampKey.PickStage, stage, now: now);
        public static CampInput Tab(int tab, float now) => new CampInput(CampKey.Tab, tab, now: now);
        public static CampInput Floor(CampFloor floor, float now) => new CampInput(CampKey.Floor, (int)floor, now: now);
        public static CampInput Buy(string upgrade, float now) => new CampInput(CampKey.Buy, id: upgrade, now: now);
    }

    // docs/ui/stage-select.md 5 and docs/ui/upgrade.md 4·6: the camp screen's layers as one value. Barracks sits over Map or Info,
    // so closing it needs no memory of where it came from. Only one confirm dialog is up at a time.
    public readonly struct CampNav
    {
        public const int CastleFrom = 10;
        public static readonly CampFloor[] CastleFloors = { CampFloor.Exterior, CampFloor.Basement, CampFloor.First, CampFloor.Second };

        public readonly int Stage, Tab;
        public readonly bool Info, Barracks;
        public readonly CampConfirm Armed;
        public readonly string ArmedId;

        CampNav(int stage, bool info, bool barracks, int tab, CampConfirm armed = CampConfirm.None, string armedId = null)
        {
            Stage = stage; Info = info; Barracks = barracks; Tab = tab; Armed = armed; ArmedId = armedId;
        }

        public CampFace Face => FaceOf(Stage);
        public CampFloor Floor => FloorOf(Stage);

        public static CampFace FaceOf(int stage) => stage >= CastleFrom ? CampFace.Castle : CampFace.Road;

        public static CampFloor FloorOf(int stage) => stage switch
        {
            < CastleFrom => CampFloor.Road,
            < 13 => CampFloor.Exterior,
            13 => CampFloor.Basement,
            14 or 15 or 17 => CampFloor.First,
            _ => CampFloor.Second
        };

        public CampLayer Layer => Barracks ? CampLayer.Barracks : Info ? CampLayer.Info : CampLayer.Map;
        public bool ResetArmed => Armed == CampConfirm.Reset;
        public string BuyArmed => Armed == CampConfirm.Buy ? ArmedId : null;

        static int Last => Campaign.Stages.Length - 1;

        // 5-3 1: the stage picked last this run, else the first open stage not yet cleared, else the last.
        public static CampNav FromMenu(Campaign c, CampNav? previous)
        {
            if (previous is CampNav p) return new CampNav(p.Stage, false, false, p.Tab);
            return new CampNav(DefaultStage(c), false, false, -1);
        }

        // 5-3 2: a first clear that opened a new stage shows the map on it; anything else reopens that stage's info.
        public static CampNav FromBattle(Campaign c, int stage, bool firstClear, int tab)
        {
            var opened = firstClear && stage < Last && c.StageOpen(stage + 1);
            return opened ? new CampNav(stage + 1, false, false, tab) : new CampNav(stage, true, false, tab);
        }

        public static CampNav AfterReset() => new CampNav(0, false, false, -1);

        public static int DefaultStage(Campaign c)
        {
            for (var i = 0; i < Campaign.Stages.Length; i++) if (c.StageOpen(i) && !c.IsCleared(Campaign.Stages[i])) return i;
            return Last;
        }

        // An unopened floor can be previewed. Its first stage anchors the camera while Enter and Pick stay locked.
        public static int DefaultStage(Campaign c, CampFace face, CampFloor? floor = null)
        {
            var from = face == CampFace.Castle ? CastleFrom : 0;
            var to = face == CampFace.Castle ? Last : CastleFrom - 1;
            var first = -1;
            var open = -1;
            for (var i = from; i <= to; i++)
            {
                if (floor.HasValue && FloorOf(i) != floor.Value) continue;
                if (first < 0) first = i;
                if (!c.StageOpen(i)) continue;
                if (!c.IsCleared(Campaign.Stages[i])) return i;
                open = i;
            }
            return open >= 0 ? open : first;
        }

        public static TabState TabOf(Campaign c, string kind)
        {
            if (c.UpgradesOpen(kind)) return TabState.Open;
            var at = GameData.Type(kind).UnlockAt - 1;
            return at >= 0 && at <= Last && c.StageOpen(at) ? TabState.Locked : TabState.Hidden;
        }

        // Unit types that can pick a branch now (stage-select.md 6 badge; one branch per type).
        public static int Affordable(Campaign c, string kind = null) =>
            GameData.Types.Count(t => (kind == null || t.Key == kind) && GameData.Branches(t.Key).Any(c.CanBuy));

        // upgrade.md 4-5: the tab picked last this run, else the first with something to buy, else the first open, else the first.
        public static int DefaultTab(Campaign c, int previous)
        {
            var kinds = GameData.Types.Select(t => t.Key).ToArray();
            if (previous >= 0 && previous < kinds.Length && TabOf(c, kinds[previous]) != TabState.Hidden) return previous;
            for (var i = 0; i < kinds.Length; i++) if (Affordable(c, kinds[i]) > 0) return i;
            for (var i = 0; i < kinds.Length; i++) if (TabOf(c, kinds[i]) == TabState.Open) return i;
            return 0;
        }

        CampNav With(int? stage = null, bool? info = null, bool? barracks = null, int? tab = null) =>
            new CampNav(stage ?? Stage, info ?? Info, barracks ?? Barracks, tab ?? Tab);

        CampNav Arm(CampConfirm kind, string id) => new CampNav(Stage, Info, Barracks, Tab, kind, id);

        public (CampNav next, CampDo act) Step(Campaign c, CampInput input)
        {
            var calm = With();
            // ui-style.md 6: while a confirm dialog is up, Enter or the same press again does it and every other input only closes the dialog.
            if (ResetArmed)
                return input.Key == CampKey.Enter || input.Key == CampKey.Reset ? (calm, CampDo.Reset) : (calm, CampDo.Redraw);
            if (BuyArmed != null)
                return input.Key == CampKey.Enter || input.Key == CampKey.Buy && input.Id == BuyArmed ? (calm, CampDo.Buy) : (calm, CampDo.Redraw);
            switch (input.Key)
            {
                case CampKey.Up:
                case CampKey.Down:
                    if (Barracks) return (calm, CampDo.None);
                    var to = System.Math.Max(0, System.Math.Min(Last, Stage + (input.Key == CampKey.Up ? 1 : -1)));
                    // Locked stages have no marker (#168) and no info (#48), so stepping stops before one.
                    return to == Stage || !c.StageOpen(to) ? (calm, CampDo.None) : (calm.With(stage: to), CampDo.Redraw);
                case CampKey.Left:
                case CampKey.Right:
                    var dir = input.Key == CampKey.Right ? 1 : -1;
                    return Barracks ? calm.StepTab(c, dir) : calm.StepFloor(c, Floor + dir);
                case CampKey.Floor:
                    return calm.StepFloor(c, (CampFloor)input.Index);
                case CampKey.Tab:
                    if (!Barracks || input.Index < 0 || input.Index >= GameData.Types.Length || TabOf(c, GameData.Types[input.Index].Key) == TabState.Hidden)
                        return (calm, CampDo.None);
                    return (calm.With(tab: input.Index), CampDo.Redraw);
                case CampKey.Face:
                    if (Layer != CampLayer.Map || !c.StageOpen(CastleFrom)) return (calm, CampDo.None);
                    return (calm.With(stage: DefaultStage(c, Face == CampFace.Road ? CampFace.Castle : CampFace.Road)), CampDo.Redraw);
                case CampKey.Enter:
                    if (Barracks) return (calm, CampDo.None);
                    if (!c.StageOpen(Stage)) return (calm, CampDo.None);
                    return Info ? (calm, CampDo.March) : (calm.With(info: true), CampDo.Redraw);
                case CampKey.Esc:
                    if (Barracks) return (calm.With(barracks: false), CampDo.Redraw);
                    if (Info) return (calm.With(info: false), CampDo.Redraw);
                    return (calm, CampDo.Menu);
                case CampKey.Close:
                    if (Barracks) return (calm.With(barracks: false), CampDo.Redraw);
                    if (Info) return (calm.With(info: false), CampDo.Redraw);
                    return (calm, CampDo.None);
                case CampKey.Barracks:
                    return Barracks ? (calm.With(barracks: false), CampDo.Redraw) : (calm.With(barracks: true, tab: DefaultTab(c, Tab)), CampDo.Redraw);
                case CampKey.PickStage:
                    if (Barracks || input.Index < 0 || input.Index > Last || !c.StageOpen(input.Index)) return (calm, CampDo.None);
                    return (calm.With(stage: input.Index, info: true), CampDo.Redraw);
                case CampKey.EmptyMap:
                    return Info && !Barracks ? (calm.With(info: false), CampDo.Redraw) : (calm, CampDo.None);
                case CampKey.Reset:
                    if (Layer != CampLayer.Map) return (calm, CampDo.None);
                    return (Arm(CampConfirm.Reset, null), CampDo.Redraw);
                case CampKey.Buy:
                    if (!Barracks || input.Id == null) return (calm, CampDo.None);
                    return (Arm(CampConfirm.Buy, input.Id), CampDo.Redraw);
            }
            return (calm, CampDo.None);
        }

        (CampNav, CampDo) StepFloor(Campaign c, CampFloor floor)
        {
            if (Layer != CampLayer.Map || Face != CampFace.Castle || !c.StageOpen(CastleFrom) || floor == Floor)
                return (this, CampDo.None);
            var stage = DefaultStage(c, CampFace.Castle, floor);
            return stage < 0 ? (this, CampDo.None) : (With(stage: stage), CampDo.Redraw);
        }

        (CampNav, CampDo) StepTab(Campaign c, int dir)
        {
            var n = GameData.Types.Length;
            for (var i = Tab + dir; i >= 0 && i < n; i += dir)
                if (TabOf(c, GameData.Types[i].Key) != TabState.Hidden) return (With(tab: i), CampDo.Redraw);
            return (this, CampDo.None);
        }
    }
}
