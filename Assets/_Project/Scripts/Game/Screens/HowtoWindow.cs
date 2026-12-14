using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;
using VampireSpawn.Core;
using static VampireSpawn.Game.Screens.ToolkitKit;

namespace VampireSpawn.Game.Screens
{
    // docs/ui/tutorial.md 3: the centre guide window with its looping clip. BattleFlow owns the keys and the Tutorial; this only draws Tutorial.Window.
    public sealed class HowtoWindow
    {
        const string Break = "Component_DarkFantasyMenus_Section_Break_02", Folder = "Howto/";
        const int VideoW = 864, VideoH = 486;

        static HashSet<string> clips;
        static readonly HashSet<string> broken = new HashSet<string>();
        static bool logged;

        // A clip in Resources/Howto/<id> that has not failed to decode. The sweep and the desk swap this.
        public static Func<string, bool> HasClip = id =>
            !broken.Contains(id) && (clips ??= new HashSet<string>(Resources.LoadAll<VideoClip>(Folder.TrimEnd('/')).Select(c => c.name))).Contains(id);

        public static string Text(Moment m, string part) => Loc.T(m.Key(part), Rules.MoonWake);

        readonly ArtCatalog art;
        readonly VisualElement root, window, video, lines;
        readonly Label title, okText, count;
        readonly VisualElement ok;
        readonly VideoPlayer player;
        readonly RenderTexture frame;
        Pages shown;
        int shownAt;
        Moment Showing => shown?.Moment;

        public HowtoWindow(Transform host, ArtCatalog art, Action close, Action failed)
        {
            this.art = art;
            var panel = Zoomed(art.panel, 1f);
            panel.sortingOrder = art.panel.sortingOrder + 10f;
            var doc = Document(host, "Howto (UI Toolkit)", panel, art.howtoDocument);
            root = doc.rootVisualElement.Q("howto");
            window = root.Q("window");
            video = root.Q("video");
            title = root.Q<Label>("title");
            lines = root.Q("lines");
            Prefab(root.Q("break"), art.UiPrefab(Break), Ui.Line);
            ok = Btn(root.Q("ok"), art, Loc.T("howto.ok"), BtnKind.Primary, close);
            okText = ok.Q<Label>(className: "btn-text");
            count = root.Q<Label>("count");

            frame = new RenderTexture(VideoW, VideoH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            frame.Create();
            video.style.backgroundImage = new StyleBackground(Background.FromRenderTexture(frame));
            player = doc.gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.VideoClip;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = frame;
            player.isLooping = true;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.errorReceived += (_, message) =>
            {
                if (Showing != null) broken.Add(Showing.Id);
                if (!logged) Debug.LogError("tutorial clip failed: " + Showing?.Id + " " + message);
                logged = true;
                failed?.Invoke();
            };
            // The panel samples a render texture only when it repaints.
            video.schedule.Execute(() => { if (player.isPlaying) video.MarkDirtyRepaint(); }).Every(1);
            root.RegisterCallback<DetachFromPanelEvent>(_ => { frame.Release(); UnityEngine.Object.Destroy(frame); });
        }

        public void Show(Pages pages, bool locked)
        {
            ok.EnableInClassList("disabled", locked);
            if (pages == shown && (pages == null || pages.At == shownAt)) return;
            shown = pages;
            root.EnableInClassList("open", pages != null);
            player.Stop();
            if (pages == null) return;
            shownAt = pages.At;
            var m = pages.Moment;
            window.name = "Howto " + m.Id;
            okText.text = Loc.T(pages.Last ? "howto.ok" : "card.next");
            count.text = (pages.At + 1) + "/" + pages.All.Count;
            count.style.display = pages.All.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            title.text = Text(m, "title");
            lines.Clear();
            for (var i = 1; i <= 3; i++)
            {
                var row = E(lines, "howto-row");
                if (i > 1) row.style.marginTop = 10f;
                RingBadge(row, art, i.ToString(), 36f, Ui.Steel, Ui.Deep, Ui.Bone).Q<Label>().style.fontSize = 22f;
                Rich(row, Text(m, i.ToString()), "howto-text card");
            }
            var prev = RenderTexture.active;
            RenderTexture.active = frame;
            GL.Clear(false, true, Ui.Ink.linear);
            RenderTexture.active = prev;
            var clip = Resources.Load<VideoClip>(Folder + m.Id);
            if (clip == null) return;
            player.clip = clip;
            player.Play();
        }
    }
}
