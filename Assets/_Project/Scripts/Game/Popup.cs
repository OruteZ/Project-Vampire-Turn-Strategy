using UnityEngine;
using UnityEngine.UIElements;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Game
{
    // docs/art/ui-style.md 8-8: numbers and words popping out over a unit's head, on the battle HUD's own layer (never rebuilt with the HUD).
    public static class Popup
    {
        const float Life = 1f, Rise = 56f, Stack = 48f, Shake = 8f;

        public static VisualElement Layer;

        // speed: the playback speed (1x, 2x, 4x); the 1 s life is not doubled by the camera pace.
        public static void Spawn(int unitId, Vector3 at, string text, Color color, float size, bool number, bool shake, float speed)
        {
            if (Layer?.panel == null || speed <= 0f) return;
            var slot = 0;
            foreach (var c in Layer.Children()) if (c.userData is int id && id == unitId) slot++;
            slot = Mathf.Min(slot, 2);
            var l = new Label(text) { pickingMode = PickingMode.Ignore, userData = unitId };
            l.AddToClassList("floater");
            // Battle.uss: TextCore draws about 10% large, so token sizes go in at 0.9.
            l.style.fontSize = size * 0.9f;
            l.style.color = color;
            l.style.unityFontDefinition = ToolkitKit.Weight(number ? "Hahmlet-Black" : "Hahmlet-ExtraBold");
            Layer.Add(l);
            var t0 = Time.time;
            void Step()
            {
                var cam = Camera.main;
                var age = (Time.time - t0) * speed;
                if (age >= Life || cam == null || l.panel == null || cam.WorldToScreenPoint(at).z <= 0f) { l.RemoveFromHierarchy(); return; }
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(l.panel, at, cam);
                var pop = age < 0.09f ? Mathf.Lerp(1.8f, 0.92f, 1f - (1f - age / 0.09f) * (1f - age / 0.09f)) : Mathf.Lerp(0.92f, 1f, Mathf.Clamp01((age - 0.09f) / 0.03f));
                var k = (age - 0.12f) / 0.18f;
                var dx = shake && k > 0f && k < 1f ? Shake * (1f - k) * Mathf.Sin(k * 3f * Mathf.PI) : 0f;
                var up = Rise * (1f - Mathf.Pow(1f - Mathf.Clamp01((age - 0.12f) / 0.88f), 3f));
                l.style.left = p.x + dx;
                l.style.top = p.y - up - slot * Stack;
                l.style.scale = new Scale(Vector3.one * pop);
                l.style.opacity = Mathf.Min(age / 0.04f, 1f - Mathf.Clamp01((age - 0.7f) / 0.3f));
            }
            Step();
            l.schedule.Execute(Step).Every(16).Until(() => l.parent == null);
        }
    }
}
