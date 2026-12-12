using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace VampireSpawn.Tests
{
    // docs/ui/tutorial.md 3-2: while the guide window is up no game input acts. Every Game reader of the keyboard or mouse checks BattleFlow.Frozen.
    public class InputGateTests
    {
        const string Folder = "Assets/_Project/Scripts/Game";

        static readonly Dictionary<string, string> Exempt = new Dictionary<string, string>
        {
            { "CampaignMapView.cs", "camp scene, no battle" },
            { "CampFlow.cs", "camp scene, no battle" },
            { "MenuFlow.cs", "menu scene, no battle" },
            { "DebugPanel.cs", "developer cheat panel toggle" },
            { "ToolkitKit.cs", "pointer position helper the gated readers call" },
        };

        [Test]
        public void EveryInputReaderNamesTheGate()
        {
            var bad = Directory.GetFiles(Folder, "*.cs", SearchOption.AllDirectories)
                .Where(f => !Exempt.ContainsKey(Path.GetFileName(f)))
                .Where(f => File.ReadAllText(f) is var t && (t.Contains("Keyboard.current") || t.Contains("Mouse.current")) && !t.Contains("Frozen"))
                .Select(Path.GetFileName)
                .ToList();
            Assert.IsEmpty(bad, "reads Keyboard.current or Mouse.current without checking BattleFlow.Frozen (or add it to Exempt with a reason): " + string.Join(", ", bad));
        }

        [Test]
        public void ExemptFilesStillExist()
        {
            var names = Directory.GetFiles(Folder, "*.cs", SearchOption.AllDirectories).Select(Path.GetFileName).ToList();
            Assert.IsEmpty(Exempt.Keys.Where(k => !names.Contains(k)).ToList(), "stale Exempt entries");
        }
    }
}
