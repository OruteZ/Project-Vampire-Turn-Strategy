using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;
using VampireSpawn.Core;
using VampireSpawn.Game;
using VampireSpawn.Game.Screens;
using MB = UnityEngine.InputSystem.LowLevel.MouseButton;
using Object = UnityEngine.Object;

namespace VampireSpawn.Editor
{
    // docs/dev/howto-clips.md: plays one Storyboard on the real battle screen (play mode) with a virtual mouse and keyboard,
    // and appends every frame as raw RGB24 864x486 to <out>/<id>.rgb for tools/guide/record.sh to encode. Report: <out>/<id>.txt.
    public sealed class HowtoRecorder
    {
        public const int Width = 864, Height = 486;
        static readonly BindingFlags NF = BindingFlags.Instance | BindingFlags.NonPublic;

        public static async Task<string> Record(string id, string outDir)
        {
            Directory.CreateDirectory(outDir);
            var r = new HowtoRecorder(id, outDir);
            await r.Go();
            var text = r.log.ToString();
            File.WriteAllText(Path.Combine(outDir, id + ".txt"), text);
            return text;
        }

        readonly string id, dir;
        readonly StringBuilder log = new StringBuilder();
        readonly List<string> fails = new List<string>();
        Storyboard s;

        readonly List<InputDevice> disabled = new List<InputDevice>();
        Mouse mouse;
        Keyboard kb;
        BattleFlow bf;
        BattleCamera cam;
        Camera view;
        Coroutine co;
        Overlay overlay;
        FileStream raw;
        RenderTexture rt;
        Texture2D small;
        byte[] buf;
        bool done;
        double lastTick;

        int frame, glide = -1;
        bool arrived = true;
        Vector2 cursor, from, ringAt, sent;
        Buttons lastHeld;
        readonly List<double> udt = new List<double>(), realMs = new List<double>(), capMs = new List<double>();
        float d0, y0, maxDist, maxYaw, maxPan;
        readonly HashSet<string> seen = new HashSet<string>();
        bool detailSeen, busy;
        Vector3 p0;

        HowtoRecorder(string id, string dir) { this.id = id; this.dir = dir; }

        static double Now => EditorApplication.timeSinceStartup;
        static string F(double v) => v.ToString("0.0000", CultureInfo.InvariantCulture);

        // Polls once per editor update; a throwing condition counts as not yet (scenes swap underneath it).
        static Task Until(Func<bool> ok, double seconds, string what)
        {
            var result = new TaskCompletionSource<bool>();
            var end = Now + seconds;
            string last = null;
            void Tick()
            {
                var hit = false;
                try { hit = ok(); } catch (Exception e) { last = e.Message; }
                if (hit) { EditorApplication.update -= Tick; result.TrySetResult(true); }
                else if (Now > end) { EditorApplication.update -= Tick; result.TrySetException(new TimeoutException("timed out: " + what + (last == null ? "" : " (" + last + ")"))); }
            }
            EditorApplication.update += Tick;
            return result.Task;
        }

        async Task Go()
        {
            var oldPrefs = PlayerPrefs.HasKey(Campaign.SaveKey) ? PlayerPrefs.GetString(Campaign.SaveKey) : null;
            var oldFolder = SaveSlots.Folder;
            var oldCapture = Time.captureFramerate;
            var oldTarget = Application.targetFrameRate;
            var oldHasClip = HowtoWindow.HasClip;
            var oldLocale = LocalizationSettings.SelectedLocale;
            var keys = new[] { "battle.speed", "battle.hudZoom", "camera.fx", "camera.shake" };
            var had = keys.Where(PlayerPrefs.HasKey).ToList();
            var (oldSpeed, oldZoom, oldFx, oldShake) = (GameSettings.Speed, GameSettings.HudZoom, GameSettings.CameraFx, GameSettings.Shake);
            var saves = Path.Combine(dir, "saves-tmp");
            try
            {
                s = Storyboard.Of(id);
                log.Append("clip ").Append(s.Id).Append(" stage ").Append(s.Stage).Append(" frames ").Append(s.Frames).Append(" seconds ").Append(F(s.Seconds)).Append('\n');
                if (!EditorApplication.isPlaying) throw new InvalidOperationException("not in play mode");
                await Until(() => App.Campaign != null, 30, "a screen loaded the campaign");
                // The editor's persistentDataPath and PlayerPrefs are shared by every work tree (docs/areas/ui.md).
                Directory.CreateDirectory(saves);
                SaveSlots.Folder = saves;
                HowtoWindow.HasClip = _ => false;
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("ko");
                GameSettings.Speed = s.Speed;
                GameSettings.HudZoom = GameSettings.HudZooms[0];
                GameSettings.CameraFx = true;
                GameSettings.Shake = 1f;

                StageConsole.New(s.Stage, s.Formation);
                var setup = StageConsole.Do(s.Setup);
                if (setup.Contains(" -> NO") || setup.Contains("? ")) throw new Exception("set-up failed:\n" + setup);
                var battle = StageConsole.B;
                // 213-20: before the battle opens. The real mouse, busy in other windows, reaches the game view too, and a drag during the opening had picked three allies.
                foreach (var d in InputSystem.devices.ToList())
                    if ((d is UnityEngine.InputSystem.Pointer || d is Keyboard) && d.enabled) { InputSystem.DisableDevice(d); disabled.Add(d); }
                mouse = InputSystem.AddDevice<Mouse>("HowtoRecorderMouse");
                kb = InputSystem.AddDevice<Keyboard>("HowtoRecorderKeyboard");
                mouse.MakeCurrent();
                kb.MakeCurrent();
                App.GoBattle(battle, default(Message));
                await Until(() => (bf = Object.FindFirstObjectByType<BattleFlow>()) != null && bf.input.Session != null && bf.input.Session.Battle == battle, 60, "battle open");
                // 192-4: after the opening sweep ends the camera still eases back (SmoothSeconds 0.6), and frame 0 caught it mid-way. Three quiet seconds first.
                var quiet = Now;
                await Until(() => { if (bf.input.battle.IsBusy || bf.input.battle.Staging) quiet = Now; return Now - quiet > 3; }, 60, "battle settled");
                log.Append("screen ").Append(Screen.width).Append('x').Append(Screen.height).Append('\n');
                if (Math.Abs(Screen.width * 9 - Screen.height * 16) > 16) throw new Exception("game view " + Screen.width + "x" + Screen.height + " is not 16:9");
                if (bf.input.Session.Selected != null || bf.input.Session.Group.Count > 0) throw new Exception("an ally is picked before the clip begins");

                var before = battle.Orders.Count;
                view = bf.input.battle.board.viewCamera;
                cam = Object.FindFirstObjectByType<BattleCamera>();
                if (s.CameraHome)
                {
                    if (cam == null) throw new Exception("no BattleCamera");
                    (d0, y0, p0) = (Field<float>("distanceNow"), Field<float>("yawNow"), Field<Vector3>("panNow"));
                }
                overlay = new Overlay(bf.input.battle.board.art, s.UsesMouse);
                raw = new FileStream(Path.Combine(dir, s.Id + ".rgb"), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                // 192-1: under captureFramerate, unscaledDeltaTime still follows the real clock, and the camera, banners and Fx run on it; 30 real fps keeps them in step.
                Application.targetFrameRate = Storyboard.Fps;
                Time.captureFramerate = Storyboard.Fps;
                cursor = Resolve(s.Rest);
                lastTick = Now;
                co = bf.StartCoroutine(Roll());
                await Until(() => done || Now - lastTick > 20, s.Seconds * 6 + 60, "recording");
                if (!done) throw new Exception("end-of-frame callback stalled at frame " + frame);
                Check(battle.Orders.Skip(before).ToArray());
            }
            catch (Exception e) { fails.Add(e.GetType().Name + ": " + e.Message); }
            finally
            {
                if (co != null && bf != null) bf.StopCoroutine(co);
                Time.captureFramerate = oldCapture;
                Application.targetFrameRate = oldTarget;
                if (mouse != null) InputSystem.RemoveDevice(mouse);
                if (kb != null) InputSystem.RemoveDevice(kb);
                foreach (var d in disabled) InputSystem.EnableDevice(d);
                raw?.Dispose();
                overlay?.Dispose();
                if (rt != null) { rt.Release(); Object.Destroy(rt); }
                if (small != null) Object.Destroy(small);
                // Leave the battle before restoring, so a late auto save cannot write after the restore.
                if (Object.FindFirstObjectByType<BattleFlow>() != null)
                {
                    App.GoMenu();
                    try { await Until(() => Object.FindFirstObjectByType<BattleFlow>() == null, 30, "battle left"); }
                    catch (Exception e) { fails.Add("restore: " + e.Message); }
                }
                SaveSlots.Folder = oldFolder;
                if (oldPrefs != null) PlayerPrefs.SetString(Campaign.SaveKey, oldPrefs); else PlayerPrefs.DeleteKey(Campaign.SaveKey);
                (GameSettings.Speed, GameSettings.HudZoom, GameSettings.CameraFx, GameSettings.Shake) = (oldSpeed, oldZoom, oldFx, oldShake);
                foreach (var k in keys.Except(had)) PlayerPrefs.DeleteKey(k);
                PlayerPrefs.Save();
                HowtoWindow.HasClip = oldHasClip;
                if (oldLocale != null) LocalizationSettings.SelectedLocale = oldLocale;
                try { Directory.Delete(saves, true); } catch { }
                log.Append("restored: captureFramerate=").Append(Time.captureFramerate).Append(" targetFrameRate=").Append(Application.targetFrameRate)
                    .Append(" saveFolder=").Append(SaveSlots.Folder == oldFolder).Append(" campaignPrefs=").Append((PlayerPrefs.HasKey(Campaign.SaveKey) ? PlayerPrefs.GetString(Campaign.SaveKey) : null) == oldPrefs)
                    .Append(" devices=").Append(InputSystem.devices.Count(d => d.name.StartsWith("HowtoRecorder"))).Append(" reEnabled=").Append(disabled.All(d => d.enabled)).Append('\n');
            }
            foreach (var f in fails) log.Append("FAIL ").Append(f).Append('\n');
        }

        T Field<T>(string name) => (T)(typeof(BattleCamera).GetField(name, NF) ?? throw new MissingFieldException("BattleCamera." + name)).GetValue(cam);

        // End of frame n: capture what frame n showed, then queue the input and overlay frame n+1 shows.
        IEnumerator Roll()
        {
            var eof = new WaitForEndOfFrame();
            Exception error = null;
            // 192-4: the first clip of a play session stalled 8.6 s on an early frame (192-1 saw the same); these frames take the stall before frame 0.
            for (var i = 0; i < 5 && error == null; i++)
            {
                yield return eof;
                lastTick = Now;
                try { Capture(false); } catch (Exception e) { error = e; }
            }
            if (error == null) try { Apply(0); } catch (Exception e) { error = e; }
            var last = Now;
            while (error == null)
            {
                yield return eof;
                var now = Now;
                lastTick = now;
                try
                {
                    if (frame > 0) { udt.Add(Time.unscaledDeltaTime); realMs.Add((now - last) * 1000); }
                    last = now;
                    Capture();
                    Watch();
                    if (++frame >= s.Frames) break;
                    Apply(frame);
                }
                catch (Exception e) { error = e; }
            }
            if (error != null) fails.Add("frame " + frame + ": " + error.Message);
            done = true;
        }

        void Apply(int n)
        {
            var p = s.At(n);
            if (p.Glide != glide) { from = cursor; glide = p.Glide; arrived = false; }
            if (glide >= 0 && !arrived)
            {
                cursor = Vector2.Lerp(from, Resolve(p.To), p.Mix);
                arrived = p.Mix >= 1f;
            }
            if ((p.Held & ~lastHeld) != 0) ringAt = cursor;
            var st = new MouseState { position = cursor, delta = n == 0 ? Vector2.zero : cursor - sent, scroll = new Vector2(0f, 120f * p.Wheel) };
            if ((p.Held & Buttons.Left) != 0) st = st.WithButton(MB.Left);
            if ((p.Held & Buttons.Right) != 0) st = st.WithButton(MB.Right);
            if ((p.Held & Buttons.Middle) != 0) st = st.WithButton(MB.Middle);
            InputSystem.QueueStateEvent(mouse, st);
            sent = cursor;
            InputSystem.QueueStateEvent(kb, p.Key == null ? new KeyboardState() : new KeyboardState(KeyOf(p.Key)));
            lastHeld = p.Held;
            overlay.Show(cursor, p, ringAt, p.Key == null ? null : s.Beats.First(b => b.Key == p.Key).Caption);
            foreach (var b in s.Starting(n))
                log.Append("beat f").Append(n).Append(" t=").Append((n / (float)Storyboard.Fps).ToString("0.00", CultureInfo.InvariantCulture)).Append(' ').Append(b)
                    .Append(b.Of == Beat.Kind.Go ? " -> " + Resolve(b.To) : " at " + cursor).Append('\n');
        }

        static Key KeyOf(string name) => Enum.TryParse<Key>(name, out var k) ? k : throw new ArgumentException("not an Input System key: " + name);

        Vector2 Resolve(Target t)
        {
            Vector2 p;
            switch (t.Of)
            {
                case Target.Kind.Screen: p = new Vector2(t.X * Screen.width, (1f - t.Y) * Screen.height); break;
                case Target.Kind.Cell: p = OnScreen(bf.input.battle.board.HexToWorld(new Hex(t.Col, t.Row)), t); break;
                case Target.Kind.Unit: p = OnScreen((bf.input.battle.ViewOf(t.Id) ?? throw new Exception(t + " has no view")).transform.position, t); break;
                default:
                    var e = OnHud(t.Name) ?? throw new Exception(t + " is not on the HUD");
                    var full = e.panel.visualTree.worldBound;
                    p = new Vector2(e.worldBound.center.x / full.width * Screen.width, Screen.height - e.worldBound.center.y / full.height * Screen.height);
                    break;
            }
            if (!(p.x >= 0f && p.y >= 0f && p.x < Screen.width && p.y < Screen.height)) throw new Exception(t + " is off screen at " + p);
            return p;
        }

        // A battle HUD element by name, else by class, while it is drawn. Any match counts: the first `head-mov` sits under the sleeping vampire's hidden head and has no layout (192-5).
        VisualElement OnHud(string name)
        {
            var root = bf.transform.Find("Battle (UI Toolkit)")?.GetComponent<UIDocument>()?.rootVisualElement ?? throw new Exception("no battle HUD document");
            return root.Query<VisualElement>(name).ToList().Concat(root.Query<VisualElement>(className: name).ToList())
                .FirstOrDefault(e => e.resolvedStyle.display != DisplayStyle.None && e.worldBound.width > 0f);
        }

        Vector2 OnScreen(Vector3 world, Target t)
        {
            var q = view.WorldToScreenPoint(world);
            if (q.z <= 0f) throw new Exception(t + " is behind the camera");
            return q;
        }

        // 192-1: CaptureScreenshotAsTexture costs 2.3 ms at 1280x720; the GPU shrinks it and only 864x486 comes back.
        void Capture(bool keep = true)
        {
            var t0 = Now;
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                if (rt == null)
                {
                    rt = new RenderTexture(Width, Height, 0, RenderTextureFormat.ARGB32, shot.isDataSRGB ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Linear);
                    rt.Create();
                    small = new Texture2D(Width, Height, TextureFormat.RGB24, false, !shot.isDataSRGB);
                    buf = new byte[Width * Height * 3];
                }
                Graphics.Blit(shot, rt);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                small.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                RenderTexture.active = prev;
                small.GetRawTextureData<byte>().CopyTo(buf);
                if (keep)
                {
                    raw.Write(buf, 0, buf.Length);
                    if (frame == 0) Orient(shot);
                }
            }
            finally { Object.Destroy(shot); }
            if (keep) capMs.Add((Now - t0) * 1000);
        }

        // Which way the raw rows run, and whether the shrunk frame still matches the screen (orientation, colour space).
        void Orient(Texture2D shot)
        {
            double same = 0, flip = 0;
            const int gx = 16, gy = 9;
            for (var j = 0; j < gy; j++)
                for (var i = 0; i < gx; i++)
                {
                    float u = (i + 0.5f) / gx, v = (j + 0.5f) / gy;
                    Color32 c = shot.GetPixelBilinear(u, v);
                    int x = (int)(u * Width), y = (int)(v * Height);
                    same += Diff(c, x, y);
                    flip += Diff(c, x, Height - 1 - y);
                }
            same /= gx * gy;
            flip /= gx * gy;
            log.Append(flip < same ? "rows top-first" : "rows bottom-first").Append(" (diff ").Append(F(same)).Append(" flipped ").Append(F(flip)).Append(")\n");
            if (Math.Min(same, flip) > 20) fails.Add("the shrunk frame does not match the screen (mean channel diff " + F(Math.Min(same, flip)) + ")");
        }

        double Diff(Color32 c, int x, int y)
        {
            var i = (y * Width + x) * 3;
            return (Math.Abs(c.r - buf[i]) + Math.Abs(c.g - buf[i + 1]) + Math.Abs(c.b - buf[i + 2])) / 3.0;
        }

        void Watch()
        {
            if (s.Shown != null) foreach (var n in s.Shown) if (OnHud(n) != null) seen.Add(n);
            detailSeen |= UnitDetail.IsOpen;
            var was = busy;
            busy = bf.input.battle.IsBusy || bf.input.Session.Battle.Phase != Phase.Player;
            // When a clip runs out before the playback, these lines say how much time its beats must give back.
            if (busy != was) log.Append(busy ? "busy f" : "idle f").Append(frame).Append(" t=").Append((frame / (float)Storyboard.Fps).ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');
            if (!s.CameraHome) return;
            maxDist = Mathf.Max(maxDist, Mathf.Abs(Field<float>("distanceNow") - d0));
            maxYaw = Mathf.Max(maxYaw, Mathf.Abs(Mathf.DeltaAngle(Field<float>("yawNow"), y0)));
            maxPan = Mathf.Max(maxPan, (Field<Vector3>("panNow") - p0).magnitude);
        }

        static string Stats(List<double> xs) => xs.Count == 0 ? "none" : "mean " + F(xs.Average()) + " min " + F(xs.Min()) + " max " + F(xs.Max());

        void Check(string[] orders)
        {
            log.Append("udt ").Append(Stats(udt)).Append('\n').Append("realMs ").Append(Stats(realMs)).Append('\n').Append("captureMs ").Append(Stats(capMs)).Append('\n');
            // The camera, banners and Fx run on the real clock, so a stalled frame shows as a jump in the clip.
            if (realMs.Count > 0 && realMs.Max() > 250) fails.Add("a frame took " + F(realMs.Max()) + " ms of real time at frame " + (realMs.IndexOf(realMs.Max()) + 1) + " (record again)");
            log.Append("orders: ").Append(string.Join(" | ", orders)).Append('\n');
            if (s.Orders != null && !orders.SequenceEqual(s.Orders)) fails.Add("orders were [" + string.Join(" | ", orders) + "], expected [" + string.Join(" | ", s.Orders) + "]");
            var speed = bf.input.battle.speed;
            log.Append("speed ").Append(speed).Append('\n');
            if (s.SpeedAfter > 0f && !Mathf.Approximately(speed, s.SpeedAfter)) fails.Add("speed " + speed + ", expected " + s.SpeedAfter);
            log.Append("shown ").Append(string.Join(" | ", seen)).Append(" detail ").Append(detailSeen).Append(" busyAtEnd ").Append(busy).Append('\n');
            if (s.Shown != null) foreach (var n in s.Shown.Except(seen)) fails.Add(n + " never showed on the HUD");
            if (s.Detail && !(detailSeen && !UnitDetail.IsOpen)) fails.Add("the unit detail window did not open and close");
            if (s.Idle && busy) fails.Add("enemy playback was still running at the last frame");
            if (!s.CameraHome) return;
            float vd = Field<float>("viewDistance"), vy = Field<float>("viewYaw"), dn = Field<float>("distanceNow"), yn = Field<float>("yawNow");
            var pan = (Field<Vector3>("panNow") - Field<Vector3>("viewPan")).magnitude;
            log.Append("camera moved: distance ").Append(F(maxDist)).Append(" yaw ").Append(F(maxYaw)).Append(" pan ").Append(F(maxPan))
                .Append(" | end: viewDistance ").Append(F(vd)).Append(" viewYaw ").Append(F(vy)).Append(" distanceNow ").Append(F(dn)).Append(" yawNow ").Append(F(yn)).Append(" panGap ").Append(F(pan)).Append('\n');
            if (!(maxDist > 0.05f || maxYaw > 5f || maxPan > 0.5f)) fails.Add("the camera never moved");
            if (!(Mathf.Abs(vd - 1f) < 1e-4f && Mathf.Abs(Mathf.DeltaAngle(vy, 0f)) < 0.01f && Mathf.Abs(dn - 1f) < 0.02f && Mathf.Abs(Mathf.DeltaAngle(yn, 0f)) < 1f && pan < 0.1f))
                fails.Add("the camera did not settle on the fit view");
        }

        // tutorial.md 5-1 4-7, drawn into the game so the capture holds it: cursor, click ring, mouse picture, key picture.
        sealed class Overlay : IDisposable
        {
            readonly GameObject go;
            readonly PanelSettings panel;
            readonly VisualElement paint;
            readonly Label key;
            readonly Image arrow;
            readonly Texture2D arrowTex;
            readonly Vector2Int hot;
            readonly bool mouseShown;
            Vector2 cursor, ringAt;
            Pose pose;

            // 192-6: the left edge at mid height. The bottom right is where the game puts the hover panel and tooltips, the bottom left the roster, the top corners the objective.
            const float Middle = 0.47f;

            public Overlay(ArtCatalog art, bool mouse)
            {
                var like = art.panel;
                mouseShown = mouse;
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                panel.themeStyleSheet = like.themeStyleSheet;
                panel.scaleMode = PanelScaleMode.ConstantPixelSize;
                panel.scale = 1f;
                panel.sortingOrder = like.sortingOrder + 1000f;
                go = new GameObject("Howto Recorder Overlay");
                go.SetActive(false);
                go.AddComponent<UIDocument>().panelSettings = panel;
                go.SetActive(true);
                var root = go.GetComponent<UIDocument>().rootVisualElement;
                root.pickingMode = PickingMode.Ignore;
                ToolkitKit.UseFonts(root);
                paint = new VisualElement { pickingMode = PickingMode.Ignore };
                paint.style.position = Position.Absolute;
                paint.style.left = paint.style.top = paint.style.right = paint.style.bottom = 0f;
                paint.generateVisualContent += Draw;
                root.Add(paint);
                key = new Label { pickingMode = PickingMode.Ignore };
                key.style.position = Position.Absolute;
                key.style.display = DisplayStyle.None;
                key.style.backgroundColor = Ui.Alpha(Ui.Deep, 0.92f);
                key.style.borderTopColor = key.style.borderBottomColor = key.style.borderLeftColor = key.style.borderRightColor = Ui.Line;
                key.style.color = Ui.Bone;
                key.style.unityFontStyleAndWeight = FontStyle.Bold;
                key.style.unityTextAlign = TextAnchor.MiddleCenter;
                key.style.whiteSpace = WhiteSpace.NoWrap;
                root.Add(key);
                (arrowTex, hot) = GameCursor.Make(art, Mathf.RoundToInt(0.05f * Screen.height));
                arrow = new Image { image = arrowTex, pickingMode = PickingMode.Ignore };
                arrow.style.position = Position.Absolute;
                root.Add(arrow);
            }

            public void Dispose()
            {
                Object.Destroy(go);
                Object.Destroy(panel);
                Object.Destroy(arrowTex);
            }

            public void Show(Vector2 at, Pose p, Vector2 ring, string caption)
            {
                cursor = at;
                ringAt = ring;
                pose = p;
                paint.MarkDirtyRepaint();
                var size = paint.contentRect.size;
                if (size.y > 0f && arrowTex != null)
                {
                    float k = size.y / Screen.height;
                    arrow.style.width = arrow.style.height = arrowTex.width * k;
                    arrow.style.left = at.x * size.x / Screen.width - hot.x * k;
                    arrow.style.top = size.y - at.y * k - hot.y * k;
                }
                if (caption == null || !(size.y > 0f)) { key.style.display = DisplayStyle.None; return; }
                float h = size.y, cap = 0.11f * h, d = 0.22f * h, edge = Mathf.Max(2f, 0.03f * cap), round = 0.15f * cap;
                key.text = caption;
                key.style.display = DisplayStyle.Flex;
                key.style.height = cap;
                key.style.fontSize = cap * 0.6f;
                key.style.paddingLeft = key.style.paddingRight = cap * 0.22f;
                key.style.borderTopWidth = key.style.borderBottomWidth = key.style.borderLeftWidth = key.style.borderRightWidth = edge;
                key.style.borderTopLeftRadius = key.style.borderTopRightRadius = key.style.borderBottomLeftRadius = key.style.borderBottomRightRadius = round;
                key.style.left = 0.04f * h + (mouseShown ? d + 0.02f * h : 0f);
                key.style.top = Middle * h - cap / 2f;
            }

            void Draw(MeshGenerationContext mgc)
            {
                var r = paint.contentRect;
                if (!(r.height > 0f)) return;
                var p = mgc.painter2D;
                var h = r.height;
                Vector2 At(Vector2 screen) => new Vector2(screen.x * r.width / Screen.width, h - screen.y * h / Screen.height);
                if (mouseShown)
                {
                    var d = 0.22f * h;
                    var c = new Vector2(0.04f * h + d / 2f, Middle * h);
                    p.fillColor = Ui.Alpha(Ui.Ink, 0.7f);
                    p.BeginPath();
                    p.Arc(c, d / 2f, 0f, 360f);
                    p.Fill();
                    MouseGlyph(p, c, d * 0.7f / 24f);
                }
                if (pose.Ring >= 0f)
                {
                    p.strokeColor = Ui.Bone;
                    p.lineWidth = 3f * h / 1080f;
                    p.BeginPath();
                    p.Arc(At(ringAt), Mathf.Max(0.5f, 32f * h / 1080f * pose.Ring / Storyboard.RingSeconds), 0f, 360f);
                    p.Stroke();
                }
            }


            // UI/Guide/*.svg drawn by hand in their 24-unit box: those files bake the fill colour, and the picture needs an idle state and a `moon` fill.
            void MouseGlyph(Painter2D p, Vector2 c, float m)
            {
                Vector2 P(float x, float y) => c + new Vector2(x - 12f, y - 12f) * m;
                void Tri(Vector2 a, Vector2 b, Vector2 d) { p.BeginPath(); p.MoveTo(a); p.LineTo(b); p.LineTo(d); p.ClosePath(); p.Fill(); }
                var moon = Ui.Sun;
                p.fillColor = moon;
                if ((pose.Held & Buttons.Left) != 0)
                {
                    p.BeginPath(); p.MoveTo(P(7.5f, 10.6f)); p.LineTo(P(7.5f, 8f)); p.Arc(P(12f, 8f), 4.5f * m, 180f, 270f); p.LineTo(P(12f, 10.6f)); p.ClosePath(); p.Fill();
                }
                if ((pose.Held & Buttons.Right) != 0)
                {
                    p.BeginPath(); p.MoveTo(P(16.5f, 10.6f)); p.LineTo(P(16.5f, 8f)); p.Arc(P(12f, 8f), 4.5f * m, 360f, 270f, ArcDirection.CounterClockwise); p.LineTo(P(12f, 10.6f)); p.ClosePath(); p.Fill();
                }
                var middle = (pose.Held & Buttons.Middle) != 0;
                var wheel = middle || pose.WheelShown != 0;
                p.strokeColor = Ui.Bone;
                p.lineCap = LineCap.Butt;
                p.lineWidth = 1.5f * m;
                p.BeginPath(); p.MoveTo(P(6.75f, 8f)); p.Arc(P(12f, 8f), 5.25f * m, 180f, 360f); p.LineTo(P(17.25f, 16f)); p.Arc(P(12f, 16f), 5.25f * m, 0f, 180f); p.ClosePath(); p.Stroke();
                p.lineWidth = 1.2f * m;
                p.BeginPath(); p.MoveTo(P(7f, 10.6f)); p.LineTo(P(17f, 10.6f)); p.Stroke();
                if (!wheel) { p.BeginPath(); p.MoveTo(P(12f, 3.5f)); p.LineTo(P(12f, 10.6f)); p.Stroke(); return; }
                p.strokeColor = moon;
                p.lineWidth = 2.8f * m;
                p.lineCap = LineCap.Round;
                p.BeginPath(); p.MoveTo(P(12f, 5.9f)); p.LineTo(P(12f, 8.1f)); p.Stroke();
                if (middle)
                {
                    Tri(P(0.5f, 7f), P(4.5f, 4f), P(4.5f, 10f));
                    Tri(P(23.5f, 7f), P(19.5f, 4f), P(19.5f, 10f));
                }
                else
                {
                    Tri(P(21f, 2.5f), P(23.5f, 5.5f), P(18.5f, 5.5f));
                    Tri(P(21f, 11.5f), P(18.5f, 8.5f), P(23.5f, 8.5f));
                }
            }
        }
    }
}
