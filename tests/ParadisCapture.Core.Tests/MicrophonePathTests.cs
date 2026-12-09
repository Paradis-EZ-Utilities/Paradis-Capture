using ParadisCapture.Core.Audio;
using ParadisCapture.Core.Timing;

namespace ParadisCapture.Core.Tests;

/// <summary>
/// Regression tests for the v1.1.0 microphone path, using the same MicrophoneChannel the recording
/// session uses, with a fake capture source standing in for WASAPI. They check that a microphone
/// that is on actually has a running source feeding a ring that the mixer reads, and that this
/// survives muting and unmuting.
/// </summary>
public class MicrophonePathTests
{
    private const long S = RecordingClock.HnsPerSecond;
    private const float ComputerLevel = 0.2f, MicLevel = 0.3f;

    private sealed class FakeSource : IAudioCaptureSource
    {
        public FakeSource(AudioSourceTimeline timeline) => Timeline = timeline;
        public AudioSourceTimeline Timeline { get; }
        public bool Started, Disposed;
        public void Start() => Started = true;
        public void WaitUntilStarted(TimeSpan timeout) { }
        public void Dispose() => Disposed = true;
    }

    private sealed class Rig
    {
        public long Now = 7000 * S;
        public readonly RecordingClock Clock;
        public readonly AudioMixer Mixer = new();
        public readonly AudioRing? ComputerRing;
        public readonly AudioSourceTimeline? ComputerTimeline;
        public readonly MicrophoneChannel Mic;
        public readonly List<FakeSource> Created = new();
        public readonly List<short> Left = new();

        public Rig(bool computerAudio, bool micAtStart)
        {
            Clock = new RecordingClock(() => Now);
            var plan = AudioMixPlan.For(computerAudio, micAtStart);
            // Same order as RecordingSession.SetUpAudio.
            if (computerAudio)
            {
                ComputerRing = new AudioRing(48000 * 8);
                Mixer.AddInput(ComputerRing, plan.ComputerAudioGain);
                ComputerTimeline = new AudioSourceTimeline(Clock, ComputerRing);
            }
            Mic = new MicrophoneChannel(Clock, Mixer, plan.MicrophoneGain, 48000 * 8, t =>
            {
                var f = new FakeSource(t);
                Created.Add(f);
                return f;
            });
            if (micAtStart) Mic.TurnOn();
            Clock.Start();
        }

        /// <summary>10 ms of real time: each running source delivers one packet.</summary>
        public void Step(int count = 1)
        {
            var comp = Enumerable.Repeat(ComputerLevel, 480 * 2).ToArray();
            var mic = Enumerable.Repeat(MicLevel, 480 * 2).ToArray();
            for (int i = 0; i < count; i++)
            {
                long t = Now;
                Now += S / 100;
                ComputerTimeline?.Push(comp, 48000, t);
                if (Mic.Source is FakeSource f) f.Timeline.Push(mic, 48000, t);
                Mix(Clock.RecordingNow() - S / 4);
            }
        }

        public void Mix(long upTo) => Mixer.EmitUpTo(upTo, (pcm, frames, ts, dur) =>
        {
            var span = pcm.Span;
            for (int i = 0; i < frames; i++) Left.Add(span[i * 2]);
        });

        public void Finish() => Mix(Clock.Stop());

        public double Level(double from, double to)
        {
            int a = (int)(from * 48000), b = (int)(to * 48000);
            double sum = 0;
            for (int i = a; i < b; i++) sum += Left[i] / 32767.0;
            return sum / (b - a);
        }
    }

    private static void Near(double expected, double actual) => Assert.InRange(actual, expected - 0.005, expected + 0.005);

    [Fact]
    public void MicOnAtStartHasARunningSourceFeedingTheMixer()
    {
        var rig = new Rig(computerAudio: false, micAtStart: true);
        Assert.True(rig.Mic.IsOn);
        Assert.Single(rig.Created);
        Assert.True(rig.Created[0].Started);
        Assert.Same(rig.Mic.Ring, rig.Created[0].Timeline.Ring);
        Assert.Equal(1, rig.Mixer.InputCount);

        rig.Step(300);
        rig.Finish();
        Near(MicLevel, rig.Level(0.2, 2.8)); // full level, as in 1.0.x
        Assert.True(rig.Mic.Ring.WrittenFrames > 2 * 48000);
    }

    [Fact]
    public void ComputerAudioAndMicAreBothWritten()
    {
        var rig = new Rig(computerAudio: true, micAtStart: true);
        Assert.Equal(2, rig.Mixer.InputCount);
        rig.Step(300);
        rig.Finish();
        Near(ComputerLevel * 0.71 + MicLevel * 0.71, rig.Level(0.2, 2.8));
    }

    [Fact]
    public void ComputerAudioAloneIsUnchanged()
    {
        var rig = new Rig(computerAudio: true, micAtStart: false);
        Assert.False(rig.Mic.IsOn);
        Assert.Empty(rig.Created);
        rig.Step(300);
        rig.Finish();
        Near(ComputerLevel, rig.Level(0.2, 2.8));
        Assert.Equal(0, rig.Mic.Ring.WrittenFrames);
    }

    [Fact]
    public void TurningMicOnDuringRecordingAddsIt()
    {
        var rig = new Rig(computerAudio: true, micAtStart: false);
        rig.Step(200);
        Assert.NotNull(rig.Mic.TurnOn());
        Assert.Single(rig.Created);
        Assert.True(rig.Created[0].Started);
        rig.Step(200);
        rig.Finish();
        Near(ComputerLevel, rig.Level(0.2, 1.9));
        Near(ComputerLevel + MicLevel * 0.71, rig.Level(2.1, 3.9));
    }

    [Fact]
    public void MutingAndUnmutingNeverDisconnectsTheMic()
    {
        var rig = new Rig(computerAudio: false, micAtStart: true);
        int inputs = rig.Mixer.InputCount;
        for (int round = 0; round < 3; round++)
        {
            rig.Step(100);                     // on
            var closed = rig.Mic.TurnOff();
            Assert.NotNull(closed);
            Assert.False(rig.Mic.IsOn);
            rig.Step(100);                     // off
            Assert.NotNull(rig.Mic.TurnOn());
        }
        rig.Step(100);
        rig.Finish();

        Assert.Equal(inputs, rig.Mixer.InputCount);
        Assert.Equal(4, rig.Mic.SourcesStarted);
        Assert.All(rig.Created, f => Assert.Same(rig.Mic.Ring, f.Timeline.Ring));
        for (int round = 0; round < 3; round++)
        {
            Near(MicLevel, rig.Level(round * 2 + 0.1, round * 2 + 0.9)); // on stretch
            Near(0, rig.Level(round * 2 + 1.1, round * 2 + 1.9));         // muted stretch
        }
        Near(MicLevel, rig.Level(6.1, 6.9)); // after the last unmute
    }

    [Fact]
    public void TurningOnTwiceOrOffTwiceIsHarmless()
    {
        var rig = new Rig(computerAudio: true, micAtStart: true);
        Assert.Null(rig.Mic.TurnOn());
        Assert.Single(rig.Created);
        Assert.NotNull(rig.Mic.TurnOff());
        Assert.Null(rig.Mic.TurnOff());
    }
}
