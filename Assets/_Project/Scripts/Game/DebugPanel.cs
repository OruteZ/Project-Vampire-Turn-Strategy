#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using VampireSpawn.Core;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Game
{
    // The editor 디버그 window's campaign cheats inside a development build, toggled with `. Release builds compile none of it.
    public sealed class DebugPanel : MonoBehaviour
    {
        readonly KeyEdges keys = new KeyEdges();
        bool open, withBonus;
        int cleared;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var go = new GameObject(nameof(DebugPanel));
            DontDestroyOnLoad(go);
            go.AddComponent<DebugPanel>();
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && keys.Pressed("toggle", kb.backquoteKey.isPressed)) open = !open;
        }

        void OnGUI()
        {
            var c = App.Campaign;
            if (!open || c == null) return;
            var stages = Campaign.Stages;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * (Screen.height / 720f));
            GUILayout.BeginArea(new Rect(10, 10, 360, 220), GUI.skin.box);
            GUILayout.Label($"은화 {c.Gold} · 깬 장 {c.Cleared.Count}/{stages.Length} · 보너스 {c.BonusDone.Count} · 강화 {c.Upgrades.Count}/{GameData.Upgrades.Length}");
            if (GUILayout.Button("은화 +1000")) DebugCheats.Apply(DebugCheats.With(c, gold: c.Gold + 1000));
            GUILayout.Label("깬 장 수 " + cleared);
            cleared = Mathf.RoundToInt(GUILayout.HorizontalSlider(cleared, 0, stages.Length));
            withBonus = GUILayout.Toggle(withBonus, "보너스도 받은 것으로");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("진도 적용")) DebugCheats.Apply(DebugCheats.Progress(cleared, withBonus));
            if (GUILayout.Button("모두 깸")) DebugCheats.Apply(DebugCheats.Progress(stages.Length, withBonus));
            if (GUILayout.Button("처음부터")) DebugCheats.Apply(new Campaign());
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("갈래 받기");
            for (var n = 1; n <= 3; n++)
                if (GUILayout.Button(n.ToString())) DebugCheats.Apply(DebugCheats.With(c, ups: DebugCheats.Branch(n)));
            if (GUILayout.Button("비우기")) DebugCheats.Apply(DebugCheats.With(c, ups: new string[0]));
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
#endif
