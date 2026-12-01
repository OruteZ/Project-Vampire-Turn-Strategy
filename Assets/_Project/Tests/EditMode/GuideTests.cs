using System.Linq;
using NUnit.Framework;
using VampireSpawn.Core;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/ui/tutorial.md: which guide a moment brings up, that it comes once, and that the prologue stays out of the campaign.
    public class GuideTests
    {
        static BattleSession Prologue() => new BattleSession(new Campaign().NewBattle(Campaign.IntroStage));

        [Test]
        public void ThePrologueStandsOutsideTheCampaign()
        {
            var intro = Campaign.IntroStage;
            Assert.IsNotNull(intro, "the shipped data has the prologue");
            Assert.AreEqual("demo", GameData.Stages[0].Id);
            CollectionAssert.DoesNotContain(Campaign.Stages.Select(s => s.Id).ToArray(), Guide.Intro);
            Assert.AreEqual(0, intro.Reward + intro.Bonus.Gold, "skipping it costs nothing");
            Assert.AreEqual(0, Campaign.NewRules(System.Array.FindIndex(Campaign.Stages, s => s.Id == Guide.Intro)).Length, "rule cards wait for stage 1");
        }

        [Test]
        public void ThePrologueResultStaysOutOfTheCampaign()
        {
            var s = Prologue();
            s.Start();
            var c = new Campaign();
            var over = OverInfo.From(s.Battle, false, c);
            Assert.IsTrue(over.Intro);
            Assert.IsFalse(over.Camp);
            Assert.AreEqual(0, c.Cleared.Count);
        }

        [Test]
        public void GuidesComeInOrderAndOnlyOnce()
        {
            var s = Prologue();
            var c = new Campaign();
            string Next()
            {
                var id = Guide.Next(s, c.Saw);
                if (id != null) c.SeeRule(Guide.Seen + id);
                return id;
            }
            Assert.AreEqual("place", Next());
            Assert.IsNull(Next(), "nothing else holds while deploying");
            s.Start();
            Assert.AreEqual("select", Next());
            Assert.AreEqual("corpse", Next(), "the villager's body lies there from the start");
            Assert.AreEqual(s.Battle.Corpses[0].Pos, Guide.At("corpse", s));
            s.Click(s.Battle.Allies.First().Pos);
            Assert.AreEqual("move", Next());
            s.Escape();
            s.EndTurn();
            Assert.AreEqual("spawn", Next(), "the body rose in the enemy phase");
            Assert.IsFalse(Guide.On("target", s));

            var back = Campaign.Parse(c.ToJson());
            Assert.IsTrue(back.Saw("guide:place"), "the save keeps the guides seen");
            back.ForgetSeen();
            Assert.IsFalse(back.Saw("guide:place"));
        }

        [Test]
        public void EveryGuideReadsInFull()
        {
            foreach (var id in Guide.Ids)
            {
                var card = BattleScreen.GuideCard(id);
                Assert.AreEqual(id, card.Id);
                Assert.IsNotNull(card.Icon, id);
                foreach (var text in new[] { card.Name, card.Desc })
                    Assert.IsFalse(string.IsNullOrEmpty(text) || text.Contains("{") || text.Contains("No translation"), id + ": " + text);
            }
        }
    }
}
