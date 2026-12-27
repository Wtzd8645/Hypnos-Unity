using System.Collections;
using System.IO;
using System.Linq;
using Blanketmen.Hypnos.Editor.Build;
using Blanketmen.Hypnos.Resource;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Editor.Resource
{
    [Category("Behavior")]
    public sealed class PlayerAssetTests : ContentBuildFixture
    {
        private const string Mixer = @"%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!241 &24100000
AudioMixerController:
  m_ObjectHideFlags: 0
  m_Name: Test
  m_MasterGroup: {fileID: 24300001}
  m_Snapshots:
  - {fileID: 24500001}
  m_StartSnapshot: {fileID: 24500001}
  m_TargetSnapshot: {fileID: 24500001}
  m_AudioMixerGroupViews:
  - guids:
    - 11111111111111111111111111111111
    name: View
  m_CurrentViewIndex: 0
--- !u!243 &24300001
AudioMixerGroupController:
  m_ObjectHideFlags: 0
  m_Name: Master
  m_AudioMixer: {fileID: 24100000}
  m_GroupID: 11111111111111111111111111111111
  m_Volume: 22222222222222222222222222222222
  m_Pitch: 33333333333333333333333333333333
  m_Effects:
  - {fileID: 24400001}
--- !u!244 &24400001
AudioMixerEffectController:
  m_ObjectHideFlags: 3
  m_EffectID: 44444444444444444444444444444444
  m_EffectName: Attenuation
  m_MixLevel: 55555555555555555555555555555555
--- !u!245 &24500001
AudioMixerSnapshotController:
  m_ObjectHideFlags: 0
  m_Name: Snapshot
  m_AudioMixer: {fileID: 24100000}
  m_SnapshotID: 66666666666666666666666666666666
  m_FloatValues: {}
  m_TransitionOverrides: {}
";

        private static async UniTask CheckLoads(ResourceManager manager, string group)
        {
            try
            {
                Assert.IsTrue((await manager.StartAsync()).IsSuccess);
                ResourceResult<IAssetHandle<RuntimeAnimatorController>> controller =
                    await manager.LoadAssetAsync<RuntimeAnimatorController>(group + "/Motion.controller");
                Assert.IsTrue(controller.IsSuccess, controller.Failure.ToString());
                Assert.IsTrue(controller.Value.Asset != null);
                controller.Value.Release();
                ResourceResult<IAssetHandle<AudioMixer>> mixer = await manager.LoadAssetAsync<AudioMixer>(group + "/Sound.mixer");
                Assert.IsTrue(mixer.IsSuccess, mixer.Failure.ToString());
                CollectionAssert.IsNotEmpty(mixer.Value.Asset.FindMatchingGroups("Master"));
                mixer.Value.Release();
                Assert.AreEqual(ResourceFailureReason.ContentNotFound,
                    (await manager.LoadAssetAsync<Object>(group + "/Editor.asset")).Failure);
            }
            finally
            {
                await manager.EndAsync();
            }
        }

        [UnityTest]
        public IEnumerator PlayerControllersAndMixersLoadInBothModesWhileEditorSettingsAreExcluded() => UniTask.ToCoroutine(async () =>
        {
            string name = profileName;
            AssetGroupConfig group = Group(name);
            group.IsBuiltIn = true;
            EditorUtility.SetDirty(group);
            AssetDatabase.SaveAssetIfDirty(group);
            string folder = root + "/" + name + "/";
            AnimatorController.CreateAnimatorControllerAtPath(folder + "Motion.controller");
            Write(name + "/Sound.mixer", Mixer);
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<Blanketmen.Hypnos.Editor.HypnosEditorConfig>(),
                folder + "Editor.asset");
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<AudioMixer>(folder + "Sound.mixer"));

            ContentBuilder builder = new ContentBuilder(releases);
            ContentPlan plan = builder.Check(config, target);
            CollectionAssert.AreEquivalent(new[] { folder + "Editor.asset" }, plan.Warnings.Select(issue => issue.Location));
            CollectionAssert.AreEquivalent(new[] { name + "/Motion.controller", name + "/Sound.mixer" },
                plan.Assets.Select(asset => asset.AssetId));

            ContentBuildResult build = builder.Build(config, profileName, target);
            Assert.IsTrue(build.IsSuccess, string.Join("\n", build.Errors));
            string installer = Path.Combine(releases, "installer");
            Assert.IsTrue(builder.TryPrepareInstaller(profileName, target, installer, out string error), error);
            string storage = Path.Combine(releases, "storage");
            FileInstallerContent files = new FileInstallerContent(Path.Combine(installer, InstallerLayout.DirectoryName));
            await CheckLoads(new ResourceManager(new ResourceConfig(storage), new ContentStorage(storage, files)), name);
            await CheckLoads(new ResourceManager(new ResourceConfig(storage, editorContent: EditorContent.Direct)), name);
        });
    }
}
