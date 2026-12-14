using NUnit.Framework;
using UnityEngine;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    public class GameCursorTests
    {
        [Test]
        public void FillIsWhiteRingIsInkHotspotIsTip()
        {
            const int n = 7;
            var mask = new float[n * n];
            mask[4 * n + 3] = 1f;
            mask[3 * n + 3] = mask[3 * n + 4] = 1f;
            var (px, hot) = GameCursor.Paint(mask, n, 1, Color.black);
            Assert.AreEqual(new Color32(255, 255, 255, 255), px[4 * n + 3]);
            Assert.AreEqual(new Color32(0, 0, 0, 255), px[5 * n + 3]);
            Assert.AreEqual(0, px[0].a);
            Assert.AreEqual(new Vector2Int(3, n - 1 - 4), hot);
        }
    }
}
