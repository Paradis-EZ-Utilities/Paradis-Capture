using ParadisCapture.Core.Settings;
using ParadisCapture.Core.Video;

namespace ParadisCapture.Core.Tests;

/// <summary>Settings files from earlier versions, and the 1.1.0 audio defaults.</summary>
public class SettingsTests
{
    // Exactly what 1.0.2 wrote, with the main screen's last toggles (mic was on).
    private const string V102File = """
    {
      "SaveFolder": "D:\\Videos\\Class",
      "RecordSystemAudio": false,
      "RecordMicrophone": true,
      "MicrophoneDeviceId": "{0.0.1.00000000}.{mic-guid}",
      "OutputDeviceId": "{0.0.0.00000000}.{speaker-guid}",
      "FrameRate": 60,
      "Quality": "Maximum",
      "CaptureCursor": false,
      "StartStopHotkey": "Ctrl+Alt+R",
      "PauseResumeHotkey": "",
      "HideControlsWhileRecording": true
    }
    """;

    [Fact]
    public void Version102FileLoadsAndKeepsEveryExistingPreference()
    {
        var s = AppSettingsJson.Parse(V102File)!;
        Assert.Equal("D:\\Videos\\Class", s.SaveFolder);
        Assert.Equal("{0.0.1.00000000}.{mic-guid}", s.MicrophoneDeviceId);
        Assert.Equal("{0.0.0.00000000}.{speaker-guid}", s.OutputDeviceId);
        Assert.Equal(60, s.FrameRate);
        Assert.Equal(VideoQuality.Maximum, s.Quality);
        Assert.False(s.CaptureCursor);
        Assert.Equal("Ctrl+Alt+R", s.StartStopHotkey);
        Assert.Equal("", s.PauseResumeHotkey);
        Assert.True(s.HideControlsWhileRecording);
    }

    [Fact]
    public void UpgradeFrom102StartsWithTheSameAudioAs102()
    {
        // Regression (v1.1.0 RC1): a 1.0.2 user with the microphone on lost it on upgrade, because
        // the old switches were dropped and the default microphone is off.
        var s = AppSettingsJson.Parse(V102File)!;
        Assert.False(s.DefaultComputerAudio);
        Assert.True(s.DefaultMicrophone);
        Assert.Equal(WindowAudioSource.AllComputerAudio, s.WindowAudio);
        string saved = AppSettingsJson.Serialize(s);
        Assert.DoesNotContain("RecordMicrophone", saved);
        Assert.True(AppSettingsJson.Parse(saved)!.DefaultMicrophone);
    }

    [Fact]
    public void NewDefaultsWinOverLeftoverOldFields()
    {
        var s = AppSettingsJson.Parse("""{ "RecordMicrophone": true, "DefaultMicrophone": false }""")!;
        Assert.False(s.DefaultMicrophone);
    }

    [Fact]
    public void FileWithoutAnyAudioFieldsGetsRecommendedDefaults()
    {
        var s = AppSettingsJson.Parse("""{ "FrameRate": 60 }""")!;
        Assert.True(s.DefaultComputerAudio);
        Assert.False(s.DefaultMicrophone);
    }

    [Fact]
    public void NewInstallDefaults()
    {
        var s = new AppSettings();
        Assert.True(s.DefaultComputerAudio);
        Assert.False(s.DefaultMicrophone);
        Assert.Equal(WindowAudioSource.AllComputerAudio, s.WindowAudio);
        Assert.Equal(VideoQuality.Standard, s.Quality);
        Assert.Equal(30, s.FrameRate);
    }

    [Fact]
    public void AudioDefaultsPersistAcrossLaunches()
    {
        var saved = new AppSettings { DefaultComputerAudio = false, DefaultMicrophone = true, WindowAudio = WindowAudioSource.SelectedApplication };
        var reloaded = AppSettingsJson.Parse(AppSettingsJson.Serialize(saved))!;
        Assert.False(reloaded.DefaultComputerAudio);
        Assert.True(reloaded.DefaultMicrophone);
        Assert.Equal(WindowAudioSource.SelectedApplication, reloaded.WindowAudio);

        // And a second launch-save-launch cycle changes nothing.
        var again = AppSettingsJson.Parse(AppSettingsJson.Serialize(reloaded))!;
        Assert.Equal(AppSettingsJson.Serialize(reloaded), AppSettingsJson.Serialize(again));
    }

    [Fact]
    public void UnknownValueResetsOnlyThatField()
    {
        // e.g. a preset name from a future version, or a hand-edited typo.
        string json = V102File.Replace("\"Maximum\"", "\"Ultra\"");
        var s = AppSettingsJson.Parse(json)!;
        Assert.Equal(VideoQuality.Standard, s.Quality);
        Assert.Equal("D:\\Videos\\Class", s.SaveFolder);
        Assert.Equal(60, s.FrameRate);
        Assert.Equal("Ctrl+Alt+R", s.StartStopHotkey);
    }

    [Fact]
    public void UnknownWindowAudioValueFallsBackToAllComputerAudio()
    {
        var s = AppSettingsJson.Parse("""{ "WindowAudio": "SomethingNew", "DefaultMicrophone": true }""")!;
        Assert.Equal(WindowAudioSource.AllComputerAudio, s.WindowAudio);
        Assert.True(s.DefaultMicrophone);
    }

    [Fact]
    public void FieldsFromNewerVersionsAreIgnored()
    {
        var s = AppSettingsJson.Parse("""{ "FrameRate": 60, "SomeFutureOption": { "x": 1 } }""")!;
        Assert.Equal(60, s.FrameRate);
    }

    [Fact]
    public void EmptyObjectGivesDefaults()
    {
        var s = AppSettingsJson.Parse("{}")!;
        Assert.True(s.DefaultComputerAudio);
        Assert.False(s.DefaultMicrophone);
        Assert.False(string.IsNullOrWhiteSpace(s.SaveFolder));
    }

    [Fact]
    public void NonObjectIsRejected()
    {
        Assert.Null(AppSettingsJson.Parse("[]"));
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => AppSettingsJson.Parse("not json"));
    }

    [Fact]
    public void LegacySimpleRecorderImportDropsQualityOnly()
    {
        string legacy = """{ "SaveFolder": "C:\\Rec", "Quality": "High", "FrameRate": 60, "RecordMicrophone": true }""";
        var s = AppSettingsJson.Parse(legacy, dropQuality: true)!;
        Assert.Equal(VideoQuality.Standard, s.Quality);
        Assert.Equal("C:\\Rec", s.SaveFolder);
        Assert.Equal(60, s.FrameRate);
        Assert.True(s.DefaultMicrophone);
    }
}
