using ParadisCapture.Core.Timing;

namespace ParadisCapture.Core.Audio;

/// <summary>A running audio capture (a WASAPI endpoint in the app; a fake in tests).</summary>
public interface IAudioCaptureSource : IDisposable
{
    void Start();
    void WaitUntilStarted(TimeSpan timeout);
}

/// <summary>
/// The microphone's place in one recording (1.1.0). Its ring is added to the mixer once, when the
/// channel is created, and stays there for the whole recording; switching the microphone on
/// creates a capture source writing into that ring through a fresh timeline, switching it off
/// hands the source back to be closed. The ring is never removed, so muting and unmuting can't
/// disconnect the microphone from the mix.
///
/// <para>Not thread-safe on its own: the session calls it under its microphone lock.</para>
/// </summary>
public sealed class MicrophoneChannel
{
    private readonly RecordingClock _clock;
    private readonly Func<AudioSourceTimeline, IAudioCaptureSource> _createSource;

    public MicrophoneChannel(RecordingClock clock, AudioMixer mixer, float gain, int ringFrames,
        Func<AudioSourceTimeline, IAudioCaptureSource> createSource)
    {
        _clock = clock;
        _createSource = createSource;
        Ring = new AudioRing(ringFrames);
        Gain = gain;
        mixer.AddInput(Ring, gain);
    }

    public AudioRing Ring { get; }

    public float Gain { get; }

    /// <summary>The capture source while the microphone is on; null while it's off.</summary>
    public IAudioCaptureSource? Source { get; private set; }

    public bool IsOn => Source != null;

    /// <summary>How many times a capture source has been created (diagnostics/tests).</summary>
    public int SourcesStarted { get; private set; }

    /// <summary>Switches the microphone on. Returns the new source, or null if it was already on.</summary>
    public IAudioCaptureSource? TurnOn()
    {
        if (Source != null) return null;
        // A fresh timeline each time: its first packet re-syncs to its own timestamp, so the
        // microphone lands at the right point of the recording wherever it's switched on.
        var source = _createSource(new AudioSourceTimeline(_clock, Ring));
        Source = source;
        SourcesStarted++;
        source.Start();
        return source;
    }

    /// <summary>Switches the microphone off. Returns the source for the caller to close, or null.</summary>
    public IAudioCaptureSource? TurnOff()
    {
        var source = Source;
        Source = null;
        return source;
    }
}
