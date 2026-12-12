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
        // docs/art/vfx.md 4, before pace: fly 0.8 s, bite 1.2 s, fly back 0.6 s at 1x.
        const float FlySeconds = 0.4f, BiteSeconds = 0.6f, ReturnSeconds = 0.3f, FeedSeconds = 0.5f;
        // Model of every view, kept after death: a hit's effect needs the sides, range and kind of both units (docs/art/vfx.md 3).
        readonly Dictionary<int, Unit> models = new Dictionary<int, Unit>();
        // docs/art/battle-camera.md 1-2: every playback delay is twice the prototype's so the camera can be followed.
        const float Pace = 2f;

        public Battle Battle { get; private set; }
        public event Action<BattleEvent> Played;
        public bool IsBusy => playing || pending.Count > 0 || swarm != null;
        public bool Staging => director != null && director.Staging;

        readonly Dictionary<int, UnitView> units = new Dictionary<int, UnitView>();
        readonly Dictionary<int, UnitView> corpses = new Dictionary<int, UnitView>();
        readonly Dictionary<Hex, UnitView> falling = new Dictionary<Hex, UnitView>();
        readonly Queue<IReadOnlyList<BattleEvent>> pending = new Queue<IReadOnlyList<BattleEvent>>();
        Transform layer;
        bool playing;
        int? drained;
        // The drain's bats while they fly; the vampire's view is hidden until they land back.
        Transform swarm;
        // Last unit that swung, cleared by a walk: a hit with no attacker right after an alchemist is its splash, otherwise a trap.
        int striker;
        int riteBy;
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
            // Doors, mounds, lamps and used tile props are drawn only from events, so a loaded battle (battle-hud.md 6-4) catches up here.
            var fresh = new Board(battle.Stage.Map);
            foreach (var h in battle.Board.Cells.Where(h => battle.Board.At(h) != fresh.At(h)))
                // An empty roll takes a pushed boulder off the board at once.
                if (fresh.At(h) >= Core.Terrain.Tower) { board.UseProp(h); StartCoroutine(board.Roll(h, new Hex[0])); }
                else if (battle.Board.At(h) == Core.Terrain.Plain) board.OpenDoor(h);
                else if (battle.Board.At(h) == Core.Terrain.Gap) board.HeapMound(h);
            foreach (var l in battle.Board.Lamps) board.PlaceLamp(l.Key, l.Value);
            if (layer != null) Destroy(layer.gameObject);
            layer = new GameObject("Units").transform;
            layer.SetParent(transform, false);
            units.Clear();
            corpses.Clear();
            models.Clear();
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

        float Wait(float seconds) => speed > 0f ? seconds * Pace / speed : 0f;

        IEnumerator Play(BattleEvent e, bool steps = true)
        {
            // vfx.md 4-5: the drained ally falls while the bats fly back; anything else waits for the vampire to reappear.
            while (swarm != null && e.Kind != BattleEventKind.Died && e.Kind != BattleEventKind.CorpseLeft && e.Kind != BattleEventKind.HpChanged) yield return null;
            Played?.Invoke(e);
            Sound.Play(s => BattleSounds.Of(s, e));
            switch (e.Kind)
            {
                case BattleEventKind.Walk:
                    striker = 0;
                    if (!units.TryGetValue(e.UnitId, out var walker)) break;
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
                    units.TryGetValue(e.OtherId, out var attacker);
                    if (drained == e.UnitId && target != null && attacker != null)
                    {
                        drained = null;
                        yield return Bite(e, attacker, target);
                        break;
                    }
                    drained = null;
                    if (attacker != null && target != null && attacker != target)
                    {
                        attacker.Face(target.transform.position);
                        attacker.Trigger("Attack");
                        Sound.Play(attacker.Sounds, s => s.attack, l => l.attackMs);
                    }
                    if (target != null) { target.Trigger("Hit"); Sound.Play(target.Sounds, s => s.impact, l => l.impactMs); Sound.Play(target.Sounds, s => s.hurt, l => l.hurtMs); }
                    if (target != null) HitFx(e, target);
                    yield return Delay(StrikeSeconds);
                    break;
                case BattleEventKind.HpChanged:
                    if (units.TryGetValue(e.UnitId, out var hurt)) hurt.SetHp(e.Value, Battle.Find(e.UnitId)?.MaxHp ?? MaxHpOf(hurt, e.Value));
                    break;
                case BattleEventKind.Popup:
                    if (e.PopupKind == PopupKind.Drain) drained = e.UnitId;
                    if (e.PopupKind == PopupKind.Bury) riteBy = e.UnitId;
                    if (units.TryGetValue(e.UnitId, out var popped))
                    {
                        if (e.PopupKind == PopupKind.Feed) GroundFx.Feed(popped.transform.position, Wait(FeedSeconds));
                        if (e.PopupKind == PopupKind.Heal) BattleFx.Heal(popped.transform.position, Wait(FeedSeconds));
                        if (e.PopupKind == PopupKind.DrainFailed) BattleFx.Repel(popped.transform.position, Wait(FeedSeconds));
                    }
                    if (units.TryGetValue(e.UnitId, out var shown)) Popup.Spawn(shown.transform.position + Vector3.up * (shown.Height + 0.6f), Loc.Text(e.Text), e.Style, speed / Pace);
                    break;
                case BattleEventKind.Died:
                    if (units.TryGetValue(e.UnitId, out var dead)) { BattleFx.Earth(dead.transform.position); dead.Trigger("Death"); Sound.Play(dead.Sounds, s => s.death); falling[e.At] = dead; Remove(units, e.UnitId, Mathf.Max(dead.DeathSeconds, Wait(FallSeconds))); }
                    break;
                case BattleEventKind.CorpseLeft:
                    var corpse = CorpseType(e.UnitId);
                    if (corpse != null) AddCorpse(e.UnitId, corpse, e.At);
                    if (corpse != null && falling.TryGetValue(e.At, out var fell) && fell != null) StartCoroutine(ShowAfter(corpses[e.UnitId], fell));
                    if (corpse != null) falling.Remove(e.At);
                    break;
                case BattleEventKind.Buried:
                    BattleFx.Earth(Ground(e.At));
                    Remove(corpses, e.UnitId, 0f);
                    break;
                case BattleEventKind.Rose:
                    var lain = corpses.TryGetValue(e.OtherId, out var lc) ? lc : falling.TryGetValue(e.At, out var lf) ? lf : null;
                    falling.Remove(e.At);
                    BattleFx.Rise(Ground(e.At));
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
                    BattleFx.Earth(Ground(e.At));
                    break;
                case BattleEventKind.LampSet:
                    if (board != null && Battle.Board.Lamps.TryGetValue(e.At, out var radius)) board.PlaceLamp(e.At, radius);
                    break;
                case BattleEventKind.Heaped:
                    if (board != null) board.HeapMound(e.At);
                    BattleFx.Earth(Ground(e.At));
                    break;
                case BattleEventKind.PropUsed:
                    if (board != null) board.UseProp(e.At);
                    if (e.Value != (int)Core.Terrain.Brazier) BattleFx.Earth(Ground(e.At));
                    break;
                case BattleEventKind.Rolled:
                    if (board != null) yield return board.Roll(e.At, e.Path);
                    break;
                case BattleEventKind.Arrived:
                    var arrived = Battle.Find(e.UnitId);
                    if (arrived != null) { AddUnit(arrived, e.At); units[arrived.Id].Rise(Wait(RiseSeconds)); }
                    BattleFx.Earth(Ground(e.At));
                    yield return Delay(RiseSeconds);
                    break;
                case BattleEventKind.Shifted:
                    if (units.TryGetValue(e.UnitId, out var shifted)) { BattleFx.Shift(Body(shifted)); shifted.Shift(e.Value == 1 ? Art.wolfLook : null); }
                    yield return Delay(WakeSeconds);
                    break;
                case BattleEventKind.Woke:
                    if (director != null) yield return Delay(director.LeadFor(e));
                    if (units.TryGetValue(e.UnitId, out var woke)) { BattleFx.Wake(woke.transform.position, Art.bats); woke.StandUp(); }
                    yield return Delay(WakeSeconds);
                    break;
                case BattleEventKind.MoonChanged:
                    if (units.TryGetValue(riteBy, out var rite)) BattleFx.Rite(rite.transform.position);
                    break;
                case BattleEventKind.Banner:
                    yield return Delay(BannerSeconds);
                    break;
            }
            if (director != null) yield return Delay(director.HoldFor(e));
        }

        // docs/art/vfx.md 4: the vampire turns into bats, flies to its prey, bites, and flies back while the prey falls.
        IEnumerator Bite(BattleEvent e, UnitView vampire, UnitView prey)
        {
            var cells = models.TryGetValue(e.OtherId, out var v) && models.TryGetValue(e.UnitId, out var p) ? Hex.Distance(v.Pos, p.Pos) : 0;
            var arc = Mathf.Min(3f, 1f + 0.15f * cells);
            var home = Body(vampire);
            BattleFx.Shift(home);
            vampire.gameObject.SetActive(false);
            swarm = BattleFx.Swarm(home, Art.bats, layer);
            if (director != null) director.Track(swarm);
            Sound.Play(s => s.bats);
            yield return Fly(home, Body(prey), arc, FlySeconds);
            prey.Trigger("Hit");
            Sound.Play(s => s.drain);
            Sound.Play(prey.Sounds, s => s.impact, l => l.impactMs);
            Sound.Play(prey.Sounds, s => s.hurt, l => l.hurtMs);
            BattleFx.Wound(Body(prey), false);
            GroundFx.Drain(prey.transform.position, Wait(BiteSeconds));
            if (director != null) director.Bite();
            yield return Delay(BiteSeconds);
            StartCoroutine(FlyBack(vampire, Body(prey), arc));
        }

        IEnumerator FlyBack(UnitView vampire, Vector3 from, float arc)
        {
            Sound.Play(s => s.bats);
            yield return Fly(from, Body(vampire), arc, ReturnSeconds);
            if (swarm != null) Destroy(swarm.gameObject);
            swarm = null;
            if (vampire == null) yield break;
            vampire.gameObject.SetActive(true);
            BattleFx.Shift(Body(vampire));
        }

        IEnumerator Fly(Vector3 from, Vector3 to, float arc, float seconds)
        {
            var w = Wait(seconds);
            for (float t = 0f; t < 1f && w > 0f && swarm != null; t += Time.deltaTime / w)
            {
                swarm.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t)) + Vector3.up * (arc * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            if (swarm != null) swarm.position = to;
        }

        // docs/art/vfx.md 3 #4·#5·#7·#8·#9·#12·#19.
        void HitFx(BattleEvent e, UnitView target)
        {
            var body = Body(target);
            models.TryGetValue(e.UnitId, out var def);
            if (!models.TryGetValue(e.OtherId, out var att))
            {
                if (models.TryGetValue(striker, out var s) && s.Has(Ability.Splash)) BattleFx.Splash(body);
                else { BattleFx.Trap(target.transform.position); if (board != null) board.SpringTrap(target.transform.position); }
                return;
            }
            striker = e.OtherId;
            if (def == null) { BattleFx.MeleeHit(body); return; }
            if (att.Side == def.Side) { BattleFx.Execute(body); return; }
            if (Hex.Distance(att.Pos, def.Pos) > 1) BattleFx.RangedHit(body);
            else BattleFx.MeleeHit(body);
            if (att.Bane > 0 && def.IsUndead) BattleFx.SilverHit(body);
            if (e.Value >= BattleCamera.BigDamage) BattleFx.Wound(body, def.Role == Role.Minion);
        }

        static Vector3 Body(UnitView v) => v.transform.position + Vector3.up * (v.Height * 0.6f);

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
            models[u.Id] = u;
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
    }
}
