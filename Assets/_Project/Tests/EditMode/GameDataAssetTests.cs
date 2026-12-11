using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using VampireSpawn.Core;
using VampireSpawn.Game.Data;

namespace VampireSpawn.Tests
{
    public class GameDataAssetTests
    {
        const string Json = "Assets/_Project/Data/GameData.json";

        [TearDown] public void BackToShipped() => GameData.Use(null);

        // The shipped file as a plain tree, so a test can change values without touching the file.
        static Dictionary<string, object> Tree() => D(GameDataJson.Parse(File.ReadAllText(Json)));
        static Dictionary<string, object> D(object o) => (Dictionary<string, object>)o;
        static List<object> L(object o) => (List<object>)o;
        static Dictionary<string, object> Spot(string kind, int col, int row) => new Dictionary<string, object> { { "Kind", kind }, { "Col", (double)col }, { "Row", (double)row } };
        static Dictionary<string, object> Knight(Dictionary<string, object> t) => L(t["Types"]).Select(D).First(u => (string)u["Key"] == "knight");

        [Test]
        public void ShippedDataIsComplete()
        {
            var root = AssetDatabase.LoadAssetAtPath<GameDataAsset>("Assets/_Project/Data/GameData.asset");
            Assert.AreEqual(Json, AssetDatabase.GetAssetPath(root.json), "씬이 쓰는 GameData.asset 이 GameData.json 을 가리킨다");
            Assert.IsEmpty(GameDataJson.Read(File.ReadAllText(Json)).Validate(), "도구 모음 > 데이터 검사 에 나오는 문제를 고친다");
        }

        [Test]
        public void EveryUnitTypeHasThreeUpgradesOfDifferentPrices()
        {
            foreach (var t in GameData.Types)
            {
                var b = GameData.Branches(t.Key);
                Assert.AreEqual(3, b.Length, t.Key);
                Assert.AreEqual(3, b.Select(u => u.Cost).Distinct().Count(), t.Key + " upgrades each have their own price");
                Assert.IsTrue(b[0].Inherit, t.Key + " branch 1 carries over to a spawn");
                Assert.IsFalse(b[1].Inherit || b[2].Inherit, t.Key + " branches 2 and 3 do not");
            }
        }

        [Test]
        public void GameReadsTheDataInUse()
        {
            var t = Tree();
            var shippedHp = (int)(double)Knight(t)["Hp"];
            Knight(t)["Hp"] = 21.0;
            D(t["Rules"])["MoonWake"] = 2.0;
            D(L(t["Stages"])[0])["Pop"] = 13.0;
            GameData.Use(GameDataJson.Read(t));
            var b = new Battle(GameData.Stages[0]);
            Assert.AreEqual(21, b.Allies.First(u => u.Type == "knight").MaxHp);
            Assert.AreEqual(2, Rules.MoonWake);
            Assert.AreEqual(13, b.Stage.Pop);
            GameData.Use(null);
            Assert.AreEqual(shippedHp, new Battle(GameData.Stages[0]).Allies.First(u => u.Type == "knight").MaxHp, "Use(null) reads the file again");
        }

        [Test]
        public void ValidateNamesBrokenData()
        {
            var t = Tree();
            var s = D(L(t["Stages"])[1]);
            var map = L(s["Map"]);
            map[2] = (string)map[2] + ".";
            var enemies = L(s["Enemies"]);
            enemies.Add(Spot(EnemyType.Vampire, 0, 0));
            enemies.Add(Spot("ghost", 1, 0));
            var grouped = Spot("skeleton", 2, 0);
            grouped["Group"] = "g";
            enemies.Add(grouped);
            L(s["Sample"]).Add(Spot("hunter", 0, 1));
            s["Units"] = new List<object> { "dragoon" };
            var ups = L(t["Upgrades"]);
            D(ups[0])["Id"] = D(ups[1])["Id"];
            var problems = string.Join("\n", GameDataJson.Read(t).Validate());
            StringAssert.Contains("지도 2행 길이", problems);
            StringAssert.Contains("뱀파이어는 보스 처치 장에 하나", problems);
            StringAssert.Contains("없는 적 ghost", problems);
            StringAssert.Contains("없는 병종 dragoon", problems);
            StringAssert.Contains("배치 구역 밖", problems);
            StringAssert.Contains("쓸 수 없는 병종", problems);
            StringAssert.Contains("원정 장은 출전 병종 목록(Units)을 두지 않는다", problems);
            StringAssert.Contains("강화 id", problems);
            StringAssert.Contains("묶음 g 의 skeleton 2,0 은(는) 경계가 아니다", problems);
        }

        // docs/art/stage-dressing.md 8: a look belongs to a gap cell only, and the old water glyph is gone from the rule map.
        [Test]
        public void ValidateNamesBrokenLooks()
        {
            var t = Tree();
            var s = D(L(t["Stages"])[3]);
            var map = L(s["Map"]).Cast<string>().ToList();
            var c = map[0][0] == '_' ? 1 : 0;
            var looks = map.Select(row => (object)new string('.', row.Length)).ToList();
            looks[0] = ((string)looks[0]).Remove(c, 1).Insert(c, "~");
            s["Looks"] = looks;
            var next = L(D(L(t["Stages"])[4])["Map"]);
            next[0] = "~" + ((string)next[0]).Substring(1);
            var problems = string.Join("\n", GameDataJson.Read(t).Validate());
            StringAssert.Contains("은(는) 틈(_) 칸에만", problems);
            StringAssert.Contains("옛 물 ~ 는 칸 _ + 모습 ~", problems);
        }

        // A hand-edited file must not pass a typo silently.
        [Test]
        public void ReaderNamesTyposAndBadSyntax()
        {
            var t = Tree();
            D(L(t["Minions"])[0])["Atck"] = 1.0;
            StringAssert.Contains("\"Atck\"", Assert.Throws<FormatException>(() => GameDataJson.Read(t)).Message);
            t = Tree();
            D(L(D(L(t["Stages"])[1])["Enemies"])[0])["Stance"] = "Charg";
            StringAssert.Contains("Guard", Assert.Throws<FormatException>(() => GameDataJson.Read(t)).Message);
            StringAssert.Contains("3행", Assert.Throws<FormatException>(() => GameDataJson.Parse("{\n\"a\": 1,\n}")).Message);
        }
    }
}
