using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Audio
{
    [Category("Behavior")]
    public sealed class AudioCategoryTests : AudioTestFixture
    {
        [Test]
        public void CategoryVolumeMultipliesCueAndFadeForCurrentAndFuturePlaybacksOnly()
        {
            AudioClip reference = Clip(30);
            AudioClip future = Clip(30);
            EditCue(cue, data => data.volume = new Vector2(0.5f, 0.5f));
            manager.Play(cue, 2);
            EditCue(cue, data => data.category = "fx");
            manager.Play(Cue(reference, "fx"), 2);
            manager.Update(1);
            float progress = Source(reference).volume;
            Assert.That(progress, Is.GreaterThan(0).And.LessThan(1));
            Assert.That(Source(clip).volume, Is.EqualTo(progress * 0.5f).Within(0.001f));
            manager.SetCategoryVolume("Fx", 0.4f);
            Assert.That(Source(clip).volume, Is.EqualTo(progress * 0.2f).Within(0.001f));
            Assert.That(Source(reference).volume, Is.EqualTo(progress));
            manager.Play(Cue(future));
            Assert.That(Source(future).volume, Is.EqualTo(0.4f).Within(0.001f));
            manager.Update(1);
            Assert.That(Source(clip).volume, Is.EqualTo(0.2f).Within(0.001f));
            manager.SetCategoryPaused("Fx", true);
            Assert.That(Source(clip).isPlaying || Source(future).isPlaying, Is.False);
            Assert.That(Source(reference).isPlaying, Is.True);
        }

        [Test]
        public void InvalidCategoryOperationsNameTheCategoryAndLeaveStateUnchanged()
        {
            manager.Play(cue);
            manager.SetCategoryVolume("Fx", 0.5f);
            foreach (float value in new[] { -0.1f, 1.1f, float.NaN })
            {
                StringAssert.Contains("Fx", Assert.Catch(() => manager.SetCategoryVolume("Fx", value)).Message);
            }
            StringAssert.Contains("FX", Assert.Catch(() => manager.SetCategoryVolume("FX", 0)).Message);
            StringAssert.Contains("FX", Assert.Catch(() => manager.SetCategoryPaused("FX", true)).Message);
            Assert.That(Source(clip).volume, Is.EqualTo(0.5f));
            Assert.That(Source(clip).isPlaying, Is.True);
        }
    }
}
