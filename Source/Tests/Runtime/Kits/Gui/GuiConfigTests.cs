using System;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiConfigTests : GuiFixture
    {
        private sealed class Receiver : ILogReceiver
        {
            public uint category;

            public void Receive(LogEntry entry)
            {
                category = entry.Category;
            }
        }

        [TestCase(null, 1u)]
        [TestCase(8u, 8u)]
        public void TransitionErrorsUseTheConfiguredCategoryOrHypnosWhenOmitted(uint? category, uint expected)
        {
            HudStatus template = Prefab<HudStatus>();
            template.gameObject.AddComponent<ControlledTransition>().enabled = false;
            Config.DirectReferences = new[] { new GuiContentReference { id = "status", prefab = template } };
            using GuiManager manager = category.HasValue
                ? new GuiManager(Config, Events, logCategory: category.Value)
                : new GuiManager(Config, Events);

            Receiver receiver = new Receiver();
            Logging.AttachReceiver(receiver);
            try
            {
                Success(manager.OpenHudAsync<HudStatus, int>(manager, 1));
                Assert.AreEqual(expected, receiver.category);
            }
            finally
            {
                Logging.DetachReceiver(receiver);
            }
        }

        [TestCase(0u)]
        [TestCase(3u)]
        public void ALogCategoryWithoutExactlyOneBitIsRejected(uint category)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
            {
                using GuiManager manager = new GuiManager(Config, Events, logCategory: category);
            });
        }

        [Test]
        public void InvalidConfigurationLeavesNoRoot()
        {
            int count = Instances<Canvas>().Length;
            Assert.Throws<ArgumentNullException>(() => new GuiManager(null, Events));
            Assert.Throws<ArgumentNullException>(() => new GuiManager(Config, null));

            GuiContentReference entry = new GuiContentReference { id = "item" };
            Config.DirectReferences = new[] { entry };
            Assert.Throws<ArgumentException>(() => new GuiManager(Config, Events));
            entry.prefab = Prefab<HudStatus>();
            entry.id = " ";
            Assert.Throws<ArgumentException>(() => new GuiManager(Config, Events));
            entry.id = "item";
            Config.DirectReferences = new[] { entry, entry };
            Assert.Throws<ArgumentException>(() => new GuiManager(Config, Events));
            Assert.AreEqual(count, Instances<Canvas>().Length);
        }

        [Test]
        public void DirectContentIsAvailableImmediatelyAndInvalidRequestsLeaveItUnchanged()
        {
            Prefab<HudStatus>("status");
            StartGui();
            HudStatus hud = Success(Gui.OpenHudAsync<HudStatus, int>(Gui, 5));
            Assert.Throws<ArgumentException>(() => Gui.OpenHudAsync<HudUndeclared, int>(Gui, 0));
            Assert.Throws<ArgumentNullException>(() => Gui.OpenHudAsync<HudStatus, int>(null, 9));
            Assert.AreEqual(5, hud.Parameter);
            Assert.IsTrue(hud.GetComponent<Canvas>().enabled);
            Assert.IsFalse(Gui.IsBlocking);
            Gui.Dispose();
            Gui.Dispose();
            Assert.Throws<ObjectDisposedException>(() => Gui.OpenHudAsync<HudStatus, int>(Gui, 7));
            Assert.Throws<ObjectDisposedException>(() => hud.CloseAsync());
        }

        [Test]
        public void UnlistedContentWithoutALoaderFailsWithItsTypeAndIdentifier()
        {
            Prefab<HudStatus>("status");
            StartGui();
            UniTask<GuiResult<HudMeter>> opening = Gui.OpenHudAsync<HudMeter, int>(Gui, 1);
            Assert.IsTrue(opening.Status.IsCompleted());
            GuiResult<HudMeter> result = opening.GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Failed, result.Status);
            Assert.AreEqual(GuiFailureReason.ContentUnavailable, result.Failure.Reason);
            Assert.AreEqual(typeof(HudMeter), result.Failure.InterfaceType);
            Assert.AreEqual("meter", result.Failure.ContentId);
        }
    }

    [GuiContent("status")]
    public sealed class HudStatus : HudBase<int>
    {
        public int Parameter { get; private set; }

        protected override void OnParameters(int parameter) => Parameter = parameter;
    }

    public sealed class HudUndeclared : HudBase<int> { }
}
