using System.Collections;
using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioPauseTests : AudioTestFixture
    {
        [Test]
        public void PausingFreezesBothFadesUntilResumed()
        {
            Playback playback = manager.Play(cue, 2);
            AudioSource source = Source(clip);
            manager.Update(1);
            float partial = source.volume;
            Assert.That(partial, Is.GreaterThan(0).And.LessThan(1));
            playback.Pause();
            manager.Update(5);
            Assert.That(source.volume, Is.EqualTo(partial));
            playback.Resume();
            manager.Update(1);
            Assert.That(source.volume, Is.EqualTo(1));

            playback.Stop(2);
            manager.Update(1);
            partial = source.volume;
            playback.Pause();
            manager.Update(5);
            Assert.That(playback.HasEnded, Is.False);
            Assert.That(source.volume, Is.EqualTo(partial));
            playback.Resume();
            manager.Update(1);
            Assert.That(playback.HasEnded, Is.True);
        }

        [UnityTest]
        public IEnumerator ListenerPausePreservesExistingAndNewPlaybacksUntilRealCompletion()
        {
            int calls = 0;
            AudioClip first = Clip(0.4f);
            AudioClip next = Clip(0.4f);
            Playback a = manager.Play(Cue(first), onEnded: () => calls++);
            AudioListener.pause = true;
            Playback b = manager.Play(Cue(next), onEnded: () => calls++);
            manager.Update(0);
            yield return new WaitForSecondsRealtime(0.6f);
            manager.Update(0);
            Assert.That(a.HasEnded || b.HasEnded, Is.False);
            AudioListener.pause = false;
            manager.Update(0);
            Assert.That(a.HasEnded || b.HasEnded, Is.False);
            Assert.That(calls, Is.Zero);
            yield return new WaitForSecondsRealtime(1);
            manager.Update(0);
            Assert.That(a.HasEnded && b.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator BothPausesMustClearInEitherOrderBeforeContinuingAtTheSameSample()
        {
            Playback playback = manager.Play(cue);
            AudioSource source = Source(clip);
            yield return new WaitForSecondsRealtime(0.3f);
            playback.Pause();
            playback.Pause();
            int sample = source.timeSamples;
            Assert.That(sample, Is.Positive);
            manager.SetCategoryPaused("Fx", true);
            playback.Resume();
            playback.Resume();
            yield return new WaitForSecondsRealtime(0.2f);
            manager.Update(1);
            Assert.That(playback.HasEnded, Is.False);
            Assert.That(source.isPlaying, Is.False);
            Assert.That(source.timeSamples, Is.EqualTo(sample));
            manager.SetCategoryPaused("Fx", false);
            Assert.That(source.isPlaying, Is.True);
            Assert.That(source.timeSamples, Is.GreaterThanOrEqualTo(sample));
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.That(source.timeSamples, Is.GreaterThan(sample));

            manager.SetCategoryPaused("Fx", true);
            manager.SetCategoryPaused("Fx", true);
            playback.Pause();
            manager.SetCategoryPaused("Fx", false);
            manager.SetCategoryPaused("Fx", false);
            Assert.That(source.isPlaying, Is.False);
            playback.Resume();
            Assert.That(source.isPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator NewPlaybackInPausedCategoryWaitsAtTheBeginning()
        {
            manager.SetCategoryPaused("Fx", true);
            AudioClip shortClip = Clip(0.3f);
            Playback playback = manager.Play(Cue(shortClip));
            yield return new WaitForSecondsRealtime(0.5f);
            manager.Update(1);
            Assert.That(playback.HasEnded, Is.False);
            manager.SetCategoryPaused("Fx", false);
            Assert.That(Source(shortClip).isPlaying, Is.True);
            Assert.That(Source(shortClip).timeSamples, Is.LessThan(shortClip.samples / 4));
            yield return new WaitForSecondsRealtime(0.8f);
            manager.Update(1);
            Assert.That(playback.HasEnded, Is.True);
        }

        [Test]
        public void StoppingWhileCategoryIsPausedEndsImmediatelyDespiteFade()
        {
            Playback playback = manager.Play(cue);
            manager.SetCategoryPaused("Fx", true);
            playback.Stop(3);
            Assert.That(playback.HasEnded, Is.True);
        }
    }
}
