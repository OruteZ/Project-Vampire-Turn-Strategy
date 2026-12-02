using System.IO;
using System.Linq;
using NUnit.Framework;

namespace VampireSpawn.Tests
{
    // UI Toolkit vector SVG gradients look right in the editor but come out light grey in player builds (docs/areas/ui.md).
    public class SvgGradientTests
    {
        [Test]
        public void NoUiToolkitSvgUsesGradient()
        {
            var bad = Directory.GetFiles("Assets", "*.svg", SearchOption.AllDirectories)
                .Where(p => File.Exists(p + ".meta") && File.ReadAllText(p + ".meta").Contains("svgType: 3"))
                .Where(p => File.ReadAllText(p).Contains("Gradient"))
                .ToList();
            Assert.IsEmpty(bad, "UI Toolkit 벡터 SVG 에 그라데이션이 있다. 빌드에서 허옇게 나오니 단색으로 칠한다:\n" + string.Join("\n", bad));
        }
    }
}
