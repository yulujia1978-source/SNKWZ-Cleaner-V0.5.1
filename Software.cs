using System.IO;
using Microsoft.Win32;

namespace Cleaner;

sealed record SoftwareRoot(string Name, string Path, string Role, string Version = "", bool ThirdPartyInstall = false);

sealed class SoftwareIndex
{
    readonly Dictionary<string, SoftwareRoot> roots;
    public string[] InstalledPaths { get; }
    readonly Dictionary<string, string[]> installedVersions;
    readonly Dictionary<string, SpecialtyLocation> locations = new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<SpecialtyLocation> Locations => locations.Values;
    public bool HasInstallEvidence(string name) => roots.Values.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
        r.Role == "Program files");

    internal SoftwareIndex(SoftwareRoot[] values)
    {
        InstalledPaths = values.Where(r => r.Role == "Program files").Select(r => r.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        installedVersions = values.Where(r => r.Role == "Program files").GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(r => r.Version).Distinct().ToArray(), StringComparer.OrdinalIgnoreCase);
        roots = values.GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).Select(group =>
        {
            if (group.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
                return group.OrderByDescending(x => x.Role == "Protected data").First();
            var alias = group.Where(x => x.Role != "Program files").Distinct().ToArray();
            if (group.Any(x => x.Role == "Protected data")) return new("Shared software data", group.Key, "Protected data");
            return alias.Length == 1 ? alias[0] with { Role = "Program files" } : new("Shared software data", group.Key, "App data");
        }).OfType<SoftwareRoot>().ToDictionary(r => r.Path, StringComparer.OrdinalIgnoreCase);
    }

    public SoftwareRoot? Find(string folder) => roots.GetValueOrDefault(folder);
    public bool Owns(string directory, string app)
    {
        for (string? folder = directory; folder != null; folder = Path.GetDirectoryName(folder))
            if (roots.TryGetValue(folder, out var root)) return root.Name.Equals(app, StringComparison.OrdinalIgnoreCase);
        return false;
    }

    public SoftwareRoot? Locate(string directory)
    {
        for (string? folder = directory; folder != null; folder = Path.GetDirectoryName(folder))
            if (roots.TryGetValue(folder, out var root)) return root;
        return null;
    }

    public void Observe(string folder, bool project)
    {
        string? app = SpecialtyStorage.ByFolderName(Path.GetFileName(folder));
        if (app == null)
        {
            if (!project) return;
            // Keep drafts under their established product root. An unassigned draft cannot identify the editor.
            if (Locate(folder) == null) roots[folder] = new("Shared software data", folder, "Protected data");
            return;
        }

        if (roots.TryGetValue(folder, out var existing) && existing.Name != app) app = "Shared software data";
        roots[folder] = new(app, folder, "Protected data");
        locations.TryAdd(folder, new(app, folder, "Observed storage layout"));
    }

    public bool Protects(string folder)
    {
        for (string? path = folder; path != null; path = Path.GetDirectoryName(path))
            if (roots.TryGetValue(path, out var root) && root.Role == "Protected data") return true;
        return false;
    }

    public bool AllowsProtectedCache(string folder, Rule rule)
    {
        if (!Policy.Equal(folder, rule.Folder) || Locate(folder) is not { } nearest ||
            !nearest.Name.Equals(rule.Owner, StringComparison.OrdinalIgnoreCase) ||
            !installedVersions.TryGetValue(rule.Owner, out var versions) ||
            versions.Length != 1 || versions[0] != rule.VerifiedVersion) return false;
        for (string? path = folder; path != null; path = Path.GetDirectoryName(path))
            if (roots.TryGetValue(path, out var root) && root.Role == "Protected data" &&
                !root.Name.Equals(rule.Owner, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    public static SoftwareIndex Load(string scanRoot, string[]? specialtyPaths = null)
    {
        var values = new List<SoftwareRoot>();
        var aliases = new (string Name, string Local, string Roaming)[]
        {
            ("Chrome", @"Google\Chrome", ""), ("Edge", @"Microsoft\Edge", ""),
            ("Firefox", @"Mozilla\Firefox", @"Mozilla\Firefox"), ("Brave", @"BraveSoftware\Brave-Browser", ""),
            ("Opera", "Opera Software", "Opera Software"), ("Vivaldi", "Vivaldi", ""),
            ("Chrome Beta", @"Google\Chrome Beta", ""), ("Edge Beta", @"Microsoft\Edge Beta", ""),
            ("Discord", "Discord", "discord"),
            ("WeChat", @"Tencent\WeChat", @"Tencent\WeChat"), ("WeChat", @"Tencent\xwechat", @"Tencent\xwechat"),
            ("QQ", @"Tencent\QQ", @"Tencent\QQ"), ("QQ", @"Tencent\QQNT", @"Tencent\QQNT"),
            ("WeCom", @"Tencent\WXWork", @"Tencent\WXWork"), ("LINE", "LINE", "LINE"),
            ("Telegram", "", "Telegram Desktop"), ("Zoom", "Zoom", "Zoom"), ("Spotify", "Spotify", "Spotify"),
            ("Teams", @"Microsoft\Teams", @"Microsoft\Teams"), ("VLC", @"Packages\VideoLAN.VLC_paz6r1rewnh0a", "vlc"),
            ("PotPlayer", @"Daum\PotPlayer", @"Daum\PotPlayer"), ("ChatGPT", "ChatGPT", "ChatGPT"),
            ("Codex", "Codex", "Codex"), ("Claude", "Claude", "Claude"), ("Cursor", "Programs\\cursor", "Cursor"),
            ("Windsurf", "Programs\\Windsurf", "Windsurf"), ("OpenCode", "opencode", "opencode"),
            ("LM Studio", "LM Studio", "LM Studio"), ("Ollama", "Ollama", ""),
            ("Lightroom", @"Adobe\Lightroom", @"Adobe\Lightroom"), ("Adobe Media Cache", @"Adobe\Common", @"Adobe\Common"),
            ("Photoshop", @"Adobe\Photoshop", @"Adobe\Photoshop"),
            ("Premiere Pro", @"Adobe\Premiere Pro", @"Adobe\Premiere Pro"),
            ("After Effects", @"Adobe\After Effects", @"Adobe\After Effects"),
            ("Adobe Media Encoder", @"Adobe\Media Encoder", @"Adobe\Media Encoder"),
            ("Illustrator", @"Adobe\Illustrator", @"Adobe\Illustrator"),
            ("CapCut", "CapCut", "CapCut"), ("Jianying", "JianyingPro", "JianyingPro"),
            ("DaVinci Resolve", @"Blackmagic Design\DaVinci Resolve", @"Blackmagic Design\DaVinci Resolve"),
            ("VS Code", "Programs\\Microsoft VS Code", "Code"), ("Visual Studio", @"Microsoft\VisualStudio", @"Microsoft\VisualStudio"),
            ("JetBrains", "JetBrains", "JetBrains"), ("npm", "npm-cache", "npm-cache"), ("pip", "pip", ""),
            ("NuGet", "NuGet", "NuGet"), ("Docker", "Docker", "Docker"),
            ("Steam", "Steam", "Steam"), ("Epic Games", "EpicGamesLauncher", ""),
            ("EA App", "Electronic Arts\\EA Desktop", ""), ("Battle.net", "Battle.net", "Battle.net"),
            ("Ubisoft Connect", "Ubisoft Game Launcher", "Ubisoft Game Launcher"),
            ("NVIDIA", "NVIDIA", "NVIDIA"), ("AMD", "AMD", "AMD"), ("Intel", "Intel", "Intel"),
            ("Microsoft Office", @"Microsoft\Office", @"Microsoft\Office"), ("WPS", "Kingsoft\\WPS Office", "Kingsoft\\office6")
        };
        foreach (var (name, local, roaming) in aliases)
        {
            if (local.Length > 0) Add(name, Path.Combine(RuleSet.Local, local), "App data");
            if (roaming.Length > 0) Add(name, Path.Combine(RuleSet.Roaming, roaming), "App data");
        }
        foreach (var (name, path) in new[] { ("Codex", ".codex"), ("Gradle", ".gradle"), ("Maven", ".m2"),
            ("NuGet", ".nuget"), ("Ollama", ".ollama"), ("LM Studio", ".lmstudio"), ("Conda", ".conda") })
            Add(name, Path.Combine(RuleSet.Profile, path), "App data");

        string documents = Native.KnownFolder("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
        foreach (var (name, directory) in new[] { ("WeChat", "WeChat Files"), ("WeChat", "xwechat_files"), ("QQ", "Tencent Files") })
            Add(name, Path.Combine(documents, directory), "Protected data");

        var detected = SpecialtyStorage.RegistryLocations().ToList();
        foreach (string setting in specialtyPaths ?? [])
            if (SpecialtyStorage.TryParseLocation(setting, out var location)) detected.Add(location);
        foreach (var path in detected)
            Add(path.App, path.Path, path.Evidence == "Application install location" ? "Program files" : "Protected data");

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var keys = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (string key in keys?.GetSubKeyNames() ?? [])
                {
                    using var entry = keys!.OpenSubKey(key);
                    if (entry?.GetValue("DisplayName") is not string label) continue;
                    string name = SpecialtyStorage.Canonical(label.Trim());
                    string? location = entry.GetValue("InstallLocation") as string;
                    if (string.IsNullOrWhiteSpace(location) && SpecialtyStorage.IsSpecialty(name))
                    {
                        string? icon = entry.GetValue("DisplayIcon") as string;
                        string? executable = icon?.Split(',')[0].Trim().Trim('"');
                        if (executable != null && Policy.LocalDrivePath(executable) && File.Exists(executable))
                            location = Path.GetDirectoryName(executable);
                    }
                    if (string.IsNullOrWhiteSpace(location)) continue;
                    string clean = location.Trim().Trim('"').TrimEnd('\\');
                    string publisher = entry.GetValue("Publisher") as string ?? "";
                    bool identified = publisher.Length > 0 && (entry.GetValue("SystemComponent") is not int component || component != 1) &&
                        !new[] { "Microsoft", "Intel", "NVIDIA", "AMD", "Realtek", "Broadcom", "Qualcomm" }
                            .Any(vendor => publisher.Contains(vendor, StringComparison.OrdinalIgnoreCase));
                    Add(name, clean, "Program files", entry.GetValue("DisplayVersion") as string ?? "", identified);
                    if (SpecialtyStorage.IsSpecialty(name) && SpecialtyStorage.ValidStorageRoot(clean))
                        detected.Add(new(name, clean, "Application install location"));
                }
            }
            catch (Exception error) when (Policy.FilesystemError(error)) { }
        }
        var index = new SoftwareIndex(values.ToArray());
        foreach (var location in detected)
        {
            if (index.locations.TryGetValue(location.Path, out var previous) && previous.App != location.App)
                index.locations[location.Path] = location with { App = "Shared software data" };
            else index.locations.TryAdd(location.Path, location);
        }
        foreach (var root in values.Where(x => x.Role == "Protected data" && SpecialtyStorage.IsSpecialty(x.Name) && Directory.Exists(x.Path)))
            index.locations.TryAdd(root.Path, new(root.Name, root.Path, "Default location"));
        return index;

        void Add(string name, string path, string role, string version = "", bool verifiedPublisher = false)
        {
            if (name.Length == 0 || !Policy.LocalDrivePath(path) || !Policy.Under(path, scanRoot) ||
                (role != "Protected data" && path[3..].Count(ch => ch == '\\') == 0) || Policy.Equal(path, RuleSet.Windows) ||
                Policy.Equal(path, RuleSet.Profile) || Policy.Equal(path, RuleSet.Local) || Policy.Equal(path, RuleSet.Roaming) ||
                Policy.Equal(path, documentsRoot) || Policy.Equal(path, RuleSet.ProgramData)) return;
            values.Add(new(name, path, role, version, verifiedPublisher));
        }
    }

    static readonly string documentsRoot = Native.KnownFolder("FDD39AD0-238F-46AF-ADB4-6C85480369C7");

    public static bool IsDeveloper(string name) => name is "Codex" or "Cursor" or "Windsurf" or "OpenCode" or "VS Code" or
        "Visual Studio" or "JetBrains" or "npm" or "pip" or "NuGet" or "Docker" or "Gradle" or "Maven" or "Conda";
}
