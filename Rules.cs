using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Cleaner;

enum AccessLevel { Protected, Review, Personal, Safe, Cache }

sealed record RuleExclusion(string Folder, string[] Masks, bool Tree);

sealed record Rule(string Name, string Folder, string[] Masks, int Days, bool Default, AccessLevel Level,
    int Depth = 0, RuleExclusion[]? Exclusions = null, string[]? Processes = null, string Source = "SNKWZ",
    string Family = "", string Owner = "", string VerifiedVersion = "", int MinDepth = 0)
{
    public string Tier => Level == AccessLevel.Review ? "C" : Default ? "A" : "B";
}

sealed record RuleSet(string Version, Rule[] Rules, int Sections = 0)
{
    public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static readonly string Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    public static readonly string ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    static readonly Dictionary<string, string> Bases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["LocalAppData"] = Local, ["AppData"] = Roaming, ["WinDir"] = Windows, ["ProgramData"] = ProgramData,
        ["UserProfile"] = Profile, ["LocalAppDataLow"] = Path.Combine(Profile, "AppData", "LocalLow")
    };

    public static RuleSet BuiltIn(string[]? disabled = null, bool resolve = true)
    {
        var packs = BuiltInPacks().Select(text => Parse(text, trusted: true, resolve: resolve)).ToArray();
        var combined = packs.SelectMany(pack => pack.Rules).ToArray();
        var rules = new RuleSet(packs[^1].Version, combined, packs.Sum(pack => pack.Sections));
        return disabled is { Length: > 0 }
            ? rules with { Rules = rules.Rules.Where(rule => !disabled.Contains(rule.Name, StringComparer.OrdinalIgnoreCase)).ToArray() }
            : rules;
    }

    internal static IEnumerable<string> BuiltInPacks()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return new[] { ".Winapp2-reviewed.ini", ".Winapp2-v04-narrowed.ini", ".Cleanup-v05.ini", ".Winapp2-v05-narrowed.ini" }.Select(suffix =>
        {
            using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames()
                .Single(x => x.EndsWith(suffix, StringComparison.Ordinal)))!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        });
    }

    public static string BuiltInText() => string.Join(Environment.NewLine, BuiltInPacks());

    public static bool HasLinks(string path)
    {
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) return true;
        return false;
    }

    public static RuleSet Parse(string content, bool trusted = false, bool resolve = true,
        IReadOnlyDictionary<string, string>? roots = null)
    {
        if (content.Length > 262144) throw new FormatException("Rule file exceeds 256 KiB.");
        string? version = null;
        string? name = null;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var rules = new List<Rule>();
        foreach (string raw in content.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("; Version=", StringComparison.Ordinal)) version = line[10..].Trim();
            if (line.Length == 0 || line.StartsWith(';')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                Commit();
                name = line[1..^1];
                if (name.Length is < 1 or > 80 || !names.Add(name)) throw new FormatException("Invalid or repeated rule name.");
                continue;
            }
            int equals = line.IndexOf('=');
            if (name == null || equals < 1 || !keys.TryAdd(line[..equals], line[(equals + 1)..]))
                throw new FormatException("Malformed or repeated rule key.");
        }
        Commit();
        if (!System.Version.TryParse(version, out _) || names.Count == 0)
            throw new FormatException("A version and rules are required.");
        return new(version!, rules.ToArray(), names.Count);

        void Commit()
        {
            if (name == null) return;
            var detectors = TakeKeys("DetectFile").Select(v => Expand(v, false, roots ?? Bases)).ToArray();
            var registry = TakeKeys("Detect").Select(ParseRegistryPath).ToArray();
            if (detectors.Length == 0) throw new FormatException("A bounded DetectFile directory is required.");
            int days = ReadInt("MinAge", 0, 3650);
            int depth = ReadInt("MaxDepth", 0, trusted ? 8 : 4);
            int minDepth = ReadInt("MinDepth", 0, depth);
            bool selected = keys.Remove("Default", out var enabled) && enabled == "1";
            AccessLevel level = AccessLevel.Review;
            if (keys.Remove("Level", out var tag) && trusted)
                level = tag switch
                {
                    "Safe" => AccessLevel.Safe, "Cache" => AccessLevel.Cache, "Review" => AccessLevel.Review,
                    _ => throw new FormatException("Invalid rule level.")
                };
            if (trusted && (days < 2 || level == AccessLevel.Review && selected))
                throw new FormatException("Invalid built-in metadata.");
            string source = keys.Remove("Source", out var origin) && trusted ? origin : trusted ? "Winapp2/SNKWZ" : "Local review INI";
            string family = keys.Remove("Family", out var type) && trusted ? type : "";
            if (family is not ("" or "Chromium" or "Firefox" or "Shader" or "WeixinLog" or "EditorDiagnostic")) throw new FormatException("Unknown cache family.");
            var processes = keys.Remove("Process", out var list) && trusted ? list.Split(';') : [];
            if (processes.Any(p => !Regex.IsMatch(p, @"^[A-Za-z0-9_. -]{1,64}$")))
                throw new FormatException("Invalid process name.");
            string owner = keys.Remove("Owner", out var product) && trusted ? product : "";
            string verified = keys.Remove("VerifiedVersion", out var tested) && trusted ? tested : "";
            if ((owner.Length != 0 || verified.Length != 0) && (!SpecialtyStorage.IsSpecialty(owner) ||
                !System.Version.TryParse(verified, out _) || depth != 0 || selected ||
                level is not AccessLevel.Cache || processes.Length == 0))
                throw new FormatException("An owner exception requires an exact tested version, exact folder, and process checks.");
            var exclusions = TakeKeys("ExcludeKey").Select(ParseExclusion).ToArray();
            bool detected = !resolve || detectors.Any(Present) || registry.Any(RegistryPresent);
            var targets = TakeKeys("FileKey");
            if (targets.Length == 0 || keys.Count != 0)
                throw new FormatException("Unsupported directive or missing FileKey.");
            foreach (string value in targets)
            {
                string[] parts = value.Split('|');
                bool recurse = parts.Length == 3 && parts[2].Equals("RECURSE", StringComparison.OrdinalIgnoreCase);
                if (parts.Length != 2 && !(recurse && depth > 0))
                    throw new FormatException("Recursive FileKey needs a bounded MaxDepth. Directory removal is forbidden.");
                if (!recurse && minDepth != 0) throw new FormatException("MinDepth requires recursion.");
                string[] masks = Masks(parts[1]);
                if (owner.Length != 0 && masks.Any(mask => mask.StartsWith('*') || mask.StartsWith('?')))
                    throw new FormatException("A protected data exception requires a specific filename prefix.");
                string target = Expand(parts[0], trusted, roots ?? Bases);
                CheckScope(target);
                if (!detected) continue;
                foreach (string folder in resolve ? ResolveProfiles(target) : [target])
                    if (!resolve || Present(folder))
                        rules.Add(new(name, folder, masks, days, trusted && selected, level, recurse ? depth : 0,
                            exclusions, processes, source, family, owner, verified, minDepth));
            }
            keys.Clear();

            RuleExclusion ParseExclusion(string exclude)
            {
                string[] parts = exclude.Split('|');
                if (parts.Length != 3 || parts[0] is not ("FILE" or "PATH") ||
                    parts[0] == "PATH" && parts[2] != "*")
                    throw new FormatException("Unsupported exclusion. No part of this rule will run.");
                string folder = Expand(parts[1], false, roots ?? Bases);
                CheckScope(folder);
                return new(folder, Masks(parts[2]), parts[0] == "PATH");
            }

            void CheckScope(string candidate)
            {
                if (!detectors.Any(d => Policy.Under(candidate, d) || Policy.Equal(candidate, d)))
                    throw new FormatException("A target must stay inside DetectFile.");
            }
        }

        string[] TakeKeys(string prefix)
        {
            string[] matching = keys.Keys.Where(k => k.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                k.Length > prefix.Length && k.AsSpan(prefix.Length).ToString().All(char.IsAsciiDigit)).ToArray();
            return matching.Select(k => { string result = keys[k]; keys.Remove(k); return result; }).ToArray();
        }

        int ReadInt(string key, int fallback, int maximum)
        {
            if (!keys.Remove(key, out var raw)) return fallback;
            if (!int.TryParse(raw, out int number) || number < 0 || number > maximum)
                throw new FormatException($"Invalid {key}.");
            return number;
        }
    }

    static string[] Masks(string input)
    {
        string[] masks = input.Split(';');
        if (masks.Any(mask => !Regex.IsMatch(mask, @"^[A-Za-z0-9*?._ -]{1,64}$")))
            throw new FormatException("Unsafe file mask.");
        return masks;
    }

    static readonly Dictionary<string, Regex> Profiles = new()
    {
        ["{Chromium}"] = new(@"^(Default|Profile [0-9]+)$"),
        ["{Firefox}"] = new(@"^[A-Za-z0-9_-]+\.[A-Za-z0-9_.-]+$"),
        ["{Wer}"] = new(@"^[A-Za-z0-9_.-]+$"),
        ["{Version}"] = new(@"^\d{1,4}(\.\d{1,8}){0,3}$"),
        ["{DiscordVersion}"] = new(@"^app-\d{1,4}(\.\d{1,8}){1,3}$"),
        ["{WeChatAccount}"] = new(@"^wxid_[A-Za-z0-9_]{1,64}$"),
        ["{QQAccount}"] = new(@"^[0-9]{5,15}$")
    };

    static string Expand(string value, bool trusted, IReadOnlyDictionary<string, string> roots)
    {
        var match = Regex.Match(value, @"^%([A-Za-z]+)%\\(.+)$");
        if (!match.Success || !roots.TryGetValue(match.Groups[1].Value, out string? root) || !Policy.LocalDrivePath(root))
            throw new FormatException("Unknown or unsafe environment root.");
        string[] segments = match.Groups[2].Value.Split('\\');
        int tokens = 0;
        foreach (string segment in segments)
        {
            if (trusted && Profiles.ContainsKey(segment) && ++tokens <= 2) continue;
            if (!Regex.IsMatch(segment, @"^[\p{L}\p{N}_. -]+$") || segment is "." or ".." ||
                segment.EndsWith('.') || segment.EndsWith(' '))
                throw new FormatException("Unsafe directory segment.");
        }
        return Path.Combine(root, Path.Combine(segments));
    }

    static (RegistryHive Hive, string Path) ParseRegistryPath(string value)
    {
        var match = Regex.Match(value, @"^(HKCU|HKLM)\\(Software\\[A-Za-z0-9_. \\{}-]+)$", RegexOptions.IgnoreCase);
        if (!match.Success) throw new FormatException("Unsupported read-only registry detection.");
        string path = match.Groups[2].Value;
        if (path.Split('\\').Any(p => p.Length == 0 || p is "." or "..")) throw new FormatException("Invalid registry path.");
        return (match.Groups[1].Value.Equals("HKCU", StringComparison.OrdinalIgnoreCase) ? RegistryHive.CurrentUser :
            RegistryHive.LocalMachine, path);
    }

    static bool RegistryPresent((RegistryHive Hive, string Path) detector)
    {
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(detector.Hive, view);
                using var key = root.OpenSubKey(detector.Path, writable: false);
                if (key != null) return true;
            }
            catch (Exception e) when (Policy.FilesystemError(e)) { }
        }
        return false;
    }

    static bool Present(string folder)
    {
        try { return Directory.Exists(folder) && !HasLinks(folder); }
        catch (Exception e) when (Policy.FilesystemError(e)) { return false; }
    }

    static IEnumerable<string> ResolveProfiles(string path)
    {
        string[] components = path.Split('\\');
        int index = Array.FindIndex(components, x => x.StartsWith('{'));
        if (index < 0) { yield return path; yield break; }
        string parent = string.Join('\\', components[..index]);
        if (!Present(parent)) yield break;
        var pattern = Profiles[components[index]];
        string[] children;
        try { children = Directory.GetDirectories(parent, "*", new EnumerationOptions { IgnoreInaccessible = true }); }
        catch (Exception e) when (Policy.FilesystemError(e)) { yield break; }
        foreach (string child in children)
        {
            if (!pattern.IsMatch(Path.GetFileName(child)) || !Present(child)) continue;
            foreach (string resolved in ResolveProfiles(Path.Combine(child, Path.Combine(components[(index + 1)..]))))
                yield return resolved;
        }
    }

    public static bool Matches(Rule rule, string folder, string file)
    {
        return MatchesMask(rule, file) && !IsExcluded(rule, folder, file);
    }

    internal static bool MatchesMask(Rule rule, string file) => Matches(rule.Masks, file);

    internal static bool IsExcluded(Rule rule, string folder, string file) =>
        rule.Exclusions is { Length: > 0 } excludes && excludes.Any(e =>
            (Policy.Equal(folder, e.Folder) || Policy.Under(folder, e.Folder)) && (e.Tree || Matches(e.Masks, file)));

    static bool Matches(IEnumerable<string> masks, string name) => masks.Any(mask =>
        FileSystemName.MatchesSimpleExpression(mask, name, ignoreCase: true));
}

sealed class RunningApps
{
    HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
    long refreshed = -1;
    bool available;

    public bool IsClosed(string[]? processes, bool fresh = false)
    {
        if (processes is not { Length: > 0 }) return true;
        long now = Environment.TickCount64;
        if (fresh || refreshed < 0 || now - refreshed > 500)
        {
            refreshed = now;
            names.Clear();
            available = false;
            try
            {
                var snapshot = Process.GetProcesses();
                try
                {
                    foreach (var process in snapshot)
                        try { names.Add(process.ProcessName); }
                        catch (InvalidOperationException) { }
                    available = true;
                }
                finally { foreach (var process in snapshot) process.Dispose(); }
            }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return available && !processes.Any(names.Contains);
    }
}
