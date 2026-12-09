using ParadisCapture.Core.Audio;
using ParadisCapture.Core.Timing;

namespace ParadisCapture.Core.Tests;

/// <summary>
/// The microphone switched off and on mid-recording, as the recording bar does it: the session
/// keeps one mic ring in the mixer and gives each "on" period a fresh source and timeline.
/// Simulated with the real clock, timeline, ring and mixer.
/// </summary>
public class MicToggleTests
{
    private const long S = RecordingClock.HnsPerSecond;
    private const float Computer = 0.2f, Mic = 0.3f;

    private sealed class Rig
    {
        public long Now;
        public readonly RecordingClock Clock;
        public readonly AudioRing ComputerRing = new(48000 * 8);
        public readonly AudioRing MicRing = new(48000 * 8);
        public readonly AudioSourceTimeline ComputerTimeline;
        public readonly AudioMixer Mixer = new();
        public readonly List<short> Left = new();
        public long Emitted;

        public Rig(AudioMixPlan plan)
        {
            Clock = new RecordingClock(() => Now);
            ComputerTimeline = new AudioSourceTimeline(Clock, ComputerRing);
            Mixer.AddInput(ComputerRing, plan.ComputerAudioGain);
            Mixer.AddInput(MicRing, plan.MicrophoneGain);
        }

        public void Mix(long upTo) => Mixer.EmitUpTo(upTo, (pcm, frames, ts, dur) =>
        {
            Assert.Equal(AudioMixer.FramesToHns(Emitted), ts); // contiguous, no gaps or overlaps
            Emitted += frames;
            var span = pcm.Span;
            for (int i = 0; i < frames; i++) Left.Add(span[i * 2]);
        });

        /// <summary>Mean level (0..1) of the output between two recording times.</summary>
        public double Level(double fromSec, double toSec)
        {
            int a = (int)(fromSec * 48000), b = (int)(toSec * 48000);
            double sum = 0;
            for (int i = a; i < b; i++) sum += Left[i] / 32767.0;
            return sum / (b - a);
        }
    }

    /// <summary>Runs 10 ms of real time: computer audio always, mic if a timeline is given.</summary>
    private static void Step(Rig rig, AudioSourceTimeline? mic, float[] computerPacket, float[] micPacket)
    {
        long captureTime = rig.Now;
        rig.Now += S / 100;
        rig.ComputerTimeline.Push(computerPacket, 48000, captureTime);
        mic?.Push(micPacket, 48000, captureTime);
        rig.Mix(rig.Clock.RecordingNow() - S / 4);
    }

    [Fact]
    public void MicOffThenOnLandsAtTheRightTimeWithComputerAudioUntouched()
    {
        var plan = AudioMixPlan.For(computerAudio: true, microphoneAtStart: true);
        var rig = new Rig(plan) { Now = 1000 * S };
        rig.Clock.Start();
        var comp = Enumerable.Repeat(Computer, 480 * 2).ToArray();
        var mic = Enumerable.Repeat(Mic, 480 * 2).ToArray();

        // 0–10 s mic on; 10–20 s muted (source closed); 20–30 s on again with a new source/timeline.
        var micTimeline = new AudioSourceTimeline(rig.Clock, rig.MicRing);
        for (int i = 0; i < 1000; i++) Step(rig, micTimeline, comp, mic);
        for (int i = 0; i < 1000; i++) Step(rig, null, comp, mic);
        micTimeline = new AudioSourceTimeline(rig.Clock, rig.MicRing);
        for (int i = 0; i < 1000; i++) Step(rig, micTimeline, comp, mic);
        rig.Mix(rig.Clock.Stop());

        Assert.Equal(30 * 48000, rig.Left.Count); // exactly as long as the recording
        double both = Computer * 0.71 + Mic * 0.71, computerOnly = Computer * 0.71;
        Assert.InRange(rig.Level(0.5, 9.5), both - 0.005, both + 0.005);
        Assert.InRange(rig.Level(10.5, 19.5), computerOnly - 0.005, computerOnly + 0.005);
        Assert.InRange(rig.Level(20.5, 29.5), both - 0.005, both + 0.005);

        // The mic comes back within a few ms of when it was switched on, not shifted.
        Assert.InRange(rig.Level(20.01, 20.02), both - 0.005, both + 0.005);
        Assert.InRange(rig.Level(19.98, 19.99), computerOnly - 0.005, computerOnly + 0.005);
        Assert.Equal(0, rig.MicRing.DroppedLateFrames);
    }

    [Fact]
    public void MicSwitchedOnMidRecordingThatStartedWithout()
    {
        var plan = AudioMixPlan.For(computerAudio: true, microphoneAtStart: false);
        var rig = new Rig(plan) { Now = 50 * S };
        rig.Clock.Start();
        var comp = Enumerable.Repeat(Computer, 480 * 2).ToArray();
        var mic = Enumerable.Repeat(Mic, 480 * 2).ToArray();

        for (int i = 0; i < 500; i++) Step(rig, null, comp, mic);
        var micTimeline = new AudioSourceTimeline(rig.Clock, rig.MicRing);
        for (int i = 0; i < 500; i++) Step(rig, micTimeline, comp, mic);
        rig.Mix(rig.Clock.Stop());

        // Computer audio keeps its full 1.0.x level throughout; it doesn't dip when the mic arrives.
        Assert.InRange(rig.Level(0.5, 4.5), Computer - 0.005, Computer + 0.005);
        Assert.InRange(rig.Level(5.5, 9.5), Computer + Mic * 0.71 - 0.005, Computer + Mic * 0.71 + 0.005);
    }

    [Fact]
    public void MicToggledWhilePausedStaysAligned()
    {
        var plan = AudioMixPlan.For(computerAudio: true, microphoneAtStart: false);
        var rig = new Rig(plan) { Now = 0 };
        rig.Clock.Start();
        var comp = Enumerable.Repeat(Computer, 480 * 2).ToArray();
        var mic = Enumerable.Repeat(Mic, 480 * 2).ToArray();

        for (int i = 0; i < 300; i++) Step(rig, null, comp, mic);  // 0–3 s
        rig.Clock.Pause();
        var micTimeline = new AudioSourceTimeline(rig.Clock, rig.MicRing); // switched on while paused
        for (int i = 0; i < 400; i++) Step(rig, micTimeline, comp, mic); // 4 s of pause: all dropped
        rig.Clock.Resume();
        for (int i = 0; i < 300; i++) Step(rig, micTimeline, comp, mic); // 3–6 s
        rig.Mix(rig.Clock.Stop());

        Assert.Equal(6 * 48000, rig.Left.Count);
        Assert.InRange(rig.Level(0.5, 2.9), Computer - 0.005, Computer + 0.005);
        Assert.InRange(rig.Level(3.1, 5.9), Computer + Mic * 0.71 - 0.005, Computer + Mic * 0.71 + 0.005);
    }
}
