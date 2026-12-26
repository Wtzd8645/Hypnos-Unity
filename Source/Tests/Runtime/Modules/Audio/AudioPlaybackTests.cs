using System;
using System.Collections;
using System.Linq;
using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioPlaybackTests : AudioTestFixture
    {
        private static readonly string[] Faults =
        {
            "null cue", "destroyed cue", "empty", "null clip", "destroyed clip", "category",
            "null target", "destroyed target", "position", "infinite", "negative", "NaN"
        };

        [Test]
        public void PlayImmediatelyStartsANewTwoDimensionalPlayback()
        {
            Playback first = manager.Play(cue);
            Assert.That(first.HasEnded, Is.False);
            AudioSource source = Source(clip);
            Assert.That(source.isPlaying, Is.True);
            Assert.That(source.spatialBlend, Is.Zero);
            Playback second = manager.Play(cue);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(first.HasEnded || second.HasEnded, Is.False);
            Assert.That(SceneObjects<AudioSource>().Count(s => s.clip == clip && s.isPlaying), Is.EqualTo(2));
        }

        [Test]
        public void FixedAndFollowingSourcesUseWorldSpaceAndOnlyTheFollowerMoves()
        {
            Transform target = Own(new GameObject()).transform;
            target.position = Vector3.one;
            AudioClip other = Clip(30);
            manager.Play(cue, target.position);
            manager.Play(Cue(other), target);
            Assert.That(Source(clip).spatialBlend, Is.EqualTo(1));
            Assert.That(Source(other).spatialBlend, Is.EqualTo(1));
            Assert.That(Source(other).transform.position, Is.EqualTo(Vector3.one));
            target.position = Vector3.left;
            manager.Update(0);
            Assert.That(Source(other).transform.position, Is.EqualTo(target.position));
            Assert.That(Source(clip).transform.position, Is.EqualTo(Vector3.one));
        }

        [UnityTest]
        public IEnumerator UnloadingTheSceneWherePlaybackStartedDoesNotEndIt()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene temporary = SceneManager.CreateScene(Guid.NewGuid().ToString());
            try
            {
                SceneManager.SetActiveScene(temporary);
                manager.Dispose();
                manager = new AudioManager(config);
                Playback playback = manager.Play(cue);
                SceneManager.SetActiveScene(previous);
                yield return SceneManager.UnloadSceneAsync(temporary);
                manager.Update(0);
                Assert.That(playback.HasEnded, Is.False);
                Assert.That(Source(clip).isPlaying, Is.True);
            }
            finally
            {
                if (temporary.isLoaded)
                {
                    SceneManager.SetActiveScene(previous);
                    SceneManager.UnloadSceneAsync(temporary);
                }
            }
        }

        [UnityTest]
        public IEnumerator OneShotEndsOnceWhileALoopKeepsPlayingBeyondItsLength()
        {
            AudioClip shortClip = Clip(0.2f);
            AudioClip repeated = Clip(0.2f);
            AudioCue loop = Cue(repeated);
            EditCue(loop, data => data.isLooping = true);
            int calls = 0;
            Playback once = manager.Play(Cue(shortClip), onEnded: () => calls++);
            Playback repeating = manager.Play(loop);
            Assert.That(Source(shortClip).isPlaying, Is.True);
            yield return new WaitForSecondsRealtime(0.55f);
            manager.Update(0);
            Assert.That(once.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(1));
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(repeating.HasEnded, Is.False);
            Assert.That(Source(repeated).isPlaying, Is.True);
        }

        [Test]
        public void UnityStoppingASourceEndsPlaybackOnTheNextUpdate()
        {
            int calls = 0;
            Playback playback = manager.Play(cue, onEnded: () => calls++);
            Source(clip).Stop();
            manager.Update(0);
            Assert.That(playback.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(1));
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void StopReleasesImmediatelyAndTheOldHandleCannotControlTheReusedSource()
        {
            int calls = 0;
            EditCue(cue, data => data.isLooping = true);
            Playback old = manager.Play(cue, Vector3.right, onEnded: () => calls++);
            AudioSource source = Source(clip);
            old.Stop();
            Assert.That(old.HasEnded, Is.True);
            Assert.That(source.clip == null, Is.True);
            Assert.That(source.isPlaying, Is.False);
            Assert.That(calls, Is.Zero);

            AudioClip next = Clip(30);
            Playback current = manager.Play(Cue(next));
            Assert.That(Source(next), Is.SameAs(source));
            Assert.That(source.spatialBlend, Is.Zero);
            Assert.That(source.loop, Is.False);
            old.Stop(float.NaN);
            old.Pause();
            Assert.That(source.isPlaying, Is.True);
            current.Pause();
            old.Resume();
            Assert.That(source.isPlaying, Is.False);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(old.HasEnded, Is.True);
            Assert.That(current.HasEnded, Is.False);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator LosingATargetEndsOnlyLoopsEvenWhilePaused()
        {
            Transform target = Own(new GameObject()).transform;
            AudioClip pausedClip = Clip(30);
            AudioClip loopClip = Clip(30);
            AudioCue loop = Cue(loopClip);
            EditCue(loop, data => data.isLooping = true);
            int playingCalls = 0;
            int pausedCalls = 0;
            Playback once = manager.Play(cue, target);
            Playback paused = manager.Play(Cue(pausedClip), target);
            Playback repeating = manager.Play(loop, target, onEnded: () => playingCalls++);
            Playback pausedLoop = manager.Play(loop, target, onEnded: () => pausedCalls++);
            paused.Pause();
            pausedLoop.Pause();
            target.position = Vector3.forward;
            manager.Update(0);
            Assert.That(pausedLoop.HasEnded || repeating.HasEnded, Is.False);
            UnityEngine.Object.Destroy(target.gameObject);
            yield return null;
            manager.Update(0);

            Assert.That(once.HasEnded || paused.HasEnded, Is.False);
            Assert.That(Source(clip).transform.position, Is.EqualTo(Vector3.forward));
            Assert.That(Source(pausedClip).transform.position, Is.EqualTo(Vector3.forward));
            Assert.That(Source(clip).isPlaying, Is.True);
            Assert.That(Source(pausedClip).isPlaying, Is.False);
            Assert.That(repeating.HasEnded && pausedLoop.HasEnded, Is.True);
            Assert.That(playingCalls, Is.EqualTo(1));
            Assert.That(pausedCalls, Is.EqualTo(1));
            manager.Update(0);
            Assert.That(playingCalls + pausedCalls, Is.EqualTo(2));
        }

        [Test]
        public void CallbacksSeeCompletedUpdatesAndTheirStopsNotifyOnlyOnTheNextUpdate()
        {
            Playback other = manager.Play(cue);
            Playback started = null;
            int calls = 0;
            AudioClip later = Clip(30);
            Playback pending = manager.Play(Cue(later), onEnded: () => calls++);
            Playback stoppedByUnity = null;
            Playback first = manager.Play(cue, onEnded: () =>
            {
                Assert.That(stoppedByUnity.HasEnded, Is.True);
                pending.Stop();
                started = manager.Play(cue);
            });
            AudioClip ended = Clip(30);
            stoppedByUnity = manager.Play(Cue(ended));
            first.Stop();
            Source(ended).Stop();
            manager.Update(0);
            Assert.That(pending.HasEnded, Is.True);
            Assert.That(started.HasEnded || other.HasEnded, Is.False);
            Assert.That(calls, Is.Zero);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator InvalidRequestsCannotReplaceMusicEvictOrRegisterNotifications(
            [ValueSource(nameof(Faults))] string fault)
        {
            Transform target = Own(new GameObject()).transform;
            AudioClip destroyed = Clip(30);
            AudioCue missing = Cue(clip);
            int calls = 0;
            void OnEnded() => calls++;
            EditCue(cue, data => data.maxInstances = 1);
            Playback music = manager.PlayMusic(cue, 0);
            AudioSource original = Source(clip);
            TestDelegate request = () => manager.PlayMusic(cue, 0, OnEnded);
            switch (fault)
            {
                case "null cue": request = () => manager.PlayMusic(null, 0, OnEnded); break;
                case "destroyed cue": request = () => manager.PlayMusic(missing, 0, OnEnded); break;
                case "empty": EditCue(cue, data => data.clips = Array.Empty<AudioClip>()); break;
                case "null clip": EditCue(cue, data => data.clips = new[] { clip, null }); break;
                case "destroyed clip": EditCue(cue, data => data.clips = new[] { clip, destroyed }); break;
                case "category": EditCue(cue, data => data.category = "unknown"); break;
                case "null target": request = () => manager.Play(cue, null, onEnded: OnEnded); break;
                case "destroyed target": request = () => manager.Play(cue, target, onEnded: OnEnded); break;
                case "position": request = () => manager.Play(cue, new Vector3(0, float.NaN, 0), onEnded: OnEnded); break;
                case "infinite": request = () => manager.Play(cue, float.PositiveInfinity, OnEnded); break;
                case "negative": request = () => manager.PlayMusic(cue, -1, OnEnded); break;
                case "NaN": request = () => manager.PlayMusic(cue, float.NaN, OnEnded); break;
            }

            UnityEngine.Object.Destroy(target.gameObject);
            UnityEngine.Object.Destroy(destroyed);
            UnityEngine.Object.Destroy(missing);
            yield return null;

            Exception error = Assert.Catch(request);
            if (fault != "null cue" && fault != "destroyed cue")
            {
                StringAssert.Contains(cue.name, error.Message);
            }
            EditCue(cue, data =>
            {
                data.category = "Fx";
                data.clips = new[] { clip };
            });
            manager.Update(1);
            Assert.That(music.HasEnded, Is.False);
            Assert.That(manager.PlayMusic(cue, 0), Is.EqualTo(music));
            Assert.That(Source(clip), Is.SameAs(original));
            Assert.That(original.isPlaying, Is.True);
            Assert.That(original.volume, Is.EqualTo(1));
            music.Stop();
            manager.Update(0);
            Assert.That(calls, Is.Zero);
        }
    }
}
