using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VampireSpawn.Core;
using VampireSpawn.Game;

namespace VampireSpawn.Tests
{
    public class EnemyRangeTests
    {
        static readonly Hex Foe = new Hex(3, 2), Ally = new Hex(3, 5);

        static BattleSession Field(Placement[] enemies, string[] map = null, Placement? ally = null)
        {
            var stage = new Stage("demo", GameData.Types.Select(t => t.Key).ToArray(), 99, 99, 0, Goal.Boss,
                new Bonus(BonusType.NoEat, 0, 0), new Boss(30, 1, 0, 2, 0), map ?? Enumerable.Repeat(".......", 7).ToArray(),
                enemies.Append(new Placement(EnemyType.Vampire, 6, 0)).ToArray(), new Placement[0]);
            return new BattleSession(new Battle(stage, formation: new[] { ally ?? new Placement("archer", 3, 5) }));
        }

        [Test]
        public void StationaryHoverRespondsToAltAndEndTurnClearsSelectionBeforePlayback()
        {
            var s = Field(new[] { new Placement("skeleton", 3, 2, stance: Stance.Guard, alert: 2), new Placement("skeleton", 0, 2) });
            s.Start();
            var root = new GameObject("Overlay test");
            try
            {
                var board = root.AddComponent<BoardView>();
                board.art = AssetDatabase.LoadAssetAtPath<ArtCatalog>("Assets/_Project/Art/ArtCatalog.asset");
                board.Show(s.Battle.Stage);
                var overlay = root.AddComponent<OverlayView>();
                overlay.board = board;
                overlay.material = board.art.overlay;
                overlay.Show(s);
                var marks = overlay.GetComponent<MeshFilter>().sharedMesh;
                var idle = marks.vertexCount;
                var charger = new Hex(0, 2);
                overlay.SetHover(charger, false);
                var hoverOnly = marks.vertexCount;
                overlay.SetHover(charger, true);
                Assert.Greater(marks.vertexCount, hoverOnly);
                overlay.SetHover(charger, false);
                Assert.AreEqual(hoverOnly, marks.vertexCount);
                s.Click(Ally);
                overlay.Show(s);
                var range = root.transform.Find("AttackRange").GetComponent<MeshFilter>().sharedMesh;
                Assert.Greater(range.vertexCount, 0);
                overlay.SetHover(Foe, true);
                var alert = root.transform.Find("GuardAlert").gameObject;
                Assert.IsTrue(alert.activeSelf);
                Assert.IsTrue(overlay.AimShown);
                overlay.SetHover(Foe, false);
                Assert.IsFalse(alert.activeSelf);
                Assert.IsTrue(overlay.AimShown);
                overlay.SetHover(Foe, true);
                overlay.EndSelection(s);
                Assert.IsFalse(alert.activeSelf || overlay.AimShown);
                Assert.AreEqual(0, range.vertexCount);
                Assert.AreEqual(idle, marks.vertexCount);
                Assert.IsNull(s.Selected);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void OnlyTheHoveredEnemyShowsReachAndShotsWithoutChangingTheAllyOrder()
        {
            var s = Field(new[] { new Placement("skeleton", 3, 2), new Placement("skeleton", 2, 2) });
            Assert.IsNull(s.EnemyRange(null));
            Assert.IsNull(s.EnemyRange(new Hex(1, 1)));
            Assert.IsNull(s.EnemyRange(Ally));
            Assert.IsNull(s.EnemyRange(s.Battle.Vampire.Pos));
            CollectionAssert.Contains(s.EnemyRange(Foe).Attacks, Ally, "deployment preview");
            s.Start();
            s.Click(Ally);
            s.Toggle(SelectMode.Attack);
            var aim = s.AimAt(Foe);
            var preview = s.EnemyRange(Foe);
            CollectionAssert.Contains(preview.Moves, new Hex(3, 4));
            CollectionAssert.Contains(preview.Attacks, new Hex(3, 4), "a reachable cell can also be attacked");
            CollectionAssert.DoesNotContain(preview.Moves, Ally);
            CollectionAssert.Contains(preview.Attacks, Ally, "after two steps");
            CollectionAssert.DoesNotContain(preview.Attacks, new Hex(3, 6));
            CollectionAssert.DoesNotContain(preview.Attacks, new Hex(2, 2), "another enemy");
            CollectionAssert.DoesNotContain(preview.Attacks, Foe);
            CollectionAssert.AllItemsAreUnique(preview.Attacks);
            Assert.AreEqual(aim, s.AimAt(Foe));
            Assert.AreEqual(SelectMode.Attack, s.Mode);
        }

        [Test]
        public void AStationaryArcherUsesItsTowerAndCanShootAcrossGapsButNotWalls()
        {
            var map = Enumerable.Repeat(".......", 7).ToArray();
            map[1] = "...#...";
            map[2] = "...W...";
            map[3] = "..._...";
            var s = Field(new[] { new Placement("skeletonArcher", 3, 2, stance: Stance.Hold) }, map);
            var preview = s.EnemyRange(Foe);
            CollectionAssert.IsEmpty(preview.Moves);
            CollectionAssert.Contains(preview.Attacks, Ally);
            CollectionAssert.DoesNotContain(preview.Attacks, new Hex(3, 0));
            CollectionAssert.DoesNotContain(preview.Attacks, new Hex(3, 1));
            CollectionAssert.DoesNotContain(preview.Attacks, new Hex(3, 3));
        }

        [Test]
        public void AGuardShowsOnlyItsAlertUntilItOrAnEarlierGroupMemberDetectsAnAlly()
        {
            var far = new Placement("skeleton", 3, 2, stance: Stance.Guard, alert: 2, group: "g");
            var near = new Placement("skeleton", 3, 4, stance: Stance.Guard, alert: 1, group: "g");
            var s = Field(new[] { far, near });
            var waiting = s.EnemyRange(Foe);
            CollectionAssert.IsEmpty(waiting.Moves);
            CollectionAssert.IsEmpty(waiting.Attacks);
            CollectionAssert.AreEquivalent(s.Battle.Board.Cells.Where(h => Hex.Distance(h, Foe) <= 2), waiting.Alert);
            CollectionAssert.Contains(s.EnemyRange(new Hex(3, 4)).Attacks, Ally);
            var other = Field(new[] { near, far });
            var awake = other.EnemyRange(Foe);
            CollectionAssert.IsEmpty(awake.Alert);
            CollectionAssert.IsNotEmpty(awake.Moves);
            Assert.AreEqual(Stance.Guard, other.Battle.UnitAt(Foe).Stance);
        }

        [Test]
        public void AGuardsAlertLeavesOutHexesBehindAWall()
        {
            var map = Enumerable.Repeat(".......", 7).ToArray();
            map[3] = "...#...";
            var alert = Field(new[] { new Placement("skeleton", 3, 2, stance: Stance.Guard, alert: 2) }, map).EnemyRange(Foe).Alert;
            CollectionAssert.Contains(alert, new Hex(2, 2));
            CollectionAssert.DoesNotContain(alert, new Hex(3, 3), "the wall itself");
            CollectionAssert.DoesNotContain(alert, new Hex(3, 4), "behind the wall");
        }

        [Test]
        public void TheFirstTrapEndsMovementAndPreventsTheFollowUpAttack()
        {
            var map = Enumerable.Repeat("###.###", 7).ToArray();
            map[0] = "###.##.";
            var s = Field(new[] { new Placement("skeleton", 3, 2) }, map, new Placement("scout", 3, 4));
            s.Start();
            var scout = s.Battle.Allies.Single();
            var trap = new Hex(3, 3);
            CollectionAssert.Contains(s.EnemyRange(Foe).Attacks, scout.Pos);
            Assert.IsTrue(s.Battle.SetTrap(scout.Id, trap).Ok);
            var preview = s.EnemyRange(Foe);
            CollectionAssert.Contains(preview.Moves, trap);
            CollectionAssert.DoesNotContain(preview.Attacks, scout.Pos);
            Assert.AreEqual(1, s.Battle.Traps.Count);
        }
    }
}
