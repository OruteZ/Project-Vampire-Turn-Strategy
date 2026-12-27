using System.Reflection;
using NUnit.Framework;
using UnityEngine.UIElements;
using VampireSpawn.Game.Screens;

namespace VampireSpawn.Tests
{
    // docs/art/ui-style.md 12-1: a screen is built anew on every change, and only what came, went or changed may move.
    public class MotionTests
    {
        // One build with one thing in it; how far its movement is, 1 when it stands still.
        static float Build(Motion m, object value, bool change)
        {
            var at = 1f;
            m.Next();
            if (change) m.Change(new VisualElement(), "it", value, (_, k) => at = k, 1f);
            else m.In(new VisualElement(), "it", (_, k) => at = k, 1f, 0f, value);
            m.End(new VisualElement());
            return at;
        }

        [Test]
        public void WhatCameInGoesOnOverRebuildsAndStartsAgainOnlyWithAnotherValueOrAfterItWasGone()
        {
            var m = new Motion();
            Assert.AreEqual(0f, Build(m, "a", false), 0.001f);
            Motion.Pass(0.4f);
            Assert.AreEqual(0.4f, Build(m, "a", false), 0.001f);
            Motion.Pass(1f);
            Assert.AreEqual(1f, Build(m, "a", false));
            Assert.AreEqual(0f, Build(m, "b", false), 0.001f);
            Motion.Pass(2f);
            m.Next();
            m.End(new VisualElement());
            Assert.AreEqual(0f, Build(m, "b", false), 0.001f);
        }

        [Test]
        public void AChangeStandsStillAtFirstSightAndAfterForgetting()
        {
            var m = new Motion();
            Assert.AreEqual(1f, Build(m, 3, true));
            Assert.AreEqual(1f, Build(m, 3, true));
            Assert.AreEqual(0f, Build(m, 2, true), 0.001f);
            m.Forget();
            Assert.AreEqual(1f, Build(m, 1, true));
        }

        [Test]
        public void APoseBetweenTwoValuesKnowsTheOneBefore()
        {
            var m = new Motion();
            var before = 0;
            void Show(int value)
            {
                m.Next();
                m.From(new VisualElement(), "hp", value, 1f, (int was, float _) => before = was);
                m.End(new VisualElement());
            }
            Show(5);
            Show(3);
            Assert.AreEqual(5, before);
            before = 0;
            Show(3);
            Assert.AreEqual(5, before);
        }

        // A rule card and the veil behind a window go away by a click on themselves, and the screen is built anew inside that click.
        [Test]
        public void WhatAnEventOnItselfTakesAwayMovesOutAndIsGone()
        {
            var host = new UnityEngine.GameObject("Motion test", typeof(UIDocument));
            var settings = UnityEngine.ScriptableObject.CreateInstance<PanelSettings>();
            try
            {
                var doc = host.GetComponent<UIDocument>();
                doc.panelSettings = settings;
                var root = doc.rootVisualElement;
                var m = new Motion();
                VisualElement Show(bool card)
                {
                    m.Next();
                    root.Clear();
                    var layer = new VisualElement();
                    root.Add(layer);
                    var e = new VisualElement();
                    if (card)
                    {
                        layer.Add(e);
                        m.Out(e, "card", Fx.Fade);
                    }
                    m.End(layer);
                    return e;
                }
                var leaving = Show(true);
                leaving.RegisterCallback<ChangeEvent<bool>>(_ => Show(false));
                using (var e = ChangeEvent<bool>.GetPooled(false, true))
                {
                    e.target = leaving;
                    leaving.SendEvent(e);
                }
                var panel = leaving.panel;
                Assert.IsNotNull(panel, "on its way out");
                Motion.Pass(1f);
                const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var scheduler = panel.GetType().GetProperty("scheduler", any).GetValue(panel);
                scheduler.GetType().GetMethod("UpdateScheduledEvents", any).Invoke(scheduler, null);
                Assert.IsNull(leaving.parent, "gone");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }
    }
}
