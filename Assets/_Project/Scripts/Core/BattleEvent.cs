using System.Collections.Generic;

namespace VampireSpawn.Core
{
    public enum BattleEventKind { Log, Banner, Walk, Popup, Hit, Hint, Died, Rose, Woke, HpChanged, Buried, Arrived, Opened, LampSet, Heaped, PropHit, PropUsed, Rolled, PreyMarked, ReinforcementCalled, Roused, Faced, BarBroken, Blinked, Laid, Rallied }

    public enum BannerKind { PlayerTurn, EnemyTurn, Coffin, FullMoon, Reinforce }

    // Feed is the vampire's own heal after a drain, kept apart from a Mend heal so the view can tell them apart.
    public enum PopupKind { Damage, Heal, Feed, Execute, Bury, Drain, DrainFailed, Horn, BarBroken, Bell, Chain, Rally }

    public readonly struct BattleEvent
    {
        public readonly BattleEventKind Kind;
        public readonly int UnitId, OtherId, Value;
        // Hit: whom the blow was meant for, when another took it (docs/systems/boss-gimmicks.md 6); else 0.
        public readonly int AimedId;
        public readonly Message Text;
        public readonly string Style;
        public readonly IReadOnlyList<Hex> Path;
        public readonly Hex At;
        // A Hit by a silver bolt (docs/content/units.md 3-4).
        public readonly bool Silver;

        public BannerKind BannerKind => (BannerKind)Value;
        public PopupKind PopupKind => (PopupKind)Value;
        bool Abreast => Kind == BattleEventKind.Walk && Value == 1;

        BattleEvent(BattleEventKind kind, int unitId = 0, Message text = default, string style = null, IReadOnlyList<Hex> path = null,
            int otherId = 0, int value = 0, Hex at = default, bool silver = false, int aimed = 0)
        {
            Kind = kind; UnitId = unitId; Text = text; Style = style; Path = path; OtherId = otherId; Value = value; At = at; Silver = silver; AimedId = aimed;
        }

        public static BattleEvent Log(Message text, string style) => new BattleEvent(BattleEventKind.Log, text: text, style: style);
        public static BattleEvent Banner(BannerKind kind, Message text) =>
            new BattleEvent(BattleEventKind.Banner, text: text, style: kind == BannerKind.PlayerTurn ? "player" : "enemy", value: (int)kind);
        // abreast: sent together with the walk before it, so the two play at once even over shared hexes (docs/ui/battle-hud.md 3-11 6).
        public static BattleEvent Walk(int unitId, IReadOnlyList<Hex> path, Hex from, bool abreast = false) =>
            new BattleEvent(BattleEventKind.Walk, unitId, path: path, at: from, value: abreast ? 1 : 0);
        // by: who rang the bell or threw the chain.
        public static BattleEvent Popup(int unitId, PopupKind kind, Message text, int by = 0) =>
            new BattleEvent(BattleEventKind.Popup, unitId, text, kind == PopupKind.Damage ? "dmg" : kind == PopupKind.Drain ? "blood" : "heal", otherId: by, value: (int)kind);
        public static BattleEvent Hit(int unitId, int attackerId, int damage = 0, bool silver = false, int aimed = 0) => new BattleEvent(BattleEventKind.Hit, unitId, otherId: attackerId, value: damage, silver: silver, aimed: aimed);
        public static BattleEvent Hint(Message text) => new BattleEvent(BattleEventKind.Hint, text: text);
        public static BattleEvent Died(int unitId, Hex at) => new BattleEvent(BattleEventKind.Died, unitId, at: at);
        // corpseId: the stage's corpse, or the id of the ally that fell there and rose at once (docs/systems/spawn.md 7).
        public static BattleEvent Rose(int unitId, int corpseId, Hex at) => new BattleEvent(BattleEventKind.Rose, unitId, otherId: corpseId, at: at);
        // The body of an ally that will rise next enemy phase (docs/systems/spawn.md 7-1).
        public static BattleEvent Laid(int corpseId, Hex at) => new BattleEvent(BattleEventKind.Laid, corpseId, at: at);
        public static BattleEvent Woke(int unitId) => new BattleEvent(BattleEventKind.Woke, unitId);
        public static BattleEvent Roused(int unitId) => new BattleEvent(BattleEventKind.Roused, unitId);
        public static BattleEvent PreyMarked(int targetId, int vampireId) => new BattleEvent(BattleEventKind.PreyMarked, targetId, otherId: vampireId);
        // at: the neighbour it turned toward (docs/systems/boss-gimmicks.md 2-3).
        public static BattleEvent Faced(int unitId, Hex at) => new BattleEvent(BattleEventKind.Faced, unitId, at: at);
        // value: the health bars the boss has left, the fresh one included.
        public static BattleEvent BarBroken(int unitId, int left) => new BattleEvent(BattleEventKind.BarBroken, unitId, value: left);
        // Moved to at without walking there (docs/systems/boss-gimmicks.md 1-1, 7).
        // far: the boss falls back to its next perch, and the view flies it there (docs/art/vfx.md 5).
        public static BattleEvent Blinked(int unitId, Hex at, bool far = false) => new BattleEvent(BattleEventKind.Blinked, unitId, at: at, value: far ? 1 : 0);
        // path: where the guards it wakes lie. Their Roused events follow.
        public static BattleEvent Rallied(int unitId, IReadOnlyList<Hex> path, bool stand = false) =>
            new BattleEvent(BattleEventKind.Rallied, unitId, new Message(stand ? "popup.stand" : "popup.rally"), path: path, value: (int)PopupKind.Rally);
        public static BattleEvent HpChanged(int unitId, int hp) => new BattleEvent(BattleEventKind.HpChanged, unitId, value: hp);
        public static BattleEvent Buried(int corpseId, Hex at) => new BattleEvent(BattleEventKind.Buried, corpseId, at: at);
        public static BattleEvent Opened(Hex at) => new BattleEvent(BattleEventKind.Opened, at: at);
        public static BattleEvent LampSet(Hex at) => new BattleEvent(BattleEventKind.LampSet, at: at);
        public static BattleEvent Heaped(Hex at) => new BattleEvent(BattleEventKind.Heaped, at: at);
        // value: what a fence or a mound has left; 0 is followed by its PropUsed (docs/systems/props.md 6).
        public static BattleEvent PropHit(int unitId, Hex at, int left) => new BattleEvent(BattleEventKind.PropHit, unitId, at: at, value: left);
        // value: the Terrain the tile held before it was used.
        public static BattleEvent PropUsed(int unitId, Hex at, int terrain) => new BattleEvent(BattleEventKind.PropUsed, unitId, at: at, value: terrain);
        public static BattleEvent Rolled(Hex from, IReadOnlyList<Hex> path) => new BattleEvent(BattleEventKind.Rolled, path: path, at: from);
        public static BattleEvent Arrived(int unitId, Hex at) => new BattleEvent(BattleEventKind.Arrived, unitId, at: at);
        public static BattleEvent ReinforcementCalled() => new BattleEvent(BattleEventKind.ReinforcementCalled);

        // docs/art/battle-camera.md 4-1: how many walks from start can play at once (consecutive, no shared hex); 0 if start is not a walk.
        public static int WalkRun(IReadOnlyList<BattleEvent> events, int start)
        {
            var used = new HashSet<Hex>();
            var n = 0;
            for (var i = start; i < events.Count && events[i].Kind == BattleEventKind.Walk; i++, n++)
            {
                var hexes = new List<Hex>(events[i].Path) { events[i].At };
                if (n > 0 && !events[i].Abreast && hexes.Exists(used.Contains)) break;
                used.UnionWith(hexes);
            }
            return n;
        }

        // docs/art/battle-camera.md 4-2: walks play before the attack events they can skip; a walk tangled with them stays and walls the rest.
        public static List<BattleEvent> MovesFirst(IReadOnlyList<BattleEvent> events)
        {
            var result = new List<BattleEvent>(events.Count);
            var pinned = new HashSet<int>();
            var at = 0;
            for (var i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (e.Kind != BattleEventKind.Walk)
                {
                    result.Add(e);
                    if (!Skippable(e.Kind) || pinned.Contains(e.UnitId)) at = result.Count;
                    continue;
                }
                if (CanSkip(events, i, result, at)) result.Insert(at++, e);
                else { result.Add(e); pinned.Add(e.UnitId); at = result.Count; }
            }
            return result;
        }

        static bool Skippable(BattleEventKind k) => k is BattleEventKind.Log or BattleEventKind.Hint or BattleEventKind.Hit
            or BattleEventKind.HpChanged or BattleEventKind.Popup or BattleEventKind.Died;

        static bool CanSkip(IReadOnlyList<BattleEvent> events, int i, List<BattleEvent> result, int at)
        {
            var w = events[i];
            for (var j = i + 1; j < events.Count; j++)
            {
                if (events[j].Kind == BattleEventKind.Log) continue;
                if (events[j].Kind != BattleEventKind.Walk && events[j].UnitId == w.UnitId) return false;
                break;
            }
            var hexes = new HashSet<Hex>(w.Path) { w.At };
            for (var j = at; j < result.Count; j++)
            {
                var s = result[j];
                if (s.UnitId == w.UnitId || (s.Kind == BattleEventKind.Hit && s.OtherId == w.UnitId)) return false;
                if (s.Kind == BattleEventKind.Died && hexes.Contains(s.At)) return false;
            }
            return true;
        }

        public override string ToString() => Kind switch
        {
            BattleEventKind.Log => "log|" + Text + "|" + Style,
            BattleEventKind.Banner => "banner|" + Text + "|" + Style,
            BattleEventKind.Walk => "walk|" + UnitId + "|" + string.Join(" ", Path),
            BattleEventKind.Popup => "popup|" + UnitId + "|" + Text + "|" + Style,
            BattleEventKind.Hit => "hit|" + UnitId,
            BattleEventKind.Hint => "hint|" + Text,
            BattleEventKind.Died => "died|" + UnitId + "|" + At,
            BattleEventKind.Rose => "rose|" + UnitId + "|" + OtherId + "|" + At,
            BattleEventKind.Laid => "laid|" + UnitId + "|" + At,
            BattleEventKind.Woke => "woke|" + UnitId,
            BattleEventKind.Roused => "roused|" + UnitId,
            BattleEventKind.Faced => "faced|" + UnitId + "|" + At,
            BattleEventKind.BarBroken => "bar|" + UnitId + "|" + Value,
            BattleEventKind.Blinked => "blinked|" + UnitId + "|" + At,
            BattleEventKind.Rallied => "rallied|" + UnitId + "|" + string.Join(" ", Path),
            BattleEventKind.PreyMarked => "prey|" + UnitId + "|" + OtherId,
            BattleEventKind.Buried => "buried|" + UnitId + "|" + At,
            BattleEventKind.Arrived => "arrived|" + UnitId + "|" + At,
            BattleEventKind.Opened => "opened|" + At,
            BattleEventKind.LampSet => "lamp|" + At,
            BattleEventKind.Heaped => "mound|" + At,
            BattleEventKind.PropHit => "prophit|" + UnitId + "|" + At + "|" + Value,
            BattleEventKind.PropUsed => "prop|" + UnitId + "|" + At + "|" + Value,
            BattleEventKind.Rolled => "rolled|" + At + "|" + string.Join(" ", Path),
            BattleEventKind.ReinforcementCalled => "called",
            _ => "hp|" + UnitId + "|" + Value,
        };
    }

    public readonly struct CommandResult
    {
        public readonly bool Ok;
        public readonly Message Reason;
        public readonly IReadOnlyList<BattleEvent> Events;

        CommandResult(bool ok, Message reason, IReadOnlyList<BattleEvent> events)
        {
            Ok = ok; Reason = reason; Events = events;
        }

        public static CommandResult Done(List<BattleEvent> events) => new CommandResult(true, default, events.ToArray());
        public static CommandResult Rejected(Message reason) => new CommandResult(false, reason, System.Array.Empty<BattleEvent>());
    }
}
