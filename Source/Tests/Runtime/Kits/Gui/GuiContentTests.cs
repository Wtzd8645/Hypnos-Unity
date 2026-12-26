using System;
using System.Collections;
using System.Threading;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiContentTests : GuiFixture
    {
        private ControlledLoader loader;

        [SetUp]
        public void PrepareLoader() => loader = new ControlledLoader();

        [Test]
        public void SingleInstanceSharesCreationAndUsesLastRemainingParametersAndOwner()
        {
            Prefab<MeterHud>("meter");
            StartGui(loader);
            MeterHud owner = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 0));
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<StatusHud>> first = Gui.OpenHudAsync<StatusHud, int>(Gui, 1);
            UniTask<GuiResult<StatusHud>> second = Gui.OpenHudAsync<StatusHud, int>(owner, 2);
            UniTask<GuiResult<StatusHud>> third = Gui.OpenHudAsync<StatusHud, int>(Gui, 3, cancellation.Token);
            cancellation.Cancel();
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult().Status);
            Assert.AreEqual(1, loader.Loads.Count);
            Assert.AreEqual("status", loader.Loads[0].Id);
            Assert.IsFalse(loader.Loads[0].Token.IsCancellationRequested);

            loader.Loads[0].Succeed(Prefab<StatusHud>());
            StatusHud hud = Success(first);
            Assert.AreSame(hud, Success(second));
            Assert.AreEqual(2, hud.Parameter);
            owner.CloseAsync().Forget();
            Assert.IsTrue(!hud || !hud.GetComponent<Canvas>().enabled);
        }

        [Test]
        public void LateSuccessAfterLastCancellationIsReleasedBeforeRetryLoads()
        {
            StartGui(loader);
            using CancellationTokenSource cancellation = new();
            UniTask<GuiResult<StatusHud>> opening = Gui.OpenHudAsync<StatusHud, int>(Gui, 1, cancellation.Token);
            cancellation.Cancel();
            Assert.IsTrue(opening.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, opening.GetAwaiter().GetResult().Status);
            Assert.IsTrue(loader.Loads[0].Token.IsCancellationRequested);
            UniTask<GuiResult<StatusHud>> retry = Gui.OpenHudAsync<StatusHud, int>(Gui, 2);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<StatusHud>());
            Assert.AreEqual(1, loader.Loads[0].Releases);
            Assert.IsEmpty(Instances<StatusHud>());
            loader.Loads[1].Succeed(Prefab<StatusHud>());
            Assert.AreEqual(2, Success(retry).Parameter);
        }

        [Test]
        public void FailureAndMismatchPreserveDiagnosticsAndExistingInterfaces()
        {
            Prefab<MeterHud>("meter");
            StartGui(loader);
            MeterHud meter = Success(Gui.OpenHudAsync<MeterHud, int>(Gui, 0));
            Assert.IsEmpty(loader.Loads);
            object reason = new object();
            UniTask<GuiResult<StatusHud>> request = Gui.OpenHudAsync<StatusHud, int>(Gui, 1);
            loader.Loads[0].Fail("offline", reason);
            GuiResult<StatusHud> failure = request.GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Failed, failure.Status);
            Assert.AreEqual(typeof(StatusHud), failure.Failure.InterfaceType);
            Assert.AreEqual("status", failure.Failure.ContentId);
            Assert.AreEqual(GuiFailureReason.ContentUnavailable, failure.Failure.Reason);
            Assert.AreEqual("offline", failure.Failure.Message);
            Assert.AreSame(reason, failure.Failure.LoaderReason);

            request = Gui.OpenHudAsync<StatusHud, int>(Gui, 2);
            loader.Loads[1].Succeed(Prefab<MeterHud>());
            failure = request.GetAwaiter().GetResult();
            Assert.AreEqual(GuiStatus.Failed, failure.Status);
            Assert.AreEqual(typeof(StatusHud), failure.Failure.InterfaceType);
            Assert.AreEqual("status", failure.Failure.ContentId);
            Assert.AreEqual(GuiFailureReason.ContentMismatch, failure.Failure.Reason);
            Assert.AreEqual(1, loader.Loads[1].Releases);
            Assert.IsTrue(meter.GetComponent<Canvas>().enabled);
        }

        [Test]
        public void LoaderExceptionReachesEveryCallerAndAllowsRetry()
        {
            StartGui(loader);
            UniTask<GuiResult<MeterHud>> first = Gui.OpenHudAsync<MeterHud, int>(Gui, 1);
            UniTask<GuiResult<MeterHud>> second = Gui.OpenHudAsync<MeterHud, int>(Gui, 2);
            Exception fault = new InvalidOperationException();
            loader.Loads[0].Throw(fault);
            Assert.AreSame(fault, Assert.Throws<InvalidOperationException>(() => first.GetAwaiter().GetResult()));
            Assert.AreSame(fault, Assert.Throws<InvalidOperationException>(() => second.GetAwaiter().GetResult()));
            UniTask<GuiResult<MeterHud>> retry = Gui.OpenHudAsync<MeterHud, int>(Gui, 3);
            loader.Loads[1].Cancel();
            Assert.AreEqual(GuiStatus.Canceled, retry.GetAwaiter().GetResult().Status);
            retry = Gui.OpenHudAsync<MeterHud, int>(Gui, 4);
            loader.Loads[2].Succeed(Prefab<MeterHud>());
            Assert.IsNotNull(Success(retry));
        }

        [UnityTest]
        public IEnumerator ReleaseUnusedKeepsSharedContentUntilLastInstanceIsDestroyed()
        {
            StartGui(loader);
            UniTask<GuiResult<MeterHud>> first = Gui.OpenHudAsync<MeterHud, int>(Gui, 1);
            UniTask<GuiResult<MeterHud>> second = Gui.OpenHudAsync<MeterHud, int>(Gui, 2);
            Assert.AreEqual(1, loader.Loads.Count);
            loader.Loads[0].Succeed(Prefab<MeterHud>());
            MeterHud a = Success(first);
            MeterHud b = Success(second);
            Assert.AreNotSame(a, b);
            UniTask close = a.CloseAsync();
            UniTask duplicate = a.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Assert.IsTrue(duplicate.Status.IsCompleted());
            Assert.IsTrue(a == null);
            Assert.IsTrue(a.CloseAsync().Status.IsCompleted());
            Gui.ReleaseUnusedContent();
            Assert.AreEqual(0, loader.Loads[0].Releases);
            Assert.IsTrue(b.GetComponent<Canvas>().enabled);
            close = b.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            Gui.ReleaseUnusedContent();
            Gui.ReleaseUnusedContent();
            Gui.Dispose();
            Assert.AreEqual(1, loader.Loads[0].Releases);
        }
    }

    [GuiContent("meter", AllowsMultiple = true, IsVisibleWithScreen = true)]
    public sealed class MeterHud : HudBase<int> { }
}
