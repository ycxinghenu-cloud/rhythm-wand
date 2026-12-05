using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private AudioSource hitSoundSource;
        private AudioClip hatSound, spellSound;
        private const float HatGain = 1f;

        private void LoadHitSounds()
        {
            hitSoundSource = gameObject.AddComponent<AudioSource>();
            hitSoundSource.playOnAwake = false;
            hitSoundSource.spatialBlend = 0;
            hitSoundSource.volume = 1f;
            hatSound = Resources.Load<AudioClip>("NoteSounds/808-closed-hat");
            spellSound = Resources.Load<AudioClip>("NoteSounds/magic-missiles");
        }
    }
}
