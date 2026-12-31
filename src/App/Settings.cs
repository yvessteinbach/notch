using System.Text.Json;

namespace Notch;

public sealed class Settings
{
    // Deliberately not in AppData: easy to find and easy to delete.
    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".notch");
    static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>"de", "en" or null for the system language.</summary>
    public string? Language { get; set; }
    public HashSet<string> HiddenTabs { get; set; } = [];
    public bool RecordClipboard { get; set; } = true;
    public bool ShowLive { get; set; } = true;

    /// <summary>Briefly show volume, brightness, battery and Caps Lock in the notch.</summary>
    public bool ShowHuds { get; set; } = true;

    /// <summary>Notify when a Claude or Codex session is done or waiting.</summary>
    public bool ShowAgents { get; set; } = true;

    /// <summary>Ask GitHub for a new version once when Notch starts. Installing always takes a click.</summary>
    public bool CheckUpdates { get; set; } = true;
    public int FocusMinutes { get; set; } = 25;
    public List<string> Files { get; set; } = [];

    /// <summary>The six slots of the grid, see <see cref="Notch.Widgets"/>.</summary>
    public List<string> Widgets { get; set; } = ["claude", "date", "focus", "battery", "system", ""];

    /// <summary>Size in tiles, for example "2x1". Missing entries take up one.</summary>
    public Dictionary<string, string> WidgetSizes { get; set; } = [];

    /// <summary>Folder Claude works in. Null for the user folder.</summary>
    public string? ClaudeFolder { get; set; }
    public string? ChatGptFolder { get; set; }

    public static Settings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Write("Loading the settings", e);
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write("Saving the settings", e);
        }
    }
}
