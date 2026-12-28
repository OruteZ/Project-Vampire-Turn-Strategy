using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using VampireSpawn.Core;

namespace VampireSpawn.Game
{
    // docs/art/battle-camera.md: the player's view (11) plus shots that slide toward what is playing and back. Runs after BoardView so its fitted pose is the base.
    [DefaultExecutionOrder(100)]
    public sealed class BattleCamera : MonoBehaviour
    {
        const float SmoothSeconds = 0.6f, PreviewSeconds = 2f, OpeningSeconds = 1.4f, SlowSeconds = 1.6f, SlowScale = 0.35f;

        struct Shot
        {
            public float Pan, Zoom, Saturation, Vignette, Orbit, Low;
            public Shot(float pan, float zoom, float saturation = 0f, float vignette = 0f, float orbit = 0f, float low = 0f)
            { Pan = pan; Zoom = zoom; Saturation = saturation; Vignette = vignette; Orbit = orbit; Low = low; }
        }

        static readonly Shot Rise = new Shot(0.6f, 0.35f, -60f, 0f, 20f, 15f), RiseChain = new Shot(0.6f, 0.25f, -60f), Arrive = new Shot(1f, 0.35f),
            Follow = new Shot(0.3f, 0.1f), Moon = new Shot(0.5f, 0.25f, 0f, 0f, 0f, 8f), MoonPreview = new Shot(0.4f, 0.15f),
            Drain = new Shot(0.6f, 0.35f, 0f, 0.6f, -25f, 20f), Kill = new Shot(0.5f, 0.3f, 0f, 0f, 15f, 12f),
            Opening = new Shot(0.7f, 0.35f, 0f, 0f, 30f, 15f), Final = new Shot(0.8f, 0.45f, 0f, 0f, 35f, 25f), Execute = new Shot(0.4f, 0.25f, 0f, 0f, -15f, 10f),
            MarkPrey = new Shot(1f, 0.15f), FallBack = new Shot(1f, 0.2f, 0f, 0f, 0f, 12f), Rally = new Shot(1f, 0.3f, 0f, 0f, 0f, 12f), Call = new Shot(1f, 0f, 0f, 0f, 0f, 18f);

        // Shake amplitude is a fraction of the base camera distance; shake, stops and slow motion run in real seconds over speed, so a stop never freezes its own timer (battle-camera.md 6).
        const float Shake = 0.006f, ShakeSeconds = 0.4f, BigStop = 0.09f, ExecuteStop = 0.12f;
        // A big hit (battle-camera.md 6-2): ordinary damage in the data is 1-3.
        public const int BigDamage = 4;
        // battle-camera.md 5-2 bite shot: looking down 25° from 4 hex radii, half way between the camera's side and its heading.
        // battle-camera.md 16: how near the boss the call is shot, as a fraction of the fitted distance, however far in the player is.
        const float CallDistance = 0.45f;
        const float BitePitch = 25f, BiteDistance = 4f, BiteSide = 0.5f;
        // Player view, battle-camera.md 11: distance is a fraction of the fitted distance.
        const float ViewSeconds = 0.12f, WheelStep = 0.85f, NearDistance = 0.3f, TurnDegrees = 90f, PanRate = 0.8f, DragDegrees = 0.3f;

        BattleView view;
        Camera cam;
        Volume volume;
        ColorAdjustments color;
        Vignette vignette;
        BoardInput input;
        // battle-camera.md 5, 15: fixed shots blend over the player's base shot.
        CinemachineBrain brain;
        CinemachineCamera baseShot, biteShot, wakeShot;

        float viewDistance = 1f, viewYaw, distanceNow = 1f, yawNow, distanceVelocity, yawVelocity;
        Vector3 viewPan, panNow, panVelocity;

        Shot shot;
        Vector3 focus, at, atVelocity;
        int? followId, previewedTarget, moonTargetId, vampireId;
        List<int> group;
        List<Vector3> pack;
        readonly HashSet<int> allies = new HashSet<int>(), notable = new HashSet<int>();
        int rises;
        bool moonOn, riseOn, drainOn, drainNext, finished, turning, reinforceShown, comingUp, rallying;
        float previewUntil, openingUntil, saturation, saturationVelocity, vignetteAmount, vignetteVelocity, orbit, orbitVelocity, low, lowVelocity;
        float shakeUntil, shakeStart = -1f, stopUntil, slowUntil;

        // battle-camera.md 9-5: how far the view has made room for the report, 0 to 1, and where that leaves the last blow across the screen.
        public float Aside;
        const float AsideAt = 0.22f;

        Battle Battle => view.Battle;
        BoardView Board => view.board;
        float Speed => view.speed;
        float Now => Time.unscaledTime;
        // docs/ui/tutorial.md 1-3: the opening sweep and the moon-prey preview are staging, so no guide window opens over them.
        public bool Staging => Now < openingUntil || Now < previewUntil;

        public void Attach(BattleView battleView)
        {
            view = battleView;
            cam = Board.viewCamera;
            if (cam == null) return;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            volume = new GameObject("Battle Camera FX").AddComponent<Volume>();
            volume.transform.SetParent(transform, false);
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.profile = ScriptableObject.CreateInstance<VolumeProfile>();
            color = volume.profile.Add<ColorAdjustments>(true);
            vignette = volume.profile.Add<Vignette>(true);
            vignette.color.Override(Screens.Ui.MoonBlood);
            vignette.intensity.Override(0f);
            vignette.smoothness.Override(0.7f);
            input = FindAnyObjectByType<BoardInput>();
            brain = cam.gameObject.AddComponent<CinemachineBrain>();
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.ManualUpdate;
            // Blends run in real time like every shot here, so a hit stop or slow motion never freezes one.
            brain.IgnoreTimeScale = true;
            baseShot = NewShot("Base Shot", 0);
            biteShot = NewShot("Bite Shot", 1);
            biteShot.enabled = false;
            wakeShot = NewShot("Wake Shot", 1);
            wakeShot.enabled = false;
            view.Played += OnPlayed;
            Snap();
        }

        public void Snap()
        {
            viewDistance = distanceNow = 1f;
            viewYaw = yawNow = 0f;
            viewPan = panNow = Vector3.zero;
            distanceVelocity = yawVelocity = 0f;
            panVelocity = Vector3.zero;
            Settle();
        }

        CinemachineCamera NewShot(string name, int priority)
        {
            var shot = new GameObject(name).AddComponent<CinemachineCamera>();
            shot.transform.SetParent(transform, false);
            shot.Priority = priority;
            shot.Lens = LensSettings.FromCamera(cam);
            return shot;
        }

        void Settle()
        {
            Rest();
            if (biteShot != null) biteShot.enabled = false;
            if (wakeShot != null && wakeShot.enabled) { Blend(0f); wakeShot.enabled = false; }
            finished = false;
            previewedTarget = null;
            moonTargetId = null;
            previewUntil = stopUntil = slowUntil = openingUntil = 0f;
            shakeStart = -1f;
            Time.timeScale = 1f;
            at = Vector3.zero;
            atVelocity = Vector3.zero;
            saturation = vignetteAmount = orbit = low = orbitVelocity = lowVelocity = 0f;
            Learn();
            if (Speed > 0f && GameSettings.CameraFx && vampireId.HasValue && cam != null)
            {
                openingUntil = Now + OpeningSeconds / Speed;
                focus = Where(vampireId);
                shot = Opening;
                at = Offset();
                orbit = shot.Orbit;
                low = shot.Low;
            }
        }

        void Rest()
        {
            shot = default;
            followId = null;
            group = null;
            rises = 0;
            moonOn = riseOn = drainOn = drainNext = comingUp = rallying = false;
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            if (view != null) view.Played -= OnPlayed;
            if (volume != null) Destroy(volume.profile);
        }

        // Extra playback seconds (before pace) the view waits after an event so its shot can be seen (battle-camera.md 5, 7, 9, 10).
        public float HoldFor(BattleEvent e)
        {
            if (Battle == null || cam == null || Speed <= 0f || !GameSettings.CameraFx) return 0f;
            return e.Kind switch
            {
                BattleEventKind.Died when finished => 1f,
                BattleEventKind.Died when notable.Contains(e.UnitId) => 0.5f,
                BattleEventKind.Popup when e.PopupKind == PopupKind.Execute => 0.5f,
                BattleEventKind.Woke => 1.3f,
                BattleEventKind.Roused when rallying => 0.3f,
                _ => 0f,
            };
        }

        // Playback seconds (before pace) to settle on the coffin or the new prey.
        public float LeadFor(BattleEvent e)
        {
            if (Battle == null || cam == null || Speed <= 0f || !GameSettings.CameraFx) return 0f;
            return e.Kind switch
            {
                BattleEventKind.Woke => 0.6f,
                BattleEventKind.PreyMarked => 0.45f,
                BattleEventKind.Rallied => 0.2f,
                // Only when it has to travel: units that arrive side by side come up one after another without it.
                BattleEventKind.Arrived when (Middle - focus).magnitude > 3f * Board.art.hexSize => 0.35f,
                _ => 0f,
            };
        }

        void OnPlayed(BattleEvent e)
        {
            if (Battle == null || cam == null || Speed <= 0f) return;
            group = null;
            rallying = e.Kind == BattleEventKind.Rallied || rallying && e.Kind is BattleEventKind.Log or BattleEventKind.Roused;
            var fallsBack = e.Kind == BattleEventKind.Blinked && e.Value > 0;
            comingUp = rallying || fallsBack || e.Kind is BattleEventKind.Arrived or BattleEventKind.Rose || comingUp && e.Kind == BattleEventKind.Log;
            switch (e.Kind)
            {
                case BattleEventKind.Rose:
                    rises++;
                    riseOn = true;
                    followId = null;
                    notable.Add(e.UnitId);
                    focus = Board.HexToWorld(e.At);
                    shot = rises == 1 ? Rise : RiseChain;
                    break;
                case BattleEventKind.Woke:
                    Rest();
                    break;
                case BattleEventKind.PreyMarked:
                    Rest();
                    focus = Where(e.UnitId);
                    shot = MarkPrey;
                    break;
                case BattleEventKind.Arrived:
                    followId = null;
                    focus = Board.HexToWorld(e.At);
                    shot = Arrive;
                    break;
                case BattleEventKind.Banner when e.BannerKind == BannerKind.FullMoon:
                    riseOn = false;
                    moonOn = true;
                    followId = null;
                    focus = Between(vampireId, moonTargetId);
                    shot = Moon;
                    break;
                case BattleEventKind.Banner:
                    if (e.BannerKind == BannerKind.PlayerTurn && !Battle.EatTarget.HasValue) Rest();
                    else riseOn = moonOn = false;
                    break;
                case BattleEventKind.Blinked when fallsBack:
                    Rest();
                    comingUp = true;
                    followId = e.UnitId;
                    shot = FallBack;
                    break;
                case BattleEventKind.Rallied:
                    followId = null;
                    focus = Where(e.UnitId);
                    pack = e.Path.Select(h => Board.HexToWorld(h)).Append(focus).ToList();
                    shot = Call;
                    shot.Zoom = 1f - CallDistance / distanceNow;
                    break;
                case BattleEventKind.Roused when rallying:
                    break;
                case BattleEventKind.Roused:
                case BattleEventKind.Walk when IsEnemy(e.UnitId):
                    riseOn = moonOn = false;
                    followId = e.UnitId;
                    shot = Follow;
                    break;
                case BattleEventKind.Popup when e.PopupKind == PopupKind.Execute:
                    followId = null;
                    focus = Where(e.UnitId);
                    shot = Execute;
                    Stop(ExecuteStop);
                    break;
                case BattleEventKind.Popup:
                    drainNext = e.PopupKind == PopupKind.Drain;
                    break;
                case BattleEventKind.Hit:
                    OnHit(e);
                    break;
                case BattleEventKind.Died:
                    allies.Remove(e.UnitId);
                    moonOn = drainOn = false;
                    if (!finished && notable.Contains(e.UnitId))
                    {
                        followId = null;
                        focus = Where(e.UnitId);
                        shot = Kill;
                    }
                    break;
            }
        }

        void OnHit(BattleEvent e)
        {
            drainOn = drainNext;
            drainNext = false;
            if (IsFinalBlow(e.UnitId))
            {
                finished = true;
                followId = null;
                focus = Where(e.UnitId);
                shot = drainOn ? new Shot(Final.Pan, Final.Zoom, 0f, Drain.Vignette, Final.Orbit, Final.Low) : Final;
                return;
            }
            if (!IsEnemy(e.OtherId)) return;
            riseOn = false;
            followId = null;
            focus = Between(e.OtherId, e.UnitId);
            shot = drainOn ? Drain : moonOn ? Moon : Follow;
        }

        public static (Vector3 eye, Quaternion turn) WakePose(Vector3 target, Vector3 eye, Vector3 look)
        {
            var arm = eye - look;
            return Angled(target + arm * 0.55f, -arm.normalized, target.y, 20f, 18f);
        }

        public void WakeShot(Vector3 target, float seconds)
        {
            if (wakeShot == null || seconds <= 0f) return;
            var (eye, turn) = WakePose(target, Eye, Look);
            wakeShot.transform.SetPositionAndRotation(eye, turn);
            Blend(seconds);
            wakeShot.enabled = true;
            turning = false;
        }

        public void EndWakeShot()
        {
            if (wakeShot == null || !wakeShot.enabled) return;
            Blend(Speed > 0f && GameSettings.CameraFx ? SmoothSeconds / Speed : 0f);
            wakeShot.enabled = false;
        }

        // battle-camera.md 5-2: a still shot from beside the line between where the vampire lands and its prey, blended in over the blink.
        public void BiteShot(Vector3 spot, Vector3 prey, float bodyHeight, float seconds)
        {
            if (Battle == null || brain == null || Speed <= 0f || !GameSettings.CameraFx) return;
            var aim = (spot + prey) * 0.5f + Vector3.up * bodyHeight;
            var line = spot - prey;
            line.y = 0f;
            var heading = cam.transform.position - aim;
            heading.y = 0f;
            heading.Normalize();
            var side = Vector3.Cross(Vector3.up, line).normalized;
            if (Vector3.Dot(side, heading) < 0f) side = -side;
            var dir = Vector3.Slerp(heading, side, BiteSide).normalized;
            var p = BitePitch * Mathf.Deg2Rad;
            var arm = (dir * Mathf.Cos(p) + Vector3.up * Mathf.Sin(p)) * (BiteDistance * Board.art.hexSize);
            biteShot.transform.SetPositionAndRotation(aim + arm, Quaternion.LookRotation(-arm));
            Blend(seconds);
            biteShot.enabled = true;
        }

        public void EndBiteShot(float seconds)
        {
            if (biteShot == null || !biteShot.enabled) return;
            Blend(seconds);
            biteShot.enabled = false;
        }

        void Blend(float seconds) => brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, seconds);

        // The hit event only starts the wind-up; shake, stop and slow motion wait for the blow (battle-camera.md 6, 9).
        public void Blow(bool big)
        {
            if (Battle == null || cam == null || Speed <= 0f) return;
            if (big) StartShake();
            if (finished) slowUntil = Now + SlowSeconds / Speed;
            else if (big) Stop(BigStop);
        }

        // The battle state is already final while playback runs, so a target missing from it dies within this command.
        bool IsFinalBlow(int targetId) =>
            Battle.Phase == Phase.Over && Battle.Find(targetId) == null
            && (targetId == vampireId || (allies.Count == 1 && allies.Contains(targetId)));

        void StartShake()
        {
            shakeStart = Now;
            shakeUntil = Now + ShakeSeconds / Speed;
        }

        void Stop(float seconds) => stopUntil = Mathf.Max(stopUntil, Now + seconds / Speed);

        void Learn()
        {
            allies.Clear();
            notable.Clear();
            vampireId = Battle?.Vampire?.Id;
            if (Battle == null) return;
            foreach (var u in Battle.Units)
            {
                if (u.Side == Side.Ally) allies.Add(u.Id);
                else if (u.Role == Role.Vampire || u.Role == Role.Spawn) notable.Add(u.Id);
            }
        }

        bool IsEnemy(int id) => Battle.Find(id)?.Side == Side.Enemy;

        Vector3 Where(int? id) => id.HasValue && view.ViewOf(id.Value) is UnitView v ? v.transform.position : focus;

        // battle-camera.md 16: the boss and everyone it wakes on one screen, further out when they lie wide or the player is zoomed in.
        public void Gather()
        {
            if (!rallying) return;
            focus = pack.Aggregate(Vector3.zero, (sum, p) => sum + p) / pack.Count;
            var wide = pack.Max(p => (p - focus).magnitude) / Board.art.hexSize + 1.5f;
            shot = Rally;
            shot.Zoom = Mathf.Min(shot.Zoom, 1f - wide / (Near * distanceNow));
        }

        // docs/art/battle-camera.md 4-1: a group walk follows the walkers' average position.
        public void FollowGroup(List<int> ids)
        {
            if (Battle == null || cam == null || Speed <= 0f || rallying || !ids.Exists(IsEnemy)) return;
            riseOn = moonOn = false;
            followId = null;
            group = ids;
            shot = Follow;
        }

        Vector3 Center(List<int> ids)
        {
            var sum = Vector3.zero;
            var n = 0;
            foreach (var id in ids)
                if (view.ViewOf(id) is UnitView v) { sum += v.transform.position; n++; }
            return n > 0 ? sum / n : focus;
        }

        Vector3 Between(int? a, int? b)
        {
            var hasA = a.HasValue && view.ViewOf(a.Value) != null;
            var hasB = b.HasValue && view.ViewOf(b.Value) != null;
            if (hasA && hasB) return (Where(a) + Where(b)) * 0.5f;
            return hasA ? Where(a) : Where(b);
        }

        Vector3 Look => Board.BaseLook + panNow;
        Vector3 Eye => Look + Quaternion.Euler(0f, yawNow, 0f) * (Board.BasePosition - Board.BaseLook) * distanceNow;

        // The ground point the shot has at the middle of the screen now.
        Vector3 Middle
        {
            get
            {
                Vector3 eye = Eye + at, dir = (Look - Eye).normalized;
                return eye + dir * ((Look.y - eye.y) / dir.y);
            }
        }

        // The shot as an offset from the player view.
        // A shot pans at least far enough to bring a focus that is off the screen within Near of its centre (battle-camera.md 4): on a long board the action may be a screen away, and zoomed in the screen is smaller still.
        const float Near = 7f;

        Vector3 Offset()
        {
            var to = focus - Look;
            var pan = shot.Pan > 0f ? Mathf.Max(shot.Pan, 1f - Near * Mathf.Min(1f, distanceNow) * Board.art.hexSize / Mathf.Max(to.magnitude, 0.001f)) : 0f;
            return to * pan + (Look - Eye) * shot.Zoom;
        }

        void Steer()
        {
            var dt = Time.unscaledDeltaTime;
            // battle-camera.md 11 6: on a long board a reinforcement deploy opens off screen, so the view goes to its hexes once.
            if (!Battle.Reinforcing) reinforceShown = false;
            else if (!reinforceShown && !view.IsBusy)
            {
                reinforceShown = true;
                Vector3 sum = Vector3.zero;
                var n = 0;
                foreach (var h in Board.Board.Cells)
                    if (Battle.InDeploy(h)) { sum += Board.HexToWorld(h); n++; }
                if (n > 0 && Board.FarDistance > 1f) { viewPan = sum / n - Board.BaseLook; viewPan.y = 0f; }
            }
            var kb = Keyboard.current;
            var steered = false;
            if (kb != null && !Screens.UnitDetail.IsOpen && !Screens.BattleFlow.ViewHeld && !Screens.BattleFlow.Frozen)
            {
                if (kb.rKey.isPressed)
                {
                    steered = true;
                    viewDistance = 1f;
                    viewYaw = 0f;
                    viewPan = Party();
                }
                viewYaw += (Held(kb.eKey) - Held(kb.qKey)) * TurnDegrees * dt;
                var x = Held(kb.dKey, kb.rightArrowKey) - Held(kb.aKey, kb.leftArrowKey);
                var y = Held(kb.wKey, kb.upArrowKey) - Held(kb.sKey, kb.downArrowKey);
                steered |= x != 0f || y != 0f || kb.qKey.isPressed || kb.eKey.isPressed;
                var turn = Quaternion.Euler(0f, viewYaw, 0f);
                var rate = PanRate * (Board.BaseLook - Board.BasePosition).magnitude * viewDistance * dt;
                viewPan += turn * new Vector3(x, 0f, y) * rate;
            }
            var m = Mouse.current;
            if (m != null && m.middleButton.wasPressedThisFrame) turning = !(input != null && input.PointerBlocked());
            if (m == null || !m.middleButton.isPressed || Screens.BattleFlow.ViewHeld || Screens.BattleFlow.Frozen) turning = false;
            if (turning) viewYaw += m.delta.ReadValue().x * DragDegrees;
            steered |= turning;
            var wheel = m != null ? m.scroll.ReadValue().y : 0f;
            if (wheel != 0f && !(input != null && input.PointerBlocked()))
            {
                var next = Mathf.Clamp(viewDistance * (wheel > 0f ? WheelStep : 1f / WheelStep), NearDistance, Board.FarDistance);
                // Scaling the view about the ground under the cursor keeps that point still on screen.
                var ray = cam.ScreenPointToRay(m.position.ReadValue());
                if (new Plane(Vector3.up, Board.BaseLook).Raycast(ray, out var hit))
                {
                    var p = ray.GetPoint(hit);
                    viewPan = p + (Board.BaseLook + viewPan - p) * (next / viewDistance) - Board.BaseLook;
                }
                viewDistance = next;
                steered = true;
            }
            if (steered) Screens.BattleFlow.Raise(Sign.Camera);
            var a = Board.HexToWorld(new Hex(0, 0));
            var b = Board.HexToWorld(new Hex(Board.Board.Cols - 1, Board.Board.Rows - 1));
            var look = Board.BaseLook + viewPan;
            look.x = Mathf.Clamp(look.x, Mathf.Min(a.x, b.x), Mathf.Max(a.x, b.x));
            look.z = Mathf.Clamp(look.z, Mathf.Min(a.z, b.z), Mathf.Max(a.z, b.z));
            viewPan = look - Board.BaseLook;

            distanceNow = Mathf.SmoothDamp(distanceNow, viewDistance, ref distanceVelocity, ViewSeconds, Mathf.Infinity, dt);
            yawNow = Mathf.SmoothDamp(yawNow, viewYaw, ref yawVelocity, ViewSeconds, Mathf.Infinity, dt);
            panNow = Vector3.SmoothDamp(panNow, viewPan, ref panVelocity, ViewSeconds, Mathf.Infinity, dt);
        }

        // battle-hud.md 3-9: the player pressed the goal text, so the view goes to the boss, the cells to hold or the escort.
        public void LookAtGoal()
        {
            var s = Battle.Stage;
            var hexes = s.Goal == Goal.Defense ? s.Spots
                : Battle.Units.Where(u => u.Role == (s.Goal == Goal.Escort ? Role.Escort : Role.Vampire)).Select(u => u.Pos).ToArray();
            if (hexes.Length > 0) LookAt(hexes);
        }

        Vector3 panBefore;

        public void LookBack() => viewPan = panBefore;

        public void LookAt(params Hex[] hexes)
        {
            panBefore = viewPan;
            viewPan = hexes.Aggregate(Vector3.zero, (sum, h) => sum + Board.HexToWorld(h)) / hexes.Length - Board.BaseLook;
            viewPan.y = 0f;
        }

        // battle-camera.md 11: on a board longer than a screen R goes back to where the allies are, not to the deployment zone they left.
        Vector3 Party()
        {
            if (Board.FarDistance <= 1f) return Vector3.zero;
            Vector3 sum = Vector3.zero;
            var n = 0;
            foreach (var id in allies)
                if (view.ViewOf(id) is UnitView v) { sum += v.transform.position; n++; }
            if (n == 0) return Vector3.zero;
            var to = sum / n - Board.BaseLook;
            to.y = 0f;
            return to;
        }

        static float Held(KeyControl a, KeyControl b = null) => a.isPressed || (b != null && b.isPressed) ? 1f : 0f;

        void LateUpdate()
        {
            if (cam == null || Battle == null) return;
            if (!GameSettings.CameraFx || !view.IsBusy || Speed <= 0f) EndWakeShot();
            // While someone comes up the camera is not the player's, as with the coffin.
            if (!wakeShot.enabled && !(comingUp && view.IsBusy && Speed > 0f && GameSettings.CameraFx)) Steer();
            if (Speed <= 0f) { Settle(); Apply(Vector3.zero); return; }
            // settings.md 5: with camera effects off no shot, stop or slow motion shows; shake keeps its own setting.
            var fx = GameSettings.CameraFx;
            Time.timeScale = !fx ? 1f : Now < stopUntil ? 0f : Now < slowUntil ? SlowScale : 1f;
            if (!view.IsBusy) Idle();
            if (group != null) focus = Center(group);
            else if (followId.HasValue) focus = Where(followId);
            if (!fx) shot = default;

            var smooth = SmoothSeconds / Speed;
            at = Vector3.SmoothDamp(at, Offset(), ref atVelocity, smooth);
            var tinted = fx && (riseOn || drainOn);
            saturation = Mathf.SmoothDamp(saturation, tinted ? shot.Saturation : 0f, ref saturationVelocity, smooth);
            vignetteAmount = Mathf.SmoothDamp(vignetteAmount, tinted ? shot.Vignette : 0f, ref vignetteVelocity, smooth);
            orbit = Mathf.SmoothDamp(orbit, shot.Orbit, ref orbitVelocity, smooth);
            low = Mathf.SmoothDamp(low, shot.Low, ref lowVelocity, smooth);
            Apply(ShakeOffset());
        }

        Vector3 ShakeOffset()
        {
            if (shakeStart < 0f) return Vector3.zero;
            if (Now >= shakeUntil) { shakeStart = -1f; return Vector3.zero; }
            var t = Now - shakeStart;
            var a = Shake * GameSettings.Shake * (Look - Eye).magnitude * (Now - shakeUntil) / (shakeStart - shakeUntil);
            return cam.transform.right * (Mathf.Sin(t * 55f) * a) + cam.transform.up * (Mathf.Sin(t * 43f + 1f) * a * 0.6f);
        }

        void Idle()
        {
            if (finished) return;
            Learn();
            if (Now < openingUntil)
            {
                if (!AnyInput()) return;
                openingUntil = 0f;
            }
            var target = Battle.Phase == Phase.Player ? Battle.EatTarget : null;
            if (target != previewedTarget)
            {
                previewedTarget = target;
                if (target.HasValue)
                {
                    moonTargetId = target;
                    previewUntil = Now + PreviewSeconds / Speed;
                }
            }
            Rest();
            if (Now < previewUntil)
            {
                focus = Between(vampireId, moonTargetId);
                shot = MoonPreview;
            }
        }

        static bool AnyInput() =>
            (Mouse.current != null && (Mouse.current.leftButton.isPressed || Mouse.current.rightButton.isPressed))
            || (Keyboard.current != null && Keyboard.current.anyKey.isPressed);

        void Apply(Vector3 shake)
        {
            // Keep the outgoing camera still while Cinemachine blends to the coffin.
            if (!wakeShot.enabled)
            {
                var (eye, turn) = Angled(Eye + at, (Look - Eye).normalized, Look.y, orbit, low);
                if (Aside > 0f && Speed > 0f && GameSettings.CameraFx) eye += turn * Vector3.right * (Beside(cam.projectionMatrix, eye, turn, finished ? focus : Look, AsideAt) * Aside);
                baseShot.transform.SetPositionAndRotation(eye, turn);
            }
            brain.ManualUpdate();
            cam.transform.position += shake;
            color.saturation.Override(saturation);
            vignette.intensity.Override(vignetteAmount);
        }

        // How far to slide the eye to its right so that a point lands x (0 left, 1 right) across the screen.
        public static float Beside(Matrix4x4 lens, Vector3 eye, Quaternion turn, Vector3 point, float x)
        {
            var at = Quaternion.Inverse(turn) * (point - eye);
            return at.x - (2f * x - 1f + lens[0, 2]) * at.z / lens[0, 0];
        }

        // battle-camera.md 14: angle shots turn about the ground point at screen center, so the shot's target stays framed.
        public static (Vector3 eye, Quaternion turn) Angled(Vector3 eye, Vector3 dir, float groundY, float orbit, float low)
        {
            var pivot = eye + dir * ((groundY - eye.y) / dir.y);
            var arm = Quaternion.Euler(0f, orbit, 0f) * (eye - pivot);
            arm = Quaternion.AngleAxis(low, Vector3.Cross(Vector3.up, arm)) * arm;
            return (pivot + arm, Quaternion.LookRotation(-arm));
        }
    }
}
