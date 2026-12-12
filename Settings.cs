using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Cleaner;

sealed class Settings
{
    public string Language { get; set; } = "zh";
    public bool Dark { get; set; }
    public bool ExpertMode { get; set; }
    public bool ExtraSafeConfirmation { get; set; } = true;
    public string[] Protected { get; set; } = [];
    public string[] Excluded { get; set; } = [];
    public string[] DisabledRules { get; set; } = [];
    public string[] SpecialtyPaths { get; set; } = [];
    public static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");
    static string Location => Path.Combine(Data, "settings.json");

    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Location)) ?? new();
            settings.Protected = settings.Protected?.Where(Policy.LocalDrivePath).ToArray() ?? [];
            settings.Excluded = settings.Excluded?.Where(Policy.LocalDrivePath).ToArray() ?? [];
            settings.DisabledRules = settings.DisabledRules?.Where(name => !string.IsNullOrWhiteSpace(name)).ToArray() ?? [];
            settings.SpecialtyPaths = settings.SpecialtyPaths?.Where(value => value != null && SpecialtyStorage.TryParseLocation(value, out _)).ToArray() ?? [];
            return settings;
        }
        catch (Exception e) when (Policy.FilesystemError(e) || e is JsonException) { return new(); }
    }
    public void Save() => WriteAtomic(Location, JsonSerializer.Serialize(this));

    public static void WriteAtomic(string file, string content)
    {
        Directory.CreateDirectory(Data);
        string temp = Path.Combine(Data, Guid.NewGuid().ToString("N") + ".tmp");
        File.WriteAllText(temp, content);
        File.Move(temp, file, overwrite: true);
    }

    public static RuleSet? AdditionalRules()
    {
        try { return RuleSet.Parse(File.ReadAllText(Path.Combine(Data, "rules.ini"))); }
        catch (Exception e) when (Policy.FilesystemError(e) || e is FormatException) { return null; }
    }

    public static string ImportRules(string source)
    {
        if (new FileInfo(source).Length > 262144) throw new FormatException("Rule file exceeds 256 KiB.");
        string content = File.ReadAllText(source);
        var rules = RuleSet.Parse(content);
        string live = Path.Combine(Data, "rules.ini");
        if (File.Exists(live)) WriteAtomic(Path.Combine(Data, "rules.previous.ini"), File.ReadAllText(live));
        WriteAtomic(live, content);
        return rules.Version;
    }

    public static void RestoreRules()
    {
        string live = Path.Combine(Data, "rules.ini");
        string previous = Path.Combine(Data, "rules.previous.ini");
        if (File.Exists(previous))
        {
            string content = File.ReadAllText(previous);
            RuleSet.Parse(content);
            WriteAtomic(live, content);
            File.Delete(previous);
        }
        else File.Delete(live);
    }
}

sealed record HistoryItem(DateTime Time, int Deleted, int Recycled, int Skipped, long FreeDelta,
    int Failed = 0, long DeletedLogicalBytes = 0, long RecycledLogicalBytes = 0);

static class History
{
    static string Location => Path.Combine(Settings.Data, "history.json");
    public static List<HistoryItem> Load()
    {
        try { return JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(Location)) ?? []; }
        catch (Exception e) when (Policy.FilesystemError(e) || e is JsonException) { return []; }
    }
    public static void Add(HistoryItem record)
    {
        var records = Load();
        records.Insert(0, record);
        Settings.WriteAtomic(Location, JsonSerializer.Serialize(records.Take(100)));
    }
}
