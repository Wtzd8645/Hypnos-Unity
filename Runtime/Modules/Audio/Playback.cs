namespace Blanketmen.Hypnos.Audio
{
    public sealed class Playback
    {
        private AudioManager owner;

        public bool HasEnded => owner == null;

        internal Playback(AudioManager owner) => this.owner = owner;

        public void Stop(float fadeOut = 0) => owner?.Stop(this, fadeOut);

        public void Pause() => owner?.SetPaused(this, true);

        public void Resume() => owner?.SetPaused(this, false);

        internal void Detach() => owner = null;
    }
}
