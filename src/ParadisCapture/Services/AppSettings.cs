using ParadisCapture.Core.Settings;

namespace ParadisCapture.Services;

/// <summary>Loads/saves settings as JSON in %LocalAppData%\ParadisCapture\settings.json.</summary>
public static class SettingsService
{
    public static string FilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ParadisCapture", "settings.json");

    /// <summary>Where builds from before the rename (Simple Recorder) kept their settings.</summary>
    private static string LegacyFilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleRecorder", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath) && File.Exists(LegacyFilePath) && ImportLegacy() is { } imported)
            {
                return imported;
            }
            if (File.Exists(FilePath))
            {
                var s = AppSettingsJson.Parse(File.ReadAllText(FilePath));
                if (s != null) return s;
                Log.Warn("Settings file is not valid; using defaults");
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Settings file could not be read; using defaults", ex);
        }
        return new AppSettings();
    }

    /// <summary>
    /// Carries the save folder, devices, hotkeys and other choices over from Simple Recorder. The
    /// old quality names don't map onto the new presets, so quality starts at the Standard default.
    /// </summary>
    private static AppSettings? ImportLegacy()
    {
        try
        {
            var s = AppSettingsJson.Parse(File.ReadAllText(LegacyFilePath), dropQuality: true);
            if (s == null) return null;
            Save(s);
            Log.Info("Imported settings from Simple Recorder");
            return s;
        }
        catch (Exception ex)
        {
            Log.Warn("Old Simple Recorder settings could not be imported; using defaults", ex);
            return null;
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, AppSettingsJson.Serialize(settings));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("Settings could not be saved", ex);
        }
    }
}
