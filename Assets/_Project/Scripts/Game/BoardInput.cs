using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    public sealed class BoardInput : MonoBehaviour
    {
        public BattleView battle;
        public OverlayView overlay;
        public Camera viewCamera;

        // Prototype pointermove threshold (px) before a press on a deployed unit becomes a drag; flashHint lasts 1800 ms.
        const float DragPixels = 6f, FlashSeconds = 1.8f;

        public BattleSession Session { get; private set; }
        public event Action Changed;
        public Func<bool> PointerBlocked = () => false;
        public Func<bool> EscapeFirst = () => false;

        class Drag { public int Id; public Vector2 Start; public bool Moved, Locked; public Hex? Target; }
        Drag drag;
        float flashUntil;
        bool wasBusy, wasDown, wasRight, escDown;
        // docs/ui/tutorial.md 3-2: a press made while the guide window was up never lands on the board, even if the window closed before the release.
        bool pressFrozen;

        // docs/ui/battle-hud.md 3-11 1: a left drag in the ally turn picks every ally standing inside it. Screen pixels, y up.
        Vector2? sweepFrom;
        public Rect? Sweep { get; private set; }

        public bool Dragging => drag != null || Sweep != null;

        bool CanSweep => !battle.IsBusy && !Screens.BattleFlow.Frozen && Session.Battle.Phase == Phase.Player && Session.Mode == SelectMode.None;

        BoardView Board => battle.board;

        public void Begin(BattleSession session)
        {
            Session = session;
            drag = null;
            EndSweep();
            battle.Begin(session.Battle);
            Redraw();
        }

        public CommandResult Run(Func<BattleSession, CommandResult> command)
        {
            var selected = Session.Selected;
            var allies = Session.Battle.Allies.Count();
            var r = battle.Run(_ => command(Session));
            if (!r.Ok) Sound.Play(s => s.denied);
            else if (Session.Battle.Phase == Phase.Deploy && Session.Battle.Allies.Count() > allies) Sound.Play(s => s.place);
            else if (Session.Selected != null && Session.Selected != selected) Sound.Play(s => s.select);
            Redraw();
            return r;
        }

        public void Act(Action<BattleSession> action)
        {
            action(Session);
            Redraw();
        }

        public void Redraw()
        {
            if (Session == null) return;
            // The model has already played the whole turn; Update redraws once playback ends (#125, #126).
            if (!battle.IsBusy) overlay.Show(Session, drag != null && drag.Moved ? drag.Target : null);
            flashUntil = !Session.Flash.IsEmpty ? Time.unscaledTime + FlashSeconds : 0f;
            Changed?.Invoke();
        }

        void Update()
        {
            if (Session == null) return;
            if (wasBusy && !battle.IsBusy) Redraw();
            wasBusy = battle.IsBusy;
            if (flashUntil > 0f && Time.unscaledTime > flashUntil)
            {
                Session.ClearFlash();
                Redraw();
            }
            var kb = Keyboard.current;
            var esc = kb != null && kb.escapeKey.isPressed;
            var right = Mouse.current != null && Mouse.current.rightButton.isPressed;
            var dropped = Sweep != null && (!CanSweep || esc && !escDown || right && !wasRight);
            if (dropped)
            {
                EndSweep();
                // The button is still down; its release is not a click.
                pressFrozen = true;
            }
            else if (esc && !escDown && !EscapeFirst() && !battle.IsBusy) { Session.Escape(); Redraw(); }
            escDown = esc;
            var m = Mouse.current;
            if (m == null) return;
            var pos = m.position.ReadValue();
            // Edges come from isPressed: in the background-ticked Editor, wasPressedThisFrame can belong to an Editor input update.
            var down = m.leftButton.isPressed;
            if (down && !wasDown) { pressFrozen = Screens.BattleFlow.Frozen; Press(pos); }
            else if (down && drag != null) DragTo(pos);
            else if (down) SweepTo(pos);
            if (!down && wasDown) Release(pos);
            wasDown = down;
            if (dropped) { wasRight = right; return; }
            if (right && !wasRight && drag == null && !battle.IsBusy && !PointerBlocked() && Session.Mode != SelectMode.None && HexAt(pos) == null) Act(s => s.ClearMode());
            else if (right && !wasRight && drag == null && !battle.IsBusy && !PointerBlocked() && HexAt(pos) is Hex rh)
            {
                if (Session.Battle.Phase == Phase.Player) Run(s => s.Order(rh));
                else if (Session.Battle.Phase == Phase.Deploy && Session.Battle.UnitAt(rh) is Unit ru && ru.Side == Side.Ally) Run(s => s.Recall(ru.Id));
            }
            wasRight = right;
        }

        void Press(Vector2 pos)
        {
            if (battle.IsBusy || PointerBlocked()) return;
            if (CanSweep) sweepFrom = pos;
            if (Session.Battle.Phase != Phase.Deploy) return;
            var h = HexAt(pos);
            var u = h is Hex at ? Session.Battle.UnitAt(at) : null;
            // reinforce.md 2-3: allies already fighting stay put; the drag is still taken so the release is a denied drop, not a click elsewhere.
            if (u != null && u.Side == Side.Ally)
                drag = new Drag { Id = u.Id, Start = pos, Locked = Session.Battle.Reinforcing && !Session.Battle.IsNewcomer(u) };
        }

        void DragTo(Vector2 pos)
        {
            if (!drag.Moved && Vector2.Distance(pos, drag.Start) < DragPixels) return;
            drag.Moved = true;
            if (drag.Locked) return;
            drag.Target = HexAt(pos);
            var view = battle.ViewOf(drag.Id);
            if (view != null && GroundAt(pos) is Vector3 w) view.transform.position = w + Vector3.up * 0.3f;
            overlay.Show(Session, drag.Target);
        }

        void SweepTo(Vector2 pos)
        {
            if (!(sweepFrom is Vector2 from) || !CanSweep || Sweep == null && Vector2.Distance(pos, from) < DragPixels) return;
            Sweep = Rect.MinMaxRect(Mathf.Min(from.x, pos.x), Mathf.Min(from.y, pos.y), Mathf.Max(from.x, pos.x), Mathf.Max(from.y, pos.y));
            overlay.Sweep(Swept().Select(u => u.Pos).ToList());
        }

        List<Unit> Swept()
        {
            if (!(Sweep is Rect box)) return new List<Unit>();
            var cam = viewCamera != null ? viewCamera : Camera.main;
            return Session.Battle.Units.Where(u => Core.Battle.CanMarch(u) && cam.WorldToScreenPoint(Board.Stand(u.Pos)) is var at && at.z > 0f && box.Contains(at)).ToList();
        }

        void EndSweep()
        {
            sweepFrom = null;
            Sweep = null;
            overlay.Sweep(new List<Hex>());
        }

        void Release(Vector2 pos)
        {
            // A quick flick can end before a frame saw it move.
            SweepTo(pos);
            var swept = Swept();
            EndSweep();
            if (swept.Count > 0)
            {
                Run(s => s.Gather(swept.Select(u => u.Id)));
                if (Session.Group.Count > 0) Sound.Play(s => s.select);
                return;
            }
            var d = drag;
            drag = null;
            if (d != null && d.Moved)
            {
                Run(s => s.Drop(d.Id, d.Target));
                battle.SyncDeploy();
                return;
            }
            if (pressFrozen || battle.IsBusy || PointerBlocked()) return;
            if (HexAt(pos) is Hex h) Run(s => s.Click(h));
        }

        Vector3? GroundAt(Vector2 screen)
        {
            var cam = viewCamera != null ? viewCamera : Camera.main;
            var ray = cam.ScreenPointToRay(screen);
            // Pick on the drawn hologram (battle-terrain.md 4): its floor plane, or ground that rises above it and so is hit first.
            var floor = new Plane(Vector3.up, new Vector3(0f, Board.HologramFloor, 0f));
            var onFloor = floor.Raycast(ray, out var t) ? t : float.MaxValue;
            var terrain = Board.Ground != null ? Board.Ground.GetComponent<TerrainCollider>() : null;
            if (terrain != null && terrain.Raycast(ray, out var hit, 1000f) && hit.distance < onFloor) return hit.point;
            return onFloor < float.MaxValue ? ray.GetPoint(onFloor) : (Vector3?)null;
        }

        public Hex? HexAt(Vector2 screen)
        {
            if (Board.Board == null) return null;
            // A tower's deck hides the ground behind it, so it is picked first.
            var ray = (viewCamera != null ? viewCamera : Camera.main).ScreenPointToRay(screen);
            foreach (var h in Board.Board.Cells)
                if (Board.Board.At(h) == Core.Terrain.Tower && new Plane(Vector3.up, Board.Stand(h)).Raycast(ray, out var t) && CellAt(ray.GetPoint(t)) == h) return h;
            return GroundAt(screen) is Vector3 p ? CellAt(p) : null;
        }

        // Compare the nearest centre in each of the two straddling columns before discarding off-board hits.
        Hex? CellAt(Vector3 p)
        {
            var point = Board.transform.InverseTransformPoint(p) / Board.art.hexSize;
            point.y = 0f;
            var row = -point.z / Mathf.Sqrt(3f);
            Hex Nearest(int col) => new Hex(col, Mathf.RoundToInt(row - 0.5f * (col & 1)));
            var a = Nearest(Mathf.FloorToInt(point.x / 1.5f));
            var b = Nearest(a.Col + 1);
            var best = (BoardView.Local(a, 1f) - point).sqrMagnitude <= (BoardView.Local(b, 1f) - point).sqrMagnitude ? a : b;
            return Board.Board.InBounds(best) ? best : (Hex?)null;
        }
    }
}
