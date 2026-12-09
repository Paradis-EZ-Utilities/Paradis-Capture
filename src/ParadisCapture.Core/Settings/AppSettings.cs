using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ParadisCapture.Core.Video;

namespace ParadisCapture.Core.Settings;

/// <summary>Where a window recording's computer audio comes from.</summary>
public enum WindowAudioSource
{
    /// <summary>Everything the output device plays (the safe default, and what monitor/region always use).</summary>
    AllComputerAudio,

    /// <summary>Only the recorded window's application (and its child processes), where Windows supports it.</summary>
    SelectedApplication,
}

/// <summary>
/// The saved preferences. The audio values are the <em>defaults</em> the main screen starts from;
/// the main screen's own toggles are per-recording choices and never write back here.
/// </summary>
public sealed class AppSettings
{
    public string SaveFolder { get; set; } = DefaultSaveFolder;

    /// <summary>Computer audio is switched on when the app opens. (New in 1.1.0.)</summary>
    public bool DefaultComputerAudio { get; set; } = true;

    /// <summary>The microphone is switched on when the app opens. (New in 1.1.0.)</summary>
    public bool DefaultMicrophone { get; set; }

    /// <summary>Endpoint id, or null for the Windows default device.</summary>
    public string? MicrophoneDeviceId { get; set; }
    /// <summary>Endpoint id of the output device whose sound is recorded, or null for the default.</summary>
    public string? OutputDeviceId { get; set; }

    /// <summary>For window recordings only: all computer audio, or just the selected app. (New in 1.1.0.)</summary>
    public WindowAudioSource WindowAudio { get; set; } = WindowAudioSource.AllComputerAudio;

    public int FrameRate { get; set; } = 30;
    public VideoQuality Quality { get; set; } = VideoQuality.Standard;
    public bool CaptureCursor { get; set; } = true;
    /// <summary>Hotkey text such as "Ctrl+Shift+F9"; empty = disabled.</summary>
    public string StartStopHotkey { get; set; } = "Ctrl+Shift+F9";
    public string PauseResumeHotkey { get; set; } = "Ctrl+Shift+F10";
    /// <summary>While recording, hide the control window and use the tray icon instead.</summary>
    public bool HideControlsWhileRecording { get; set; }

    public static string DefaultSaveFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Recordings");

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public void Normalize()
    {
        if (FrameRate != 60) FrameRate = 30;
        if (!Enum.IsDefined(Quality)) Quality = VideoQuality.Standard;
        if (!Enum.IsDefined(WindowAudio)) WindowAudio = WindowAudioSource.AllComputerAudio;
        if (string.IsNullOrWhiteSpace(SaveFolder)) SaveFolder = DefaultSaveFolder;
        StartStopHotkey ??= "";
        PauseResumeHotkey ??= "";
        if (string.IsNullOrEmpty(MicrophoneDeviceId)) MicrophoneDeviceId = null;
        if (string.IsNullOrEmpty(OutputDeviceId)) OutputDeviceId = null;
    }
}

/// <summary>
/// Reads and writes <see cref="AppSettings"/> as JSON, tolerating files written by any earlier (or
/// later) version: unknown fields are ignored, missing fields get their defaults, and a value this
/// version doesn't understand resets only that one field instead of every setting.
/// </summary>
public static class AppSettingsJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Up to 1.0.2 the main screen's switches were saved as these fields, and the next launch
    /// started from them. When a file has no 1.1.0 defaults yet, they become the defaults, so an
    /// upgrade starts exactly as 1.0.2 would have (someone who records with the microphone keeps
    /// it on). A file with neither gets the recommended computer audio on, microphone off.
    /// </summary>
    internal static readonly (string Old, string New)[] RenamedFields =
    {
        ("RecordSystemAudio", nameof(AppSettings.DefaultComputerAudio)),
        ("RecordMicrophone", nameof(AppSettings.DefaultMicrophone)),
    };

    public static string Serialize(AppSettings settings) => JsonSerializer.Serialize(settings, Options);

    /// <summary>Parses settings JSON. Returns null only if the text isn't a JSON object at all.</summary>
    public static AppSettings? Parse(string json, bool dropQuality = false)
    {
        if (JsonNode.Parse(json) is not JsonObject node) return null;
        foreach (var (oldName, newName) in RenamedFields)
        {
            if (node.TryGetPropertyValue(oldName, out var old))
            {
                node.Remove(oldName);
                if (!node.ContainsKey(newName) && old is JsonValue v && v.TryGetValue(out bool b)) node[newName] = b;
            }
        }
        if (dropQuality) node.Remove(nameof(AppSettings.Quality));

        AppSettings? settings;
        try
        {
            settings = node.Deserialize<AppSettings>(Options);
        }
        catch (JsonException)
        {
            settings = ParseFieldByField(node);
        }
        if (settings == null) return null;
        settings.Normalize();
        return settings;
    }

    /// <summary>
    /// Fallback for a file with a value this version can't read (a quality preset from a newer
    /// version, a hand-edited typo…): keep every field that does read, default the rest.
    /// </summary>
    private static AppSettings ParseFieldByField(JsonObject node)
    {
        var settings = new AppSettings();
        foreach (var prop in typeof(AppSettings).GetProperties())
        {
            if (!prop.CanWrite || !node.TryGetPropertyValue(prop.Name, out var value) || value == null) continue;
            try
            {
                prop.SetValue(settings, value.Deserialize(prop.PropertyType, Options));
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException or FormatException)
            {
                // Leave this one at its default.
            }
        }
        return settings;
    }
}
