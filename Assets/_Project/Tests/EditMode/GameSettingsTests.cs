using NUnit.Framework;
using UnityEngine;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    // docs/ui/settings.md 7-5.
    public class GameSettingsTests
    {
        [Test]
        public void FrameRateTakesHoldAtOnceAndOnlyAsSixtyOrOneTwenty()
        {
            var (had, saved, target) = (PlayerPrefs.HasKey("frame.rate"), PlayerPrefs.GetInt("frame.rate"), Application.targetFrameRate);
            try
            {
                PlayerPrefs.DeleteKey("frame.rate");
                Assert.AreEqual(60, GameSettings.FrameRate, "before anything is picked");
                foreach (var f in GameSettings.FrameRates)
                {
                    GameSettings.FrameRate = f;
                    Assert.AreEqual(f, GameSettings.FrameRate);
                    Assert.AreEqual(f, Application.targetFrameRate);
                }
                PlayerPrefs.SetInt("frame.rate", 7);
                Assert.AreEqual(60, GameSettings.FrameRate, "a value that is not offered");
            }
            finally
            {
                if (had) PlayerPrefs.SetInt("frame.rate", saved); else PlayerPrefs.DeleteKey("frame.rate");
                PlayerPrefs.Save();
                Application.targetFrameRate = target;
            }
        }
    }
}
