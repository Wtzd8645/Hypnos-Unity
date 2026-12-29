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

            public bool IsEnabled(LogLevel level, uint category) => true;

            public void Receive(LogEntry entry)
            {
                category = entry.Category;
            }
        }

        [TestCase(null, 1u)]
        [TestCase(8u, 8u)]
        public void TransitionErrorsUseTheConfiguredCategoryOrHypnosWhenOmitted(uint? category, uint expected)
        {
            StatusHud template = Prefab<StatusHud>();
            template.gameObject.AddComponent<ControlledTransition>().enabled = false;
            Config.DirectReferences = new[] { new GuiContentReference { id = "status", prefab = template } };
            using GuiManager manager = category.HasValue
                ? new GuiManager(Config, Events, logCategory: category.Value)
                : new GuiManager(Config, Events);

            Receiver receiver = new Receiver();
            Logging.AttachReceiver(receiver);
            try
            {
                Success(manager.OpenHudAsync<StatusHud, int>(manager, 1));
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
            entry.prefab = Prefab<StatusHud>();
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
            Prefab<StatusHud>("status");
            StartGui();
            StatusHud hud = Success(Gui.OpenHudAsync<StatusHud, int>(Gui, 5));
            Assert.Throws<ArgumentException>(() => Gui.OpenHudAsync<UndeclaredHud, int>(Gui, 0));
            Assert.Throws<ArgumentNullException>(() => Gui.OpenHudAsync<StatusHud, int>(null, 9));
            Assert.AreEqual(5, hud.Parameter);
            Assert.IsTrue(hud.GetComponent<Canvas>().enabled);
            Assert.IsFalse(Gui.IsBlocking);
            Gui.Dispose();
            Gui.Dispose();
            Assert.Throws<ObjectDisposedException>(() => Gui.OpenHudAsync<StatusHud, int>(Gui, 7));
            Assert.Throws<ObjectDisposedException>(() => hud.CloseAsync());
        }

        [Test]
        public void UnlistedContentWithoutALoaderFailsWithItsTypeAndIdentifier()
        {
            Prefab<StatusHud>("status");
            StartGui();
            UniTask<GuiResult<MeterHud>> opening = Gui.OpenHudAsync<MeterHud, int>(Gui, 1);
            Assert.IsTrue(opening.Status.IsCompleted());
            GuiResult<MeterHud> result = opening.GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Failed, result.Status);
            Assert.AreEqual(GuiFailureReason.ContentUnavailable, result.Failure.Reason);
            Assert.AreEqual(typeof(MeterHud), result.Failure.InterfaceType);
            Assert.AreEqual("meter", result.Failure.ContentId);
        }
    }

    [GuiContent("status")]
    public sealed class StatusHud : HudBase<int>
    {
        public int Parameter { get; private set; }

        protected override void OnParameters(int parameter) => Parameter = parameter;
    }

    public sealed class UndeclaredHud : HudBase<int> { }
}
