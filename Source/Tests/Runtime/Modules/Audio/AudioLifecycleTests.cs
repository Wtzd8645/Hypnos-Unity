using System;
using System.Collections;
using System.Linq;
using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioLifecycleTests : AudioTestFixture
    {
        private static bool ContainsFailure(Exception error, Exception expected)
        {
            if (error == expected)
            {
                return true;
            }
            if (error is AggregateException aggregate)
            {
                return aggregate.InnerExceptions.Any(inner => ContainsFailure(inner, expected));
            }
            return error.InnerException != null && ContainsFailure(error.InnerException, expected);
        }

        [Test]
        public void InvalidConfigurationCreatesNoSceneObjects()
        {
            GameObject[] before = SceneObjects<GameObject>();
            void Reject(AudioConfig invalid)
            {
                Assert.Catch(() =>
                {
                    using AudioManager unexpected = new AudioManager(invalid);
                });
                Assert.That(SceneObjects<GameObject>(), Is.EquivalentTo(before));
            }

            Reject(null);
            SetCategories(config, new AudioCategory { name = " " });
            Reject(config);
            SetCategories(config, new AudioCategory { name = "X" }, new AudioCategory { name = "X" });
            Reject(config);
        }

        [Test]
        public void UpdateNotificationsRejectNestedUpdateAndDisposeButAllowOtherOperations()
        {
            Playback other = manager.Play(cue, 2);
            Playback ended = manager.Play(cue, onEnded: () =>
            {
                Assert.Catch(() => manager.Update(2));
                Assert.Catch(manager.Dispose);
                manager.SetCategoryVolume("Fx", 0.5f);
            });
            ended.Stop();
            manager.Update(1);
            Assert.That(Source(clip).volume, Is.GreaterThan(0).And.LessThan(0.5f));
            manager.Update(1);
            Assert.That(Source(clip).volume, Is.EqualTo(0.5f));
            Assert.That(other.HasEnded, Is.False);
        }

        [Test]
        public void DisposalRevokesTheManagerButEndedPlaybacksStaySafe()
        {
            Playback playback = manager.PlayMusic(cue, 0);
            manager.Dispose();
            Assert.That(playback.HasEnded, Is.True);
            Assert.Catch(() => manager.Play(cue));
            Assert.Catch(() => manager.PlayMusic(cue, 0));
            Assert.Catch(() => manager.SetCategoryPaused("Fx", false));
            Assert.Catch(() => manager.SetCategoryVolume("Fx", 1));
            Assert.Catch(() => manager.Update(0));
            playback.Stop(-1);
            playback.Pause();
            playback.Resume();
            manager.Dispose();
        }

        [UnityTest]
        public IEnumerator DisposalFinishesAllStatesAndCleansUpDespiteCallbackFailure()
        {
            int[] calls = new int[4];
            Exception failure = new Exception();
            Playback active = manager.Play(cue, onEnded: () =>
            {
                calls[0]++;
                manager.Dispose();
                Assert.Catch(() => manager.Play(cue));
                Assert.Catch(() => manager.Update(0));
                throw failure;
            });
            Transform root = Source(clip).transform.root;
            Playback paused = manager.Play(cue, onEnded: () => calls[1]++);
            Playback fading = manager.Play(cue, onEnded: () => calls[2]++);
            Playback stopped = manager.Play(cue, onEnded: () => calls[3]++);
            paused.Pause();
            fading.Stop(2);
            stopped.Stop();

            Assert.That(ContainsFailure(Assert.Catch(manager.Dispose), failure), Is.True);
            Assert.That(active.HasEnded && paused.HasEnded && fading.HasEnded && stopped.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(new[] { 1, 1, 1, 1 }));
            manager.Dispose();
            Assert.That(calls.Sum(), Is.EqualTo(4));
            yield return null;
            Assert.That(root == null, Is.True);
        }

        [UnityTest]
        public IEnumerator DisposalStillNotifiesAfterUnityDestroysTheRoot()
        {
            int calls = 0;
            Playback playback = manager.Play(cue, onEnded: () => calls++);
            UnityEngine.Object.Destroy(Source(clip).transform.root.gameObject);
            yield return null;
            manager.Dispose();
            Assert.That(playback.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EveryFailureAndNotificationSurvivesThrowingCallbacks(bool isDisposing)
        {
            Exception first = new Exception();
            Exception second = new Exception();
            int calls = 0;
            Playback music = manager.PlayMusic(cue, 0, () => throw first);
            manager.PlayMusic(cue, 0, () => throw second);
            manager.Play(cue, onEnded: () => calls++).Stop();
            music.Stop();
            Exception error = isDisposing ? Assert.Catch(manager.Dispose) : Assert.Catch(() => manager.Update(0));
            Assert.That(ContainsFailure(error, first), Is.True);
            Assert.That(ContainsFailure(error, second), Is.True);
            Assert.That(calls, Is.EqualTo(1));
            manager.Dispose();
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void UpdateRethrowsTheSingleOriginalFailureAfterAllNotifications()
        {
            int calls = 0;
            Exception failure = new Exception();
            manager.Play(cue, onEnded: () => throw failure).Stop();
            manager.Play(cue, onEnded: () => calls++).Stop();
            Assert.That(Assert.Catch(() => manager.Update(0)), Is.SameAs(failure));
            Assert.That(calls, Is.EqualTo(1));
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
        }
    }
}
