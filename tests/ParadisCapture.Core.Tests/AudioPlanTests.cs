using ParadisCapture.Core.Audio;
using ParadisCapture.Core.Util;

namespace ParadisCapture.Core.Tests;

public class AudioPlanTests
{
    [Fact]
    public void GainsMatchVersion1WhenMicIsNeverToggled()
    {
        // 1.0.x: one source alone at full level, both at 0.71 each.
        var computerOnly = AudioMixPlan.For(computerAudio: true, microphoneAtStart: false);
        Assert.True(computerOnly.HasAudioTrack);
        Assert.Equal(1f, computerOnly.ComputerAudioGain);

        var micOnly = AudioMixPlan.For(computerAudio: false, microphoneAtStart: true);
        Assert.True(micOnly.HasAudioTrack);
        Assert.Equal(1f, micOnly.MicrophoneGain);

        var both = AudioMixPlan.For(computerAudio: true, microphoneAtStart: true);
        Assert.Equal(0.71f, both.ComputerAudioGain);
        Assert.Equal(0.71f, both.MicrophoneGain);
    }

    [Fact]
    public void MicSwitchedOnLaterSoundsAsIfItHadBeenOnFromTheStart()
    {
        var plan = AudioMixPlan.For(computerAudio: true, microphoneAtStart: false);
        Assert.Equal(AudioMixPlan.For(true, true).MicrophoneGain, plan.MicrophoneGain);
    }

    [Fact]
    public void NoAudioMeansNoTrack()
    {
        Assert.False(AudioMixPlan.For(false, false).HasAudioTrack);
    }

    [Fact]
    public void SingleMatchingWindowIdentifiesItsProcess()
    {
        Assert.Equal(42u, WindowProcessMatcher.Choose(new[] { new WindowCandidate(42, 800, 600) }, 1920, 1080));
    }

    [Fact]
    public void SeveralWindowsOfOneAppStillIdentifyIt()
    {
        var c = new[] { new WindowCandidate(7, 800, 600), new WindowCandidate(7, 1280, 720) };
        Assert.Equal(7u, WindowProcessMatcher.Choose(c, 1280, 720));
    }

    [Fact]
    public void SameTitleInTwoAppsIsSettledBySize()
    {
        var c = new[] { new WindowCandidate(7, 800, 600), new WindowCandidate(9, 1281, 719) };
        Assert.Equal(9u, WindowProcessMatcher.Choose(c, 1280, 720));
    }

    [Fact]
    public void AmbiguousOrUnknownGivesNoProcess()
    {
        var c = new[] { new WindowCandidate(7, 1280, 720), new WindowCandidate(9, 1280, 720) };
        Assert.Equal(0u, WindowProcessMatcher.Choose(c, 1280, 720));
        Assert.Equal(0u, WindowProcessMatcher.Choose(Array.Empty<WindowCandidate>(), 1280, 720));
        Assert.Equal(0u, WindowProcessMatcher.Choose(new[] { new WindowCandidate(0, 1280, 720) }, 1280, 720));
    }
}
