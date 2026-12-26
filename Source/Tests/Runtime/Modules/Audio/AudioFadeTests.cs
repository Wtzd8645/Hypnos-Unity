using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioFadeTests : AudioTestFixture
    {
        [Test]
        public void StoppingDuringFadeInFadesFromCurrentVolumeAndNotifiesAtCompletion()
        {
            int calls = 0;
            Playback playback = manager.Play(cue, 4, () => calls++);
            AudioSource source = Source(clip);
            Assert.That(source.volume, Is.Zero);
            manager.Update(2);
            float partial = source.volume;
            Assert.That(partial, Is.GreaterThan(0).And.LessThan(1));
            playback.Stop(2);
            Assert.That(source.volume, Is.EqualTo(partial));
            manager.Update(1);
            Assert.That(source.volume, Is.GreaterThan(0).And.LessThan(partial));
            const float AlmostOneSecond = 0.999999f;
            manager.Update(AlmostOneSecond);
            Assert.That(calls, Is.Zero);
            Assert.That(playback.HasEnded, Is.False);
            Assert.That(source.isPlaying, Is.True);
            Assert.That(source.volume, Is.LessThan(0.01f));
            manager.Update(1f - AlmostOneSecond);
            Assert.That(playback.HasEnded, Is.True);
            Assert.That(calls, Is.EqualTo(1));
            manager.Update(1);
            Assert.That(calls, Is.EqualTo(1));
        }

        [TestCase(1, 1)]
        [TestCase(4, 2)]
        public void AnotherStopCanOnlyShortenRemainingTime(float requested, float remaining)
        {
            Playback playback = manager.Play(cue);
            AudioSource source = Source(clip);
            playback.Stop(3);
            manager.Update(1);
            float partial = source.volume;
            Assert.That(partial, Is.GreaterThan(0).And.LessThan(1));
            playback.Stop(requested);
            Assert.That(source.volume, Is.EqualTo(partial));
            manager.Update(remaining - 0.25f);
            Assert.That(playback.HasEnded, Is.False);
            Assert.That(source.volume, Is.GreaterThan(0).And.LessThan(partial));
            manager.Update(0.25f);
            Assert.That(playback.HasEnded, Is.True);
        }

        [Test]
        public void InvalidElapsedOrStopTimeCannotAdvanceOrStopPlayback()
        {
            Playback playback = manager.Play(cue);
            foreach (float value in new[] { -1, float.NaN, float.PositiveInfinity })
            {
                Assert.Catch(() => playback.Stop(value));
                Assert.Catch(() => manager.Update(value));
            }
            manager.Update(1);
            Assert.That(playback.HasEnded, Is.False);
            Assert.That(Source(clip).volume, Is.EqualTo(1));
        }
    }
}
