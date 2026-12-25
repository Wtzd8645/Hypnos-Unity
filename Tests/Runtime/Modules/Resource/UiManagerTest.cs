using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Resource;
using Blanketmen.Hypnos.UI;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [Category("Behavior")]
    [PrebuildSetup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
    [PostBuildCleanup("Blanketmen.Hypnos.Tests.Editor.Resource.PlayModeContent")]
    public class UiManagerTest : LoadingTestBase
    {
        [BindingResource("Protected/item.prefab", 0)]
        private abstract class ProtectedUi : UiBase { }

        [BindingResource("UI/Missing.prefab", 0)]
        private abstract class MissingUi : UiBase { }

        [BindingResource(First, 0)]
        private abstract class InvalidUi : UiBase { }

        private UiManager manager;
        private bool? hadBundlesAtDestruction;
        private AssetBundle[] baseline;

        private bool HasBundles => AssetBundle.GetAllLoadedAssetBundles().Except(baseline).Any();

        private IEnumerator WithManager(Func<UniTask> test) => Run(async () =>
        {
            baseline = AssetBundle.GetAllLoadedAssetBundles().ToArray();
            GameObject host = new GameObject("UI");
            try
            {
                manager = host.AddComponent<UiManager>();
                manager.SetResourceModule(module);
                hadBundlesAtDestruction = null;
                TestPanel.destroying = () => hadBundlesAtDestruction = HasBundles;
                await test();
            }
            finally
            {
                TestPanel.initializing = null;
                TestPanel.destroying = null;
                UnityEngine.Object.Destroy(host);
                await UniTask.WaitUntil(() => host == null);
            }
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ModuleShutdownReportsCancellationAsInformationAndReturnsNull() => WithManager(async () =>
        {
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            Assert.IsEmpty(results);
            LogAssert.Expect(LogType.Log, new Regex(@"TestPanel.*UI/Panel\.prefab.*Canceled"));
            await module.EndAsync();
            Assert.IsNull(results.Single());
            Assert.IsFalse(HasBundles);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator DestroyAllDuringBundleLoadingReleasesTheCanceledContent() => WithManager(async () =>
        {
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            string next = Save(RawManifest(1));
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            Assert.IsEmpty(results);
            ActivationResult blocked = await module.ActivateAsync(next);
            CollectionAssert.Contains(blocked.HeldAssetIds, "UI/Panel.prefab");
            manager.DestroyAllUis();
            await UniTask.WaitUntil(() => results.Count > 0);
            ActivationResult activation;
            do
            {
                await UniTask.Yield();
                activation = await module.ActivateAsync(next);
            } while (activation.Failure == ResourceFailure.ContentHeld);
            Assert.IsTrue(activation.IsSuccess);
            Assert.IsNull(results.Single());
            Assert.AreEqual(0, manager.transform.childCount);
            Assert.IsFalse(HasBundles);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator DestroyAllRetainsClosedContentThroughDestructionAndClearsTheIdleList() => WithManager(async () =>
        {
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            await UniTask.WaitUntil(() => results.Count > 0);
            UiBase retired = results.Single();
            retired.OnClose();
            manager.AddClosedUi(retired);
            manager.DestroyAllUis();
            Assert.IsTrue(retired != null && HasBundles);
            await UniTask.WaitUntil(() => retired == null && !HasBundles);
            Assert.IsTrue(hadBundlesAtDestruction);
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            await UniTask.WaitUntil(() => results.Count >= 2);
            Assert.IsTrue(results[1] != null);
            Assert.AreSame(results[1], manager.GetUi(typeof(TestPanel)));
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator MissingModuleContentOrUiComponentLogsTheCauseAndReturnsNull() => WithManager(async () =>
        {
            List<UiBase> results = new List<UiBase>();
            manager.SetResourceModule(null);
            LogAssert.Expect(LogType.Error, new Regex("TestPanel.*UI/Panel\\.prefab.*unavailable"));
            manager.CreateUiAsync(typeof(TestPanel), null, results.Add);
            manager.SetResourceModule(module);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            LogAssert.Expect(LogType.Error, new Regex("MissingUi.*UI/Missing\\.prefab.*ContentNotFound"));
            manager.CreateUiAsync(typeof(MissingUi), null, results.Add);
            LogAssert.Expect(LogType.Error, new Regex("InvalidUi.*First/item\\.prefab.*UiBase"));
            manager.CreateUiAsync(typeof(InvalidUi), null, results.Add);
            await UniTask.WaitUntil(() => results.Count >= 3);
            CollectionAssert.AreEqual(new UiBase[] { null, null, null }, results);
            Assert.IsFalse(HasBundles);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator IdleTimeoutReleasesTheClosedPanelOnlyAfterDestruction() => WithManager(async () =>
        {
            JsonUtility.FromJsonOverwrite("{\"closedUiSurvivalTime\":0}", manager);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            await UniTask.WaitUntil(() => results.Count > 0);
            UiBase panel = results.Single();
            Assert.IsTrue(HasBundles);
            panel.OnClose();
            manager.AddClosedUi(panel);

            await UniTask.WaitUntil(() => panel == null);
            await UniTask.WaitUntil(() => !HasBundles);
            Assert.IsTrue(hadBundlesAtDestruction);
            Assert.IsNull(manager.GetUi(typeof(TestPanel)));
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ClearingDuringCallbackDoesNotDeliverRetiredUiOrLoseReplacement() => WithManager(async () =>
        {
            List<UiBase> first = new List<UiBase>();
            List<UiBase> waiting = new List<UiBase>();
            List<UiBase> replacement = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, ui =>
            {
                first.Add(ui);
                manager.AddClosedUi(ui);
                manager.DestroyAllUis();
                manager.CreateUiAsync(typeof(TestPanel), manager.transform, replacement.Add);
            });
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, waiting.Add);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            await UniTask.WaitUntil(() => waiting.Count > 0 && replacement.Count > 0);
            Assert.IsNotNull(first.Single());
            Assert.IsNull(waiting.Single());
            Assert.AreSame(replacement.Single(), manager.GetUi(typeof(TestPanel)));
            await UniTask.WaitUntil(() => first[0] == null);
            Assert.IsTrue(replacement[0] != null);
            Assert.IsTrue(HasBundles);
            manager.DestroyAllUis();
            await UniTask.WaitUntil(() => !HasBundles);
            Assert.IsTrue(replacement[0] == null);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator DestroyAllFromInitializationCannotPublishTheCanceledPanel() => WithManager(async () =>
        {
            List<UiBase> canceled = new List<UiBase>();
            TestPanel panel = null;
            TestPanel.initializing = instance =>
            {
                panel = instance;
                manager.DestroyAllUis();
            };
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, canceled.Add);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            await UniTask.WaitUntil(() => panel != null || canceled.Count != 0);
            CollectionAssert.AreEqual(new UiBase[] { null }, canceled);
            Assert.IsNull(manager.GetUi(typeof(TestPanel)));
            await UniTask.WaitUntil(() => panel == null && !HasBundles);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ExternalDestructionReleasesContentAndAllowsRecreation() => WithManager(async () =>
        {
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            await UniTask.WaitUntil(() => results.Count > 0);
            UiBase panel = results.Single();
            Assert.IsTrue(HasBundles);
            UnityEngine.Object.Destroy(panel.gameObject);
            Assert.IsTrue(HasBundles);
            await UniTask.WaitUntil(() => panel == null);
            await UniTask.WaitUntil(() => !HasBundles);
            Assert.IsTrue(hadBundlesAtDestruction);
            Assert.IsNull(manager.GetUi(typeof(TestPanel)));
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            await UniTask.WaitUntil(() => results.Count >= 2);
            Assert.IsTrue(results[1] != null);
            Assert.AreNotSame(panel, results[1]);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator FailedInitializationReturnsNullToAllAndReleasesAfterDestruction() => WithManager(async () =>
        {
            List<UiBase> results = new List<UiBase>();
            TestPanel panel = null;
            TestPanel.initializing = instance =>
            {
                panel = instance;
                throw new InvalidOperationException("Panel failed");
            };
            LogAssert.Expect(LogType.Error, new Regex("TestPanel.*UI/Panel\\.prefab.*Panel failed"));
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            await UniTask.WaitUntil(() => results.Count >= 2);
            CollectionAssert.AreEqual(new UiBase[] { null, null }, results);
            Assert.IsNotNull(panel);
            Assert.IsNull(manager.GetUi(typeof(TestPanel)));
            await UniTask.WaitUntil(() => panel == null && !HasBundles);
            Assert.IsTrue(hadBundlesAtDestruction);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator DestroyingTheManagerCompletesWaitersEvenBeforeStartup() => WithManager(async () =>
        {
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), null, results.Add);
            manager.CreateUiAsync(typeof(TestPanel), null, results.Add);
            UnityEngine.Object.Destroy(manager);
            await UniTask.WaitUntil(() => manager == null);
            CollectionAssert.AreEqual(new UiBase[] { null, null }, results);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            await module.EndAsync();
            Assert.AreEqual(2, results.Count);
            Assert.IsFalse(HasBundles);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator DestroyAllCancelsEveryWaiterAndAllowsImmediateReplacement() => WithManager(async () =>
        {
            List<UiBase> canceled = new List<UiBase>();
            List<UiBase> replacement = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, ui =>
            {
                canceled.Add(ui);
                manager.CreateUiAsync(typeof(TestPanel), manager.transform, replacement.Add);
            });
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, canceled.Add);
            manager.DestroyAllUis();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, replacement.Add);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            await UniTask.WaitUntil(() => replacement.Count >= 2);
            CollectionAssert.AreEqual(new UiBase[] { null, null }, canceled);
            Assert.IsTrue(replacement[0] != null);
            CollectionAssert.AreEqual(new[] { replacement[0], replacement[0] }, replacement);
            Assert.AreEqual(1, manager.transform.childCount);
            Assert.AreSame(replacement[0], manager.GetUi(typeof(TestPanel)));
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator ConcurrentAndNestedRequestsShareOneInstance() => WithManager(async () =>
        {
            List<UiBase> results = new List<UiBase>();
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, ui =>
            {
                results.Add(ui);
                manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            });
            manager.CreateUiAsync(typeof(TestPanel), manager.transform, results.Add);
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            await UniTask.WaitUntil(() => results.Count >= 3);
            Assert.IsInstanceOf<TestPanel>(results[0]);
            CollectionAssert.AreEqual(new[] { results[0], results[0], results[0] }, results);
            Assert.AreEqual(1, manager.transform.childCount);
            Assert.IsTrue(HasBundles);
        });

        [UnityTest, Timeout(15000)]
        public IEnumerator LoadExceptionLogsTheCauseAndReturnsNull() => WithManager(async () =>
        {
            Assert.IsTrue((await module.StartAsync()).IsSuccess);
            List<UiBase> results = new List<UiBase>();
            LogAssert.Expect(LogType.Error, new Regex("ProtectedUi.*Protected/item\\.prefab.*header"));
            manager.CreateUiAsync(typeof(ProtectedUi), null, results.Add);
            await UniTask.WaitUntil(() => results.Count > 0);
            CollectionAssert.AreEqual(new UiBase[] { null }, results);
            Assert.IsFalse(HasBundles);
        });
    }
}
