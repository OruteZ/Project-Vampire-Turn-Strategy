using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    public sealed class BattleView : MonoBehaviour
    {
        public BoardView board;
        [Tooltip("Playback speed multiplier; 1 uses the prototype's delays.")]
        public float speed = 1f;

        // Delays copied from the prototype's wait() calls (ms): one walk step 120, strike 380, rise batch 600, coffin opens 700, phase banner 500.
        const float StepSeconds = 0.12f, StrikeSeconds = 0.38f, RiseSeconds = 0.6f, WakeSeconds = 0.7f, BannerSeconds = 0.5f;
        // The fall outlives the camera's longest hold after a death (BattleCamera.HoldFor, 1 s) so CorpseLeft still finds it; a slow clip plays out in full.
        const float FallSeconds = 1.2f;
        // The drain VFX covers the strike and the camera's drain hold (BattleCamera.HoldFor, 0.8 s).
        const float DrainSeconds = 0.78f, FeedSeconds = 0.5f;
        // docs/art/battle-camera.md 1-2: every playback delay is twice the prototype's so the camera can be followed.
        const float Pace = 2f;

        public Battle Battle { get; private set; }
        public event Action<BattleEvent> Played;
        public bool IsBusy => playing || pending.Count > 0;

        readonly Dictionary<int, UnitView> units = new Dictionary<int, UnitView>();
        readonly Dictionary<int, UnitView> corpses = new Dictionary<int, UnitView>();
        readonly Dictionary<Hex, UnitView> falling = new Dictionary<Hex, UnitView>();
        readonly Queue<IReadOnlyList<BattleEvent>> pending = new Queue<IReadOnlyList<BattleEvent>>();
        Transform layer;
        bool playing;
        int? drained;
        BattleCamera director;
        BattleLight lighting;

        ArtCatalog Art => board.art;

        public void Begin(Battle battle)
        {
            StopAllCoroutines();
            pending.Clear();
            playing = false;
            Battle = battle;
            board.Show(battle.Stage);
            if (layer != null) Destroy(layer.gameObject);
            layer = new GameObject("Units").transform;
            layer.SetParent(transform, false);
            units.Clear();
            corpses.Clear();
            foreach (var u in battle.Units) AddUnit(u);
            foreach (var c in battle.Corpses) AddCorpse(c.Id, c.Type, c.Pos);
            if (director == null)
            {
                director = gameObject.AddComponent<BattleCamera>();
                director.Attach(this);
                lighting = gameObject.AddComponent<BattleLight>();
                lighting.Attach(this);
            }
            else director.Snap();
            lighting.Fit();
        }

        public CommandResult Run(Func<Battle, CommandResult> command)
        {
            var result = command(Battle);
            if (!result.Ok) return result;
            pending.Enqueue(result.Events);
            if (Battle.Phase == Phase.Deploy) SyncDeploy();
            if (!playing) StartCoroutine(Drain());
            return result;
        }

        public UnitView ViewOf(int id) => units.TryGetValue(id, out var v) ? v : null;

        readonly HashSet<int> reinforceViews = new HashSet<int>();

        public void SyncDeploy()
        {
            // docs/systems/reinforce.md: mid-battle only the newly placed allies follow the model; the rest is still playing back.
            if (Battle.Reinforcing)
            {
                foreach (var id in new List<int>(reinforceViews))
                    if (Battle.Find(id) == null) { Remove(units, id, 0f); reinforceViews.Remove(id); }
                foreach (var u in Battle.Allies.Where(Battle.IsNewcomer))
                {
                    if (!units.ContainsKey(u.Id)) { AddUnit(u); reinforceViews.Add(u.Id); }
                    units[u.Id].transform.position = Ground(u.Pos);
                }
                return;
            }
            reinforceViews.Clear();
            foreach (var id in new List<int>(units.Keys))
                if (Battle.Find(id) == null) Remove(units, id, 0f);
            foreach (var u in Battle.Units)
            {
                if (!units.ContainsKey(u.Id)) AddUnit(u);
                units[u.Id].transform.position = Ground(u.Pos);
            }
        }

        IEnumerator Drain()
        {
            playing = true;
            while (pending.Count > 0)
            {
                var list = BattleEvent.MovesFirst(pending.Dequeue());
                for (var i = 0; i < list.Count; i++)
                {
                    var run = BattleEvent.WalkRun(list, i);
                    if (run < 2) { yield return Play(list[i]); continue; }
                    yield return PlayTogether(list, i, run);
                    i += run - 1;
                }
            }
            playing = false;
        }

        IEnumerator PlayTogether(IReadOnlyList<BattleEvent> list, int start, int count)
        {
            var left = count;
            var ids = new List<int>();
            for (var k = start; k < start + count; k++)
            {
                ids.Add(list[k].UnitId);
                StartCoroutine(Then(Play(list[k], k == start), () => left--));
            }
            if (director != null) director.FollowGroup(ids);
            while (left > 0) yield return null;
        }

        static IEnumerator Then(IEnumerator play, Action done)
        {
            yield return play;
            done();
        }

        static Vector3 Chest(UnitView v) => v.transform.position + Vector3.up * v.Height * 0.55f;

        float Wait(float seconds) => speed > 0f ? seconds * Pace / speed : 0f;

        IEnumerator Play(BattleEvent e, bool steps = true)
        {
            Played?.Invoke(e);
            Sound.Play(s => BattleSounds.Of(s, e));
            switch (e.Kind)
            {
                case BattleEventKind.Walk:
                    if (!units.TryGetValue(e.UnitId, out var walker)) break;
                    walker.WalkStarts();
                    walker.SetWalking(true);
                    foreach (var h in e.Path)
                    {
                        var from = walker.transform.position;
                        var to = Ground(h);
                        walker.Face(to);
                        if (steps) Sound.Play(walker.Sounds, s => s.step);
                        for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.0001f, Wait(StepSeconds)))
                        {
                            walker.transform.position = board.OnGround(Vector3.Lerp(from, to, t));
                            yield return null;
                        }
                        walker.transform.position = to;
                    }
                    walker.SetWalking(false);
                    yield return Delay(StepSeconds);
                    break;
                case BattleEventKind.Hit:
                    units.TryGetValue(e.UnitId, out var target);
                    if (units.TryGetValue(e.OtherId, out var attacker) && target != null && attacker != target)
                    {
                        attacker.Face(target.transform.position);
                        attacker.Trigger("Attack");
                        Sound.Play(attacker.Sounds, s => s.attack);
                    }
                    if (target != null) { target.Trigger("Hit"); Sound.Play(target.Sounds, s => s.hurt); }
                    if (drained == e.UnitId && target != null && attacker != null) DrainFx.Drain(Chest(target), Chest(attacker), Wait(DrainSeconds));
                    drained = null;
                    yield return Delay(StrikeSeconds);
                    break;
                case BattleEventKind.HpChanged:
                    if (units.TryGetValue(e.UnitId, out var hurt)) hurt.SetHp(e.Value, Battle.Find(e.UnitId)?.MaxHp ?? MaxHpOf(hurt, e.Value));
                    break;
                case BattleEventKind.Popup:
                    if (e.PopupKind == PopupKind.Drain) drained = e.UnitId;
                    if (e.PopupKind == PopupKind.Feed && units.TryGetValue(e.UnitId, out var fed)) DrainFx.Feed(Chest(fed), Wait(FeedSeconds));
                    if (units.TryGetValue(e.UnitId, out var shown)) Popup.Spawn(shown.transform.position + Vector3.up * (shown.Height + 0.6f), Loc.Text(e.Text), e.Style, speed / Pace);
                    break;
                case BattleEventKind.Died:
                    if (units.TryGetValue(e.UnitId, out var dead)) { dead.Trigger("Death"); Sound.Play(dead.Sounds, s => s.death); falling[e.At] = dead; Remove(units, e.UnitId, Mathf.Max(dead.DeathSeconds, Wait(FallSeconds))); }
                    break;
                case BattleEventKind.CorpseLeft:
                    var corpse = CorpseType(e.UnitId);
                    if (corpse != null) AddCorpse(e.UnitId, corpse, e.At);
                    if (corpse != null && falling.TryGetValue(e.At, out var fell) && fell != null) StartCoroutine(ShowAfter(corpses[e.UnitId], fell));
                    if (corpse != null) falling.Remove(e.At);
                    break;
                case BattleEventKind.Buried:
                    Remove(corpses, e.UnitId, 0f);
                    break;
                case BattleEventKind.Rose:
                    var lain = corpses.TryGetValue(e.OtherId, out var lc) ? lc : falling.TryGetValue(e.At, out var lf) ? lf : null;
                    falling.Remove(e.At);
                    var risen = Battle.Find(e.UnitId);
                    if (risen != null)
                    {
                        AddUnit(risen, e.At);
                        var spawn = units[risen.Id];
                        if (lain != null && !corpses.ContainsKey(e.OtherId)) yield return Follow(spawn, lain);
                        else spawn.TakePose(lain);
                        spawn.Rise(Wait(RiseSeconds));
                    }
                    Remove(corpses, e.OtherId, 0f);
                    yield return Delay(RiseSeconds);
                    break;
                case BattleEventKind.Opened:
                    if (board != null) board.OpenDoor(e.At);
                    break;
                case BattleEventKind.LampSet:
                    if (board != null && Battle.Board.Lamps.TryGetValue(e.At, out var radius)) board.PlaceLamp(e.At, radius);
                    break;
                case BattleEventKind.Heaped:
                    if (board != null) board.HeapMound(e.At);
                    break;
                case BattleEventKind.Arrived:
                    var arrived = Battle.Find(e.UnitId);
                    if (arrived != null) AddUnit(arrived, e.At);
                    yield return Delay(RiseSeconds);
                    break;
                case BattleEventKind.Shifted:
                    if (units.TryGetValue(e.UnitId, out var shifted)) shifted.Shift(e.Value == 1 ? Art.wolfLook : null);
                    yield return Delay(WakeSeconds);
                    break;
                case BattleEventKind.Woke:
                    if (units.TryGetValue(e.UnitId, out var woke)) woke.StandUp();
                    yield return Delay(WakeSeconds);
                    break;
                case BattleEventKind.Banner:
                    yield return Delay(BannerSeconds);
                    break;
            }
            if (director != null) yield return Delay(director.HoldFor(e));
        }

        // The falling model and the lying corpse are two views; the corpse shows only once the fall is destroyed (#119), in the pose the fall ended in.
        static IEnumerator ShowAfter(UnitView corpse, UnitView fell)
        {
            yield return Follow(corpse, fell);
            if (corpse != null) corpse.LieDown();
        }

        // A corpse that rises in the same command has no corpse view, so its spawn waits out the fall the same way.
        static IEnumerator Follow(UnitView next, UnitView fell)
        {
            next.gameObject.SetActive(false);
            while (fell != null && next != null) { next.TakePose(fell); yield return null; }
            if (next != null) next.gameObject.SetActive(true);
        }

        static int MaxHpOf(UnitView v, int hp) => v.HpFraction > 0f ? Mathf.RoundToInt(hp / v.HpFraction) : hp;

        // A corpse that rises in the same command is gone from Battle.Corpses by the time playback reaches it; its origin is on the spawn.
        string CorpseType(int corpseId)
        {
            foreach (var c in Battle.Corpses) if (c.Id == corpseId) return c.Type;
            return null;
        }

        IEnumerator Delay(float seconds)
        {
            var w = Wait(seconds);
            if (w > 0f) yield return new WaitForSeconds(w);
        }

        Vector3 Ground(Hex h) => board.Stand(h);

        void AddUnit(Unit u, Hex? at = null)
        {
            var look = u.Role switch
            {
                Role.Minion => Art.Look(u.Minion),
                Role.Vampire => Art.vampireLook,
                Role.Escort => Art.Look(u.Kind),
                _ => Art.Look(u.Type),
            };
            // docs/art/unit-visuals.md 4: allies face the enemy side (north, +Z), enemies face south.
            var yaw = u.Side == Side.Ally ? 0f : 180f;
            var view = UnitView.Create(Art, look, layer, u.Id, Ground(at ?? u.Pos), yaw, u.Role != Role.Spawn, u.Asleep);
            view.Ring(u.Role == Role.Spawn ? Screens.Ui.Spawn : u.Side == Side.Ally ? Screens.Ui.Steel : Screens.Ui.Blood);
            if (u.Wolf) view.Shift(Art.wolfLook);
            view.SetHp(u.Hp, u.MaxHp);
            view.Sounds = u.Role == Role.Spawn ? Art.sound?.spawn : look.sounds;
            units[u.Id] = view;
        }

        void AddCorpse(int id, string type, Hex at)
        {
            var view = UnitView.Create(Art, Art.Look(type), layer, -id, Ground(at), 20f, false);
            view.name = "Corpse " + id;
            view.LieDown();
            corpses[id] = view;
        }

        static void Remove(Dictionary<int, UnitView> from, int id, float after)
        {
            if (!from.TryGetValue(id, out var v)) return;
            from.Remove(id);
            v.transform.SetParent(null, true);
            Destroy(v.gameObject, after);
        }

        public List<string> Mismatches()
        {
            var problems = new List<string>();
            if (IsBusy) { problems.Add("still playing"); return problems; }
            foreach (var u in Battle.Units)
            {
                if (!units.TryGetValue(u.Id, out var v)) { problems.Add($"unit {u.Id} {u.Name.Key} has no view"); continue; }
                if (Vector3.Distance(v.transform.position, Ground(u.Pos)) > 0.05f) problems.Add($"unit {u.Id} {u.Name.Key} drawn away from {u.Pos}");
                if (Mathf.Abs(v.HpFraction - Mathf.Clamp01((float)u.Hp / u.MaxHp)) > 0.001f) problems.Add($"unit {u.Id} {u.Name.Key} hp bar {v.HpFraction:F2} vs {u.Hp}/{u.MaxHp}");
                if (v.Lying != u.Asleep) problems.Add($"unit {u.Id} {u.Name.Key} lying={v.Lying} asleep={u.Asleep}");
            }
            foreach (var id in units.Keys) if (Battle.Find(id) == null) problems.Add($"view {id} has no unit");
            foreach (var c in Battle.Corpses)
            {
                if (!corpses.TryGetValue(c.Id, out var v)) { problems.Add($"corpse {c.Id} {c.Name.Key} has no view"); continue; }
                if (Vector3.Distance(v.transform.position, Ground(c.Pos)) > 0.05f) problems.Add($"corpse {c.Id} drawn away from {c.Pos}");
            }
            foreach (var id in corpses.Keys)
            {
                var found = false;
                foreach (var c in Battle.Corpses) if (c.Id == id) found = true;
                if (!found) problems.Add($"corpse view {id} has no corpse");
            }
            return problems;
        }
    }
}
