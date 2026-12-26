using System.Collections;
using System.Linq;
using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioMusicTests : AudioTestFixture
    {
        [Test]
        public void ConsecutiveSwitchesCrossfadeInTwoDimensionsAndLeaveOnlyTheLastTrack()
        {
            AudioClip middle = Clip(30);
            AudioClip last = Clip(30);
            int calls = 0;
            Playback a = manager.PlayMusic(cue, 0, () => calls++);
            Playback b = manager.PlayMusic(Cue(middle), 2);
            Assert.That(Source(clip).volume, Is.EqualTo(1));
            Assert.That(Source(middle).volume, Is.Zero);
            Assert.That(Source(middle).spatialBlend, Is.Zero);
            manager.Update(1);
            Assert.That(Source(clip).volume, Is.GreaterThan(0).And.LessThan(1));
            float partial = Source(middle).volume;
            Assert.That(partial, Is.GreaterThan(0).And.LessThan(1));
            Playback c = manager.PlayMusic(Cue(last), 2);
            manager.Update(1);
            Assert.That(a.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(Source(middle).volume, Is.GreaterThan(0).And.LessThan(partial));
            manager.Update(1);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(b.HasEnded, Is.True);
            Assert.That(c.HasEnded, Is.False);
            Assert.That(Source(last).volume, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RepeatingCurrentMusicPreservesProgressPauseAndEachNotification()
        {
            int[] calls = new int[4];
            Playback music = manager.PlayMusic(cue, 2, () => calls[0]++);
            AudioSource source = Source(clip);
            manager.Update(1);
            float partial = source.volume;
            Assert.That(partial, Is.GreaterThan(0).And.LessThan(1));
            Assert.That(manager.PlayMusic(cue, 0, () => calls[1]++), Is.EqualTo(music));
            Assert.That(source.volume, Is.EqualTo(partial));
            manager.Update(1);
            Assert.That(source.volume, Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(0.2f);
            int sample = source.timeSamples;
            Assert.That(sample, Is.Positive);
            Assert.That(manager.PlayMusic(cue, 1, () => calls[2]++), Is.EqualTo(music));
            Assert.That(source.timeSamples, Is.GreaterThanOrEqualTo(sample));
            music.Pause();
            Assert.That(manager.PlayMusic(cue, 1, () => calls[3]++), Is.EqualTo(music));
            Assert.That(source.isPlaying, Is.False);
            Assert.That(source.volume, Is.EqualTo(1));
            manager.PlayMusic(Cue(Clip(30)), 2);
            Assert.That(music.HasEnded, Is.True);
            Assert.That(calls.Sum(), Is.Zero);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(new[] { 1, 1, 1, 1 }));
            manager.Update(0);
            Assert.That(calls.Sum(), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator StoppedFadingOrCompletedMusicCanStartAgainAsCurrent()
        {
            Playback first = manager.PlayMusic(cue, 0);
            first.Stop(2);
            Playback second = manager.PlayMusic(cue, 0);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(first.HasEnded, Is.False);
            Assert.That(manager.PlayMusic(cue, 0), Is.EqualTo(second));
            second.Stop();
            EditCue(cue, data => data.clips = new[] { Clip(0.2f) });
            Playback third = manager.PlayMusic(cue, 0);
            Assert.That(third, Is.Not.EqualTo(second));
            yield return new WaitForSecondsRealtime(0.6f);
            manager.Update(2);
            Assert.That(third.HasEnded, Is.True);
            Playback next = manager.PlayMusic(cue, 0);
            Assert.That(next, Is.Not.EqualTo(third));
            Assert.That(next.HasEnded, Is.False);
        }
    }
}
