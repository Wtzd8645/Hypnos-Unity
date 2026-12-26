using Blanketmen.Hypnos.Audio;
using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioCueTests : AudioTestFixture
    {
        [Test]
        public void EachPlaybackUsesTheSettingsAtRequestTime()
        {
            EditCue(cue, data =>
            {
                data.volume = new Vector2(0.4f, 0.4f);
                data.pitch = new Vector2(1.2f, 1.2f);
                data.isLooping = true;
                data.priority = 17;
                data.distance = new Vector2(3, 12);
            });
            manager.Play(cue, Vector3.right);

            AudioClip other = Clip(30);
            EditCue(cue, data =>
            {
                data.clips[0] = other;
                data.volume = Vector2.one;
                data.pitch = Vector2.one;
                data.isLooping = false;
                data.priority = 65;
                data.distance = new Vector2(1, 5);
            });
            manager.Play(cue, Vector3.left);
            manager.Update(0);

            AudioSource first = Source(clip);
            Assert.That(first.volume, Is.EqualTo(0.4f).Within(0.001f));
            Assert.That(first.pitch, Is.EqualTo(1.2f).Within(0.001f));
            Assert.That(first.loop, Is.True);
            Assert.That(first.priority, Is.EqualTo(17));
            Assert.That(first.minDistance, Is.EqualTo(3));
            Assert.That(first.maxDistance, Is.EqualTo(12));

            AudioSource next = Source(other);
            Assert.That(next.volume, Is.EqualTo(1));
            Assert.That(next.pitch, Is.EqualTo(1));
            Assert.That(next.loop, Is.False);
            Assert.That(next.priority, Is.EqualTo(65));
            Assert.That(next.minDistance, Is.EqualTo(1));
            Assert.That(next.maxDistance, Is.EqualTo(5));
        }

        [Test]
        public void NewSpatialSourceAcceptsDistancesAboveTheDefaultMaximum()
        {
            EditCue(cue, data => data.distance = new Vector2(600, 1000));
            manager.Play(cue, Vector3.right);
            AudioSource source = Source(clip);
            Assert.That(source.minDistance, Is.EqualTo(600));
            Assert.That(source.maxDistance, Is.EqualTo(1000));
        }

        [Test]
        public void ReusedSpatialSourceAcceptsDisjointDistancesInBothDirections()
        {
            EditCue(cue, data => data.distance = new Vector2(1, 5));
            Playback low = manager.Play(cue, Vector3.right);
            AudioSource source = Source(clip);
            Assert.That(source.minDistance, Is.EqualTo(1));
            Assert.That(source.maxDistance, Is.EqualTo(5));
            low.Stop();

            EditCue(cue, data => data.distance = new Vector2(20, 40));
            Playback high = manager.Play(cue, Vector3.left);
            Assert.That(Source(clip), Is.SameAs(source));
            Assert.That(source.minDistance, Is.EqualTo(20));
            Assert.That(source.maxDistance, Is.EqualTo(40));
            high.Stop();

            EditCue(cue, data => data.distance = new Vector2(1, 5));
            manager.Play(cue, Vector3.right);
            Assert.That(Source(clip), Is.SameAs(source));
            Assert.That(source.minDistance, Is.EqualTo(1));
            Assert.That(source.maxDistance, Is.EqualTo(5));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LimitEndsTheOldestOfTheSameCueEvenIfAllArePaused(bool isPaused)
        {
            EditCue(cue, data => data.maxInstances = 2);
            manager.SetCategoryPaused("Fx", isPaused);
            Playback independent = manager.Play(Cue(clip));
            int calls = 0;
            Playback oldest = manager.Play(cue, onEnded: () => calls++);
            Playback second = manager.Play(cue);
            Assert.That(oldest.HasEnded, Is.False);
            Playback latest = manager.Play(cue);
            Assert.That(oldest.HasEnded, Is.True);
            Assert.That(calls, Is.Zero);
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            manager.Update(0);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(independent.HasEnded || second.HasEnded || latest.HasEnded, Is.False);
        }

        [Test]
        public void ReducedLimitEvictsFadesInStartOrderBeforeOtherPlaybacks()
        {
            Playback normal = manager.Play(cue);
            Playback earlier = manager.Play(cue);
            Playback later = manager.Play(cue);
            later.Stop(1);
            earlier.Stop(2);
            EditCue(cue, data => data.maxInstances = 3);
            Playback next = manager.Play(cue);
            Assert.That(earlier.HasEnded, Is.True);
            Assert.That(later.HasEnded || normal.HasEnded || next.HasEnded, Is.False);
            EditCue(cue, data => data.maxInstances = 2);
            Playback latest = manager.Play(cue);
            Assert.That(later.HasEnded && normal.HasEnded, Is.True);
            Assert.That(next.HasEnded || latest.HasEnded, Is.False);
        }
    }
}
