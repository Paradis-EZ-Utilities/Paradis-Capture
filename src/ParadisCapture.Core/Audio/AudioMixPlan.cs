namespace ParadisCapture.Core.Audio;

/// <summary>
/// How a recording's audio is laid out at Record time: whether the file has an audio track at
/// all, and the mixer gain for each source.
///
/// <para>The gains are fixed for the whole recording so that switching the microphone on or off
/// mid-recording never changes how loud the computer audio is. They reproduce 1.0.x exactly for
/// recordings where the microphone is never toggled: one source alone at full level, both at
/// -3 dB each. A microphone switched on later, alongside computer audio, gets the same -3 dB it
/// would have had if it had been on from the start, so it sounds the same either way.</para>
/// </summary>
public readonly record struct AudioMixPlan(bool HasAudioTrack, float ComputerAudioGain, float MicrophoneGain)
{
    /// <summary>-3 dB: two sources mixed at full gain can clip.</summary>
    public const float MixedGain = 0.71f;

    public static AudioMixPlan For(bool computerAudio, bool microphoneAtStart)
    {
        // With neither source, the file has no audio track (as in 1.0.x), so the microphone can't
        // be switched on later: there is nothing to add it to.
        bool hasTrack = computerAudio || microphoneAtStart;
        float computerGain = computerAudio && microphoneAtStart ? MixedGain : 1f;
        float micGain = computerAudio ? MixedGain : 1f;
        return new AudioMixPlan(hasTrack, computerGain, micGain);
    }
}
