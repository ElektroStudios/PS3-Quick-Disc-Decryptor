using System.Text.Json;

namespace PS3QuickDiscDecryptor.Desktop;

/// <summary>Stores the portable edition's per-user settings.</summary>
internal sealed record Settings
{
    /// <summary>The local application data directory for persisted preferences.</summary>
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify), "PS3QDD");
    /// <summary>The path to the saved preferences file.</summary>
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");

    /// <summary>Gets the folder containing encrypted disc images.</summary>
    public string Images { get; init; } = AppRelativePath("Encrypted");
    /// <summary>Gets the folder containing companion key files.</summary>
    public string Keys { get; init; } = AppRelativePath("Keys");
    /// <summary>Gets the destination folder for published decrypted images.</summary>
    public string Output { get; init; } = AppRelativePath("Decrypted");
    /// <summary>Gets the path to the selected PS3Dec executable.</summary>
    public string Executable { get; init; } = AppRelativePath(OperatingSystem.IsWindows() ? "PS3Dec.exe" : "ps3dec");
    /// <summary>Gets a value indicating whether to use the dark theme.</summary>
    public bool DarkTheme { get; init; }
    /// <summary>Gets a value indicating whether to delete encrypted inputs after publication.</summary>
    public bool DeleteImages { get; init; }
    /// <summary>Gets a value indicating whether to delete each key after all its planned uses succeed.</summary>
    public bool DeleteKeys { get; init; }
    /// <summary>Gets a value indicating whether the console is hidden and height is constrained.</summary>
    public bool Compact { get; init; }
    /// <summary>Gets a value indicating whether to restore the saved window position and size.</summary>
    public bool RememberGeometry { get; init; }
    /// <summary>Gets a value indicating whether to save current preferences at close.</summary>
    public bool Remember { get; init; }
    /// <summary>Gets a value indicating whether to write a batch log.</summary>
    public bool LogEnabled { get; init; } = true;
    /// <summary>Gets a value indicating whether to append to a previous log session.</summary>
    public bool LogAppend { get; init; } = true;
    /// <summary>Gets the saved window geometry, when available.</summary>
    public WindowGeometry? Geometry { get; init; }

    /// <summary>Gets the application-relative path of the log file.</summary>
    internal static string LogPath { get; } = AppRelativePath("PS3 Quick Disc Decryptor.log");

    /// <summary>Shortens paths inside the application folder for display.</summary>
    /// <param name="path">An absolute or relative path to display.</param>
    /// <returns>An application-relative path for a child of the application folder, or the original path.</returns>
    internal static string DisplayPath(string path)
    {
        if (!Path.IsPathFullyQualified(path))
            return path;

        string relative = Path.GetRelativePath(AppContext.BaseDirectory, path);
        if (Path.IsPathRooted(relative) || relative.Equals("..", StringComparison.Ordinal) ||
            relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            return path;

        return relative.Equals(".", StringComparison.Ordinal) ? relative : AppRelativePath(relative);
    }

    /// <summary>Resolves paths consistently for the file picker, batch and log writer.</summary>
    /// <param name="path">The path supplied by the settings.</param>
    /// <param name="setting">The setting name used in validation messages.</param>
    /// <returns>The absolute path derived from the application folder when necessary.</returns>
    /// <exception cref="ArgumentException">The path is empty or consists only of whitespace.</exception>
    internal static string ResolvePath(string path, string setting)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException($"Enter a path for {setting}.");

        return Path.GetFullPath(path, AppContext.BaseDirectory);
    }

    /// <summary>Prefixes a path with the current-directory component.</summary>
    /// <param name="path">The path relative to the application folder.</param>
    /// <returns>The path with a leading current-directory component.</returns>
    private static string AppRelativePath(string path) => Path.Combine(".", path);

    /// <summary>Loads persisted preferences or creates the defaults when none are enabled.</summary>
    /// <returns>The settings for the next application session.</returns>
    /// <exception cref="InvalidDataException">The settings file contains a JSON null value.</exception>
    internal static Settings Load()
    {
        try
        {
            using FileStream file = File.OpenRead(SettingsPath);
            Settings settings = JsonSerializer.Deserialize<Settings>(file)
                ?? throw new InvalidDataException("The settings file is empty.");
            return settings.Remember ? settings : new Settings();
        }
        catch (FileNotFoundException)
        {
            return new Settings();
        }
        catch (DirectoryNotFoundException)
        {
            return new Settings();
        }
    }

    /// <summary>Persists enabled preferences atomically or removes the saved settings when saving is disabled.</summary>
    internal void Save()
    {
        if (!Remember)
        {
            if (Directory.Exists(SettingsDirectory))
                File.Delete(SettingsPath);
            return;
        }

        Directory.CreateDirectory(SettingsDirectory);
        string temporary = Path.Combine(SettingsDirectory, Guid.NewGuid().ToString("N") + ".tmp");
        FileStream file = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
                JsonSerializer.Serialize(file, this);
            File.Move(temporary, SettingsPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Opens the application log and flushes entries as they are written.</summary>
    /// <param name="append">Whether to retain existing log entries.</param>
    /// <returns>The writer owned by the caller.</returns>
    internal static TextWriter OpenLog(bool append)
    {
        return new StreamWriter(ResolvePath(LogPath, "Log file"), append) { AutoFlush = true };
    }
}

/// <summary>Describes the saved bounds of the application window.</summary>
/// <param name="X">The horizontal position in screen pixels.</param>
/// <param name="Y">The vertical position in screen pixels.</param>
/// <param name="Width">The client width in device-independent units.</param>
/// <param name="Height">The client height in device-independent units.</param>
/// <param name="NormalHeight">The normal client height to restore after compact mode, when captured.</param>
internal sealed record WindowGeometry(int X, int Y, double Width, double Height, double? NormalHeight = null);
