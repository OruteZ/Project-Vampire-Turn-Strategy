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

        // Delays copied from the prototype's wait() calls (ms): one walk step 120, rise batch 600, coffin opens 700, phase banner 500. AfterBlow: docs/art/unit-visuals.md 2-2.
        const float StepSeconds = 0.12f, AfterBlowSeconds = 0.2f, BarEmptySeconds = 0.38f, RiseSeconds = 0.6f, WakeSeconds = 0.7f, BannerSeconds = 0.5f;
        // The fall outlives the camera's longest hold after a death (BattleCamera.HoldFor, 1 s); a slow clip plays out in full.
        const float FallSeconds = 1.2f;
        // docs/art/vfx.md 4, before pace: blink 0.5 s, trade 0.3 s, bite 1 s, fall shown 0.8 s at 1x.
        const float BlinkSeconds = 0.25f, TradeSeconds = 0.15f, BiteSeconds = 0.5f, FallShownSeconds = 0.4f, FeedSeconds = 0.5f;
        // vfx.md 5, before pace: the fall back flies 1 s, the flocks that wake the guards 0.8 s, at 1x.
        const float FlySeconds = 0.5f, ShoutSeconds = 0.25f, CallSeconds = 0.4f, FlyHeight = 1.5f;
        // vfx.md 4-1: the vampire strikes this many hex radii from its prey. It appears one step further back, the step its swing takes.
        const float BiteReach = 1f, BiteStep = 0.6f;
        // docs/art/vfx.md 3: how far toward the attacker a hit bursts, in hex sizes. In the body's middle the victim doubles over and hides it.
        const float FrontOfBody = 0.35f;
        // Model of every view, kept after death: a hit's effect needs the sides, range and kind of both units (docs/art/vfx.md 3).
        readonly Dictionary<int, Unit> models = new Dictionary<int, Unit>();
        // docs/art/battle-camera.md 1-2: every playback delay is twice the prototype's so the camera can be followed.
        const float Pace = 2f;

        public Battle Battle { get; private set; }
        public event Action<BattleEvent> Played;
        public bool IsBusy => playing || pending.Count > 0;
        public bool Staging => director != null && director.Staging;
        public void StepAside(float k) { if (director != null) director.Aside = k; }
        public void LookAtGoal() { if (director != null) director.LookAtGoal(); }
        public void LookAt(Hex h) { if (director != null) director.LookAt(h); }
        public void LookBack() { if (director != null) director.LookBack(); }

        readonly Dictionary<int, UnitView> units = new Dictionary<int, UnitView>();
        readonly Dictionary<int, UnitView> corpses = new Dictionary<int, UnitView>();
        // A fallen model and when its death clip ends, for the spawn that rises there at once (unit-visuals.md 4-1 3).
        readonly Dictionary<Hex, (UnitView view, float done)> falling = new Dictionary<Hex, (UnitView, float)>();
        // docs/content/units.md 3-2 등불 든 이: where each lamplighter stands as playback shows it; the light border follows.
        readonly Dictionary<int, Hex> bearers = new Dictionary<int, Hex>();
        readonly Queue<IReadOnlyList<BattleEvent>> pending = new Queue<IReadOnlyList<BattleEvent>>();
        Transform layer;
        bool playing;
        int? drained;
        // The vampire while it stands beside its prey (vfx.md 4), its home and the prey.
        UnitView biter;
        Vector3 biterHome;
        int bitten;
        // Last unit that swung, cleared by a walk: a hit with no attacker right after a sweeper is its sweep, otherwise a trap.
        int striker;
        // ui-style.md 8-8 6: a hit's hp and number play on its blow; the strike's wait comes after them.
        int? struck;
        BattleCamera director;
        BattleLight lighting;

        ArtCatalog Art => board.art;

        public void Begin(Battle battle)
        {
            StopAllCoroutines();
            pending.Clear();
            playing = false;
            biter = null;
            struck = null;
            Battle = battle;
            board.Show(battle.Stage);
            // Doors, mounds, lamps and used tile props are drawn only from events, so a loaded battle (battle-hud.md 6-4) catches up here.
            var fresh = new Board(battle.Stage.Map);
            foreach (var h in battle.Board.Cells.Where(h => battle.Board.At(h) != fresh.At(h)))
                // An empty roll takes a pushed boulder off the board at once.
                if (battle.Board.At(h) == Core.Terrain.Mound) { if (fresh.At(h) >= Core.Terrain.Tower) board.UseProp(h); board.HeapMound(h); }
                else if (fresh.At(h) >= Core.Terrain.Tower) { board.UseProp(h); StartCoroutine(board.Roll(h, new Hex[0])); }
                // A mound heaped on rough ground and broken leaves plain ground, so the rough look goes the same way.
                else if (fresh.At(h) == Core.Terrain.Rough) { board.HeapMound(h); board.UseProp(h); }
                else if (battle.Board.At(h) == Core.Terrain.Plain) board.OpenDoor(h);
            foreach (var l in battle.Board.Lamps) board.PlaceLamp(l.Key, l.Value);
            if (layer != null) Destroy(layer.gameObject);
            layer = new GameObject("Units").transform;
            layer.SetParent(transform, false);
            units.Clear();
            corpses.Clear();
            models.Clear();
            foreach (var u in battle.Units) AddUnit(u);
            foreach (var c in battle.Corpses) AddCorpse(c.Id, c.Type, c.Pos);
            BearAll();
            foreach (var prey in battle.Marks)
                if (units.TryGetValue(prey, out var marked)) marked.Brand(false);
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
                    if (Battle.Find(id) == null) { Remove(units, id, 0f); reinforceViews.Remove(id); Bear(id, null); }
                foreach (var u in Battle.Allies.Where(Battle.IsNewcomer))
                {
                    if (!units.ContainsKey(u.Id)) { AddUnit(u); reinforceViews.Add(u.Id); }
                    units[u.Id].transform.position = Ground(u.Pos);
                    if (u.Has(Ability.Lantern)) Bear(u.Id, u.Pos);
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
            BearAll();
        }

        void BearAll()
        {
            bearers.Clear();
            foreach (var u in Battle.Allies.Where(u => u.Has(Ability.Lantern))) bearers[u.Id] = u.Pos;
            board.Carry(bearers.Values);
        }

        void Bear(int id, Hex? at)
        {
            if (at is Hex h) bearers[id] = h;
            else if (!bearers.Remove(id)) return;
            board.Carry(bearers.Values);
        }

        IEnumerator Drain()
        {
            playing = true;
            while (pending.Count > 0)
            {
                var list = BattleEvent.MovesFirst(pending.Dequeue());
                for (var i = 0; i < list.Count; i++)
                {
                    var e = list[i];
                    if (struck != null && !(e.UnitId == struck &&(e.Kind == BattleEventKind.HpChanged || e.Kind == BattleEventKind.Popup && e.PopupKind == PopupKind.Damage))) yield return Settle();
                    // unit-visuals.md 4-2: a group of guards woken together gets up together.
                    // boss-gimmicks.md 7: the two that trade places in a dance blink at once, or one would stand in the other.
                    var run = e.Kind is BattleEventKind.Roused or BattleEventKind.Blinked ? list.Skip(i).TakeWhile(x => x.Kind == e.Kind).Count() : BattleEvent.WalkRun(list, i);
                    if (run < 2) { yield return Play(list[i]); continue; }
                    yield return PlayTogether(list, i, run);
                    i += run - 1;
                }
                yield return Settle();
            }
            playing = false;
        }

        IEnumerator Settle()
        {
            if (struck == null) yield break;
            struck = null;
            yield return Delay(AfterBlowSeconds);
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
            if (director != null && list[start].Kind is BattleEventKind.Walk or BattleEventKind.Roused) director.FollowGroup(ids);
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
            // vfx.md 4-6: the vampire blinks home before anything but the prey's hp and fall plays.
            if (biter != null && e.Kind != BattleEventKind.HpChanged && !(e.Kind == BattleEventKind.Died && e.UnitId == bitten)) yield return BlinkHome();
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
                            walker.transform.position = board.Along(from, to, t);
                            yield return null;
                        }
                        walker.transform.position = to;
                        if (bearers.ContainsKey(e.UnitId)) Bear(e.UnitId, h);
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
                        yield return Bite(attacker, target);
                        break;
                    }
                    drained = null;
                    // docs/systems/boss-gimmicks.md 6: the blow lands on the boss, and the servant bleeds for it.
                    var struckBody = units.TryGetValue(e.AimedId, out var aimed) ? aimed : target;
                    if (attacker != null && target != null && attacker != target) yield return Swing(attacker, struckBody.transform.position, struckBody);
                    else if (target != null) HitSounds(null, target);
                    if (target != null) { if (!target.Feigning) target.Trigger("Hit"); HitFx(e, struckBody); }
                    if (struckBody != null && struckBody != target)
                    {
                        struckBody.Trigger("Hit");
                        BattleFx.Wound(Body(target), models.TryGetValue(e.UnitId, out var servant) && servant.Role == Role.Minion);
                    }
                    if (director != null) director.Blow(e.Value >= BattleCamera.BigDamage);
                    struck = e.UnitId;
                    break;
                case BattleEventKind.HpChanged:
                    if (units.TryGetValue(e.UnitId, out var hurt)) hurt.SetHp(e.Value, Battle.Find(e.UnitId)?.MaxHp ?? MaxHpOf(hurt, e.Value));
                    break;
                case BattleEventKind.Popup:
                    if (e.PopupKind == PopupKind.Drain) drained = e.UnitId;
                    if (e.PopupKind is PopupKind.Bell or PopupKind.Chain) yield return Ring(e);
                    if (units.TryGetValue(e.UnitId, out var popped))
                    {
                        if (e.PopupKind == PopupKind.Feed) GroundFx.Feed(popped.transform.position, Wait(FeedSeconds));
                        if (e.PopupKind == PopupKind.Heal) BattleFx.Heal(popped.transform.position, Wait(FeedSeconds));
                        if (e.PopupKind == PopupKind.DrainFailed) BattleFx.Repel(popped.transform.position, Wait(FeedSeconds));
                    }
                    if (units.TryGetValue(e.UnitId, out var shown)) Float(e, shown);
                    break;
                case BattleEventKind.Died:
                    if (units.TryGetValue(e.UnitId, out var dead)) { BattleFx.Earth(dead.transform.position); dead.Unbrand(0.3f); dead.Fall(speed); Sound.Play(dead.Sounds, s => s.death); falling[e.At] = (dead, Time.time + dead.DeathSeconds); Remove(units, e.UnitId, Mathf.Max(dead.DeathSeconds, Wait(FallSeconds))); }
                    Bear(e.UnitId, null);
                    if (Battle.Vampire == null) foreach (var spared in units.Values) spared.Unbrand(0.3f);
                    // vfx.md 4-3·4: the prey's fall is seen, then the vampire blinks home at once.
                    if (biter != null && e.UnitId == bitten) { yield return Delay(FallShownSeconds); yield return BlinkHome(); }
                    break;
                case BattleEventKind.Laid:
                    if (!models.TryGetValue(e.UnitId, out var laid)) break;
                    AddCorpse(e.UnitId, laid.Type, e.At);
                    // The falling model is dropped once its death clip ends; the body takes its place then.
                    if (falling.TryGetValue(e.At, out var lying) && lying.done > Time.time)
                    {
                        corpses[e.UnitId].transform.rotation = lying.view.transform.rotation;
                        corpses[e.UnitId].gameObject.SetActive(false);
                        StartCoroutine(Reveal(corpses[e.UnitId].gameObject, lying.done - Time.time));
                    }
                    falling.Remove(e.At);
                    break;
                case BattleEventKind.Buried:
                    BattleFx.Earth(Ground(e.At));
                    Remove(corpses, e.UnitId, 0f);
                    break;
                case BattleEventKind.Rose:
                    falling.TryGetValue(e.At, out var fell);
                    var lain = corpses.TryGetValue(e.OtherId, out var lc) ? lc : fell.view;
                    falling.Remove(e.At);
                    BattleFx.Rise(Ground(e.At));
                    var risen = Battle.Find(e.UnitId);
                    if (risen != null)
                    {
                        AddUnit(risen, e.At);
                        var spawn = units[risen.Id];
                        if (lain != null && !corpses.ContainsKey(e.OtherId)) yield return Follow(spawn, lain, fell.done);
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
                case BattleEventKind.PropHit:
                    if (speed > 0f && units.TryGetValue(e.UnitId, out var breaker)) yield return Swing(breaker, Ground(e.At));
                    BattleFx.Earth(Ground(e.At));
                    // At 0 its PropUsed follows and takes the barricade away with this same blow.
                    if (e.Value > 0) yield return Delay(AfterBlowSeconds);
                    break;
                case BattleEventKind.PropUsed:
                    if (board != null) board.UseProp(e.At);
                    if (e.Value == (int)Core.Terrain.Keg)
                    {
                        BattleFx.Blast(Ground(e.At), Art.hexSize);
                        if (director != null) director.Blow(true);
                        yield return Delay(AfterBlowSeconds);
                    }
                    else if (e.Value != (int)Core.Terrain.Brazier) BattleFx.Earth(Ground(e.At));
                    if (e.Value is (int)Core.Terrain.Fence or (int)Core.Terrain.Mound) yield return Delay(AfterBlowSeconds);
                    break;
                case BattleEventKind.Rolled:
                    if (board != null) yield return board.Roll(e.At, e.Path);
                    break;
                case BattleEventKind.Arrived:
                    if (director != null) yield return Delay(director.LeadFor(e));
                    var arrived = Battle.Find(e.UnitId);
                    if (arrived != null) { AddUnit(arrived, e.At); if (!units[arrived.Id].Feigning) units[arrived.Id].Rise(Wait(RiseSeconds)); }
                    BattleFx.Earth(Ground(e.At));
                    yield return Delay(RiseSeconds);
                    break;
                case BattleEventKind.Woke:
                    if (units.TryGetValue(e.UnitId, out var woke))
                    {
                        if (director != null)
                        {
                            var lead = director.LeadFor(e);
                            director.WakeShot(woke.transform.position, Wait(lead));
                            yield return Delay(lead);
                        }
                        BattleFx.Wake(woke.transform.position, Art.bats);
                        woke.StandUp();
                    }
                    yield return Delay(WakeSeconds);
                    break;
                case BattleEventKind.Roused:
                    if (!units.TryGetValue(e.UnitId, out var roused) || !roused.Feigning) break;
                    Sound.Play(s => roused.Sounds?.rise is { Empty: false } own ? own : s.rise);
                    roused.Rise(Wait(RiseSeconds));
                    yield return Delay(RiseSeconds);
                    break;
                case BattleEventKind.PreyMarked:
                    if (!units.TryGetValue(e.UnitId, out var prey)) break;
                    if (speed > 0f && units.TryGetValue(e.OtherId, out var caster))
                    {
                        if (director != null) yield return Delay(director.LeadFor(e));
                        yield return Swing(caster, prey.transform.position);
                        BattleFx.MarkPrey(prey.transform.position, Body(prey), Wait(FeedSeconds));
                        yield return Delay(FeedSeconds);
                        BattleFx.Sear(prey.transform.position);
                    }
                    prey.Brand(speed > 0f);
                    break;
                case BattleEventKind.Blinked:
                    if (!units.TryGetValue(e.UnitId, out var blinker)) break;
                    if (bearers.ContainsKey(e.UnitId)) Bear(e.UnitId, e.At);
                    var ahead = Ground(e.At) + (models[e.UnitId].Side == Side.Ally ? Vector3.forward : Vector3.back);
                    yield return e.Value > 0 ? Fly(blinker, Ground(e.At), ahead) : Blink(blinker, Ground(e.At), ahead);
                    break;
                case BattleEventKind.Rallied:
                    if (speed > 0f && units.TryGetValue(e.UnitId, out var lord)) yield return Rally(e, lord);
                    break;
                case BattleEventKind.BarBroken:
                    // The bar stays empty for a moment, so the full one after it reads as the next bar and not as a heal.
                    if (units.TryGetValue(e.UnitId, out var broken)) broken.BarsLeft = e.Value;
                    yield return Delay(BarEmptySeconds);
                    break;
                case BattleEventKind.Faced:
                    if (units.TryGetValue(e.UnitId, out var shielded)) shielded.TurnTo(Ground(e.At), 0.3f);
                    break;
                case BattleEventKind.Banner:
                    yield return Delay(BannerSeconds);
                    if (e.BannerKind == BannerKind.Coffin && director != null) director.EndWakeShot();
                    break;
            }
            if (director != null) yield return Delay(director.HoldFor(e));
        }

        // docs/art/unit-visuals.md 2-2: winds up and returns as the blow lands. The hit's layers start early by the burst's own delay, so the burst is heard on the blow (docs/audio/sounds.md 1).
        IEnumerator Swing(UnitView who, Vector3 at, UnitView victim = null)
        {
            who.Face(at);
            var windUp = Wait(who.WindUp);
            who.Attack(windUp, speed);
            var lead = victim != null ? Mathf.Min(windUp, Sound.BurstDelay) : 0f;
            if (windUp > lead) yield return new WaitForSeconds(windUp - lead);
            if (victim != null) HitSounds(who, victim);
            if (lead > 0f) yield return new WaitForSeconds(lead);
        }

        static void HitSounds(UnitView attacker, UnitView target)
        {
            if (attacker != null) Sound.Play(attacker.Sounds, s => s.attack, l => l.attackMs);
            Sound.Play(target.Sounds, s => s.impact, l => l.impactMs);
            Sound.Play(target.Sounds, s => s.hurt, l => l.hurtMs);
        }

        // docs/art/vfx.md 4: the vampire blinks beside its prey with its bats and strikes; it blinks home once the prey has fallen.
        IEnumerator Bite(UnitView vampire, UnitView prey)
        {
            var at = prey.transform.position;
            if (speed > 0f)
            {
                biter = vampire;
                biterHome = vampire.transform.position;
                bitten = prey.Id;
                Hex Under(Vector3 p) => Battle.Board.Cells.OrderBy(h => (board.HexToWorld(h) - p).sqrMagnitude).First();
                var taken = new HashSet<Hex>(units.Values.Where(u => u != vampire).Select(u => Under(u.transform.position)));
                var side = (Battle.Board.Beside(Under(at), Under(biterHome), taken.Contains) is Hex open ? Ground(open) : biterHome) - at;
                side.y = 0f;
                var away = (side.sqrMagnitude > 0.0001f ? side.normalized : Vector3.back) * Art.hexSize;
                var spot = board.OnGround(at + away * BiteReach);
                if (director != null) director.BiteShot(spot, at, prey.Height * 0.6f, Wait(BlinkSeconds));
                yield return Blink(vampire, spot + away * BiteStep, at);
                vampire.StepTo(spot);
                yield return Swing(vampire, at, prey);
            }
            else HitSounds(null, prey);
            prey.Trigger("Hit");
            Sound.Play(s => s.drain);
            BattleFx.Wound(Front(prey, vampire), false);
            GroundFx.Drain(at, Wait(BiteSeconds));
            prey.Unbrand(0.15f);
            if (director != null) director.Blow(true);
            yield return Delay(BiteSeconds);
        }

        // vfx.md 3 #9, #16: the hand bell or the chain is swung as in an attack, and the silver ring opens as the swing lands. The chain then trades the two places.
        IEnumerator Ring(BattleEvent e)
        {
            if (!units.TryGetValue(e.UnitId, out var target) || !units.TryGetValue(e.OtherId, out var by)) yield break;
            yield return Swing(by, target.transform.position);
            var bell = e.PopupKind == PopupKind.Bell;
            Sound.Play(s => bell ? s.bell : s.chain);
            if (bell) { BattleFx.Ring(target.transform.position, Wait(FeedSeconds)); yield break; }
            BattleFx.Chain(target.transform.position, Wait(FeedSeconds));
            var (here, there) = (by.transform.position, target.transform.position);
            // They swing round each other, or one would slide through the other.
            var aside = Vector3.Cross(Vector3.up, there - here).normalized * (0.5f * Art.hexSize);
            for (float t = 0f; t < 1f; t += Time.deltaTime / Mathf.Max(0.0001f, Wait(TradeSeconds)))
            {
                var bow = aside * Mathf.Sin(t * Mathf.PI);
                by.transform.position = board.Along(here, there, t) + bow;
                target.transform.position = board.Along(there, here, t) - bow;
                yield return null;
            }
            by.transform.position = there;
            target.transform.position = here;
            by.Face(here);
        }

        IEnumerator BlinkHome()
        {
            var vampire = biter;
            biter = null;
            if (vampire == null) yield break;
            if (director != null) director.EndBiteShot(Wait(BlinkSeconds));
            yield return Blink(vampire, biterHome, biterHome + Vector3.back);
        }

        // vfx.md 4 순간이동: it vanishes where it stands and appears at the same time.
        IEnumerator Blink(UnitView who, Vector3 to, Vector3 look)
        {
            Sound.Play(s => s.bats);
            Vanish(who);
            yield return Appear(who, to, look, Wait(BlinkSeconds));
        }

        // vfx.md 5: a boss that falls back flies there as a flock, and the camera follows its hidden model.
        IEnumerator Fly(UnitView who, Vector3 to, Vector3 look)
        {
            Sound.Play(s => s.bats);
            var (from, body, seconds) = (who.transform.position, Body(who), Wait(FlySeconds));
            Vanish(who);
            BattleFx.BatsFly(body, body + to - from, 12, FlyHeight, seconds, Art.bats);
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                who.transform.position = Vector3.Lerp(from, to, t / seconds);
                yield return null;
            }
            yield return Appear(who, to, look, Wait(BlinkSeconds));
        }

        // vfx.md 5: the boss swings and calls up close, then the view opens as a flock goes from it to every guard it wakes. They get up on the Roused events that follow.
        IEnumerator Rally(BattleEvent e, UnitView boss)
        {
            if (director != null) yield return Delay(director.LeadFor(e));
            var beds = e.Path.Select(Ground).ToList();
            yield return Swing(boss, beds.Aggregate(Vector3.zero, (sum, p) => sum + p) / beds.Count);
            Sound.Play(s => s.rally);
            Float(e, boss);
            if (director != null) director.Blow(true);
            yield return Delay(ShoutSeconds);
            if (director != null) director.Gather();
            BattleFx.Rally(boss.transform.position, Battle.RallyReach, Art.hexSize, Wait(CallSeconds));
            foreach (var bed in beds) BattleFx.BatsFly(Body(boss), bed + Vector3.up * 0.3f, 5, FlyHeight, Wait(CallSeconds), Art.bats);
            yield return Delay(CallSeconds);
            foreach (var bed in beds) BattleFx.Called(bed, Wait(FeedSeconds));
        }

        void Vanish(UnitView who)
        {
            BattleFx.BatsOut(Body(who), Art.bats);
            who.gameObject.SetActive(false);
        }

        IEnumerator Appear(UnitView who, Vector3 at, Vector3 look, float seconds)
        {
            who.transform.position = at;
            BattleFx.BatsIn(Body(who), Art.bats, seconds);
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
            if (who == null) yield break;
            who.gameObject.SetActive(true);
            who.Face(look);
            BattleFx.Shift(Body(who));
        }

        Vector3 Front(UnitView target, UnitView from) =>
            Body(target) + Vector3.ProjectOnPlane(from.transform.position - target.transform.position, Vector3.up).normalized * (Art.hexSize * FrontOfBody);

        // docs/art/vfx.md 3 #4·#5·#7·#8·#12·#19.
        void HitFx(BattleEvent e, UnitView target)
        {
            var body = Body(target);
            models.TryGetValue(e.UnitId, out var def);
            if (!models.TryGetValue(e.OtherId, out var att))
            {
                if (models.TryGetValue(striker, out var s) && s.Has(Ability.Sweep)) BattleFx.MeleeHit(body);
                else { BattleFx.Trap(target.transform.position); if (board != null) board.SpringTrap(target.transform.position); }
                return;
            }
            striker = e.OtherId;
            if (units.TryGetValue(e.OtherId, out var from)) body = Front(target, from);
            if (def == null) { BattleFx.MeleeHit(body); return; }
            if (att.Side == def.Side) { BattleFx.Execute(body); return; }
            // Where they stand on screen: the model may already have blinked away. The second ring starts at 3 hex sizes, neighbours are 1.73 apart.
            var gap = from != null ? from.transform.position - target.transform.position : Vector3.zero;
            gap.y = 0f;
            if (gap.magnitude > 2.4f * Art.hexSize) BattleFx.RangedHit(body);
            else BattleFx.MeleeHit(body);
            if (e.Silver) BattleFx.SilverHit(body);
            if (e.Value >= BattleCamera.BigDamage && e.AimedId == 0) BattleFx.Wound(body, def.Role == Role.Minion);
        }

        // docs/art/ui-style.md 8-8: what each popup says, in which colour and size.
        void Float(BattleEvent e, UnitView at)
        {
            var ally = models.TryGetValue(e.UnitId, out var m) && m.Side == Side.Ally;
            var n = e.Text.Args.Length > 0 && e.Text.Args[0] is int v ? v : 0;
            var big = e.PopupKind == PopupKind.Damage && n >= BattleCamera.BigDamage;
            var (text, color, size) = e.PopupKind switch
            {
                PopupKind.Damage => ("\u2212" + n, ally ? Screens.Ui.Blood : Screens.Ui.Bone, big ? 96f : 72f),
                PopupKind.Heal or PopupKind.Feed => ("+" + n, Screens.Ui.Sun, 64f),
                PopupKind.Drain => (Loc.Text(e.Text), Screens.Ui.Blood, 56f),
                PopupKind.DrainFailed => (Loc.Text(e.Text), Screens.Ui.Steel, 48f),
                PopupKind.Execute => (Loc.Text(e.Text), Screens.Ui.Blood, 48f),
                PopupKind.Rally => (Loc.Text(e.Text), Screens.Ui.Blood, 96f),
                PopupKind.BarBroken => (Loc.Text(e.Text), Screens.Ui.Candle, 56f),
                PopupKind.Horn or PopupKind.Bell or PopupKind.Chain => (Loc.Text(e.Text), Screens.Ui.Candle, 48f),
                _ => (Loc.Text(e.Text), Screens.Ui.Muted, 48f),
            };
            Popup.Spawn(e.UnitId, at.transform.position + Vector3.up * (at.Height + 0.6f), text, color, size, big, speed);
        }

        static Vector3 Body(UnitView v) => v.transform.position + Vector3.up * (v.Height * (v.Feigning ? 0.15f : 0.6f));

        // docs/art/unit-visuals.md 4-1 3: an ally that rises where it fell stands up the moment its death clip ends, with no time lying.
        static IEnumerator Follow(UnitView next, UnitView fell, float done)
        {
            next.gameObject.SetActive(false);
            while (fell != null && next != null && Time.time < done) { next.TakePose(fell); yield return null; }
            if (fell != null) { if (next != null) next.TakePose(fell); Destroy(fell.gameObject); }
            if (next != null) next.gameObject.SetActive(true);
        }

        static int MaxHpOf(UnitView v, int hp) => v.HpFraction > 0f ? Mathf.RoundToInt(hp / v.HpFraction) : hp;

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
                Role.Escort => (u.Auto ? Art.Look("ram") : null) ?? Art.Look(u.Kind),
                _ => Art.Look(u.Type),
            };
            // docs/art/unit-visuals.md 4: allies face the enemy side (north, +Z), enemies face south.
            var yaw = u.Side == Side.Ally ? 0f : 180f;
            var view = UnitView.Create(Art, look, layer, u.Id, Ground(at ?? u.Pos), yaw, u.Role != Role.Spawn, u.Asleep);
            view.Ring(u.Role == Role.Spawn ? Screens.Ui.Spawn : u.Side == Side.Ally ? Screens.Ui.Steel : Screens.Ui.Blood);
            view.SetHp(u.Hp, u.MaxHp);
            if (u.Role == Role.Vampire) view.BarsLeft = Battle.BarsLeft;
            if (u.Facing is Hex ahead) view.Face(Ground(ahead));
            view.Sounds = u.Role == Role.Spawn ? Art.sound?.spawn : look.sounds;
            if (u.Role == Role.Minion && u.Stance == Stance.Guard) view.FeignDeath();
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

        static IEnumerator Reveal(GameObject body, float after)
        {
            yield return new WaitForSeconds(after);
            if (body != null) body.SetActive(true);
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
