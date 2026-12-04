using UnityEngine;

namespace MusicGame.MotionDemo.Notes
{
    public sealed partial class ShrinkingNoteGame
    {
        private AudioSource hitSoundSource;
        private AudioClip hatSound, spellSound;
        private const float HatGain = .23109f;
        private const float SpellGain = .21744f;

        private void LoadHitSounds()
        {
            hitSoundSource = gameObject.AddComponent<AudioSource>();
            hitSoundSource.playOnAwake = false;
            hitSoundSource.spatialBlend = 0;
            // The hit sound levels come from the listening mixes.
            hitSoundSource.volume = .55f;
            hatSound = Resources.Load<AudioClip>("NoteSounds/808-closed-hat");
            spellSound = Resources.Load<AudioClip>("NoteSounds/magic-missiles");
        }
    }
}
