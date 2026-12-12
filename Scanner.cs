using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace Cleaner;

enum Kind { Video, Image, Audio, Document, Archive, Installer, Other }

sealed class Entry(string path, long size, DateTime modified, Kind kind, AccessLevel level,
    string group, bool downloaded, bool selected, Native.Fingerprint? identity, long? allocation = null,
    ulong fileId = 0, FileAttributes attributes = 0, DateTime created = default, bool hiddenPath = false,
    string? directory = null, ManualAccess manual = ManualAccess.Legacy) : INotifyPropertyChanged
{
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder { get; } = directory ?? System.IO.Path.GetDirectoryName(path)!;
    public string Extension => System.IO.Path.GetExtension(Path);
    public long Size { get; } = size;
    public long? Allocation { get; } = allocation;
    public ulong FileId { get; } = fileId;
    public FileAttributes Attributes { get; } = attributes;
    public DateTime Created { get; } = created;
    public bool HiddenPath { get; } = hiddenPath;
    public string AllocationText => Allocation is { } bytes ? Format.Bytes(bytes) : "—";
    public DateTime LocalCreated => Created.ToLocalTime();
    public string SizeText => Format.Bytes(Size);
    public DateTime Modified { get; } = modified;
    public DateTime LocalTime => Modified.ToLocalTime();
    public Kind Kind { get; } = kind;
    public AccessLevel Level { get; } = level;
    public string Group { get; } = group;
    public bool Downloaded { get; } = downloaded;
    public Native.Fingerprint? Identity { get; } = identity;
    public ManualAccess Manual { get; private set; } = manual != ManualAccess.Legacy ? manual : level switch
    {
        AccessLevel.Safe or AccessLevel.Cache or AccessLevel.Personal => ManualAccess.Ordinary,
        AccessLevel.Protected => ManualAccess.System,
        _ => ManualAccess.Unverified
    };
    public bool CanManualDelete => Identity is not null && Manual is ManualAccess.Ordinary or ManualAccess.HighRisk;
    public bool CanAutoClean => CanManualDelete && !RequiresRiskConfirmation && Level is AccessLevel.Safe or AccessLevel.Cache;
    public bool RequiresRiskConfirmation => Manual == ManualAccess.HighRisk;
    public bool CanSelect => CanManualDelete;
    public string Status => Words.Get(StatusKey);
    public string StatusKey => Manual switch
    {
        ManualAccess.Ordinary when Identity == null => "Identity unavailable",
        ManualAccess.Ordinary when DefaultSelected => "Verified safe files",
        ManualAccess.Ordinary => "Manual cleanup",
        ManualAccess.HighRisk when Identity != null => "High risk",
        ManualAccess.System => "Windows protection",
        ManualAccess.UserProtected => "User protected",
        ManualAccess.Link => "Protected link",
        ManualAccess.Attributes => "Protected attributes",
        ManualAccess.AccessDenied => "Access denied",
        ManualAccess.InUse => "File in use",
        ManualAccess.Identity or ManualAccess.HighRisk => "Identity unavailable",
        _ => "Windows safety unverified"
    };
    public string Icon => Kind switch
    {
        Kind.Video => "▶", Kind.Image => "▧", Kind.Audio => "♫", Kind.Document => "▤",
        Kind.Archive => "▣", Kind.Installer => "◇", _ => "▫"
    };
    public int Duplicate { get; set; }
    public string DuplicateText => Duplicate == 0 ? "" : Duplicate.ToString();
    public bool DefaultSelected { get; } = selected;
    bool isSelected = selected;
    public bool Selected
    {
        get => isSelected;
        set { if (isSelected != value) { isSelected = value && CanSelect; Changed(); } }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void BlockHardLink()
    {
        if (CanSelect) Manual = ManualAccess.Link;
    }

    void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

static class Format
{
    public static string Bytes(long bytes)
    {
        double n = bytes;
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        int i = 0;
        while (Math.Abs(n) >= 1024 && i < units.Length - 1) { n /= 1024; i++; }
        return $"{n:0.##} {units[i]}";
    }
}

sealed class Policy
{
    static readonly string WindowsTemp = Path.Combine(RuleSet.Windows, "Temp");
    public const FileAttributes Special = FileAttributes.ReparsePoint | FileAttributes.System |
        FileAttributes.Offline | FileAttributes.Encrypted | FileAttributes.ReadOnly;
    public readonly string Root;
    readonly string[] personal, protection, installed;
    public SoftwareIndex Software { get; }
    readonly Dictionary<string, Rule[]> ruleFolders;
    readonly int recursiveDepth;
    readonly Func<SoftwareIndex>? refreshSoftware;
    readonly ManualProtection? manualProtection;
    readonly Func<string, string[]> ownerProcesses;
    readonly RunningApps apps = new();
    string cachedFolder = "";
    Rule[] cachedRules = [];
    string cachedSoftwareFolder = "";
    bool cachedSoftwareProtection;

    public Policy(string root, string[] personal, string[] protection, IEnumerable<Rule> rules, SoftwareIndex? software = null,
        Func<SoftwareIndex>? refreshSoftware = null, ManualProtection? manualProtection = null,
        Func<string, string[]>? ownerProcesses = null)
    {
        Root = root;
        Software = software ?? new SoftwareIndex([]);
        this.refreshSoftware = refreshSoftware;
        this.manualProtection = manualProtection;
        this.ownerProcesses = ownerProcesses ?? SpecialtyStorage.Processes;
        installed = Software.InstalledPaths.ToArray();
        this.personal = personal.Where(LocalDrivePath).ToArray();
        this.protection = protection.Where(LocalDrivePath).ToArray();
        var localRules = rules.Where(r => Under(r.Folder, root)).ToArray();
        ruleFolders = localRules.GroupBy(r => r.Folder, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        recursiveDepth = localRules.Select(r => r.Depth).DefaultIfEmpty().Max();
    }

    public static Policy ForDrive(Settings settings, RuleSet? optional = null) => new(@"C:\",
        [Native.KnownFolder("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"),
         Native.KnownFolder("FDD39AD0-238F-46AF-ADB4-6C85480369C7"),
         Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B"),
         Native.KnownFolder("33E28130-4E1E-4676-835A-98395C3BC3BB"),
         Native.KnownFolder("18989B1D-99B5-455B-841C-AB7C74E4DDFC"),
         Native.KnownFolder("4BD8D571-6D19-48D3-BE97-422220080E43")],
        settings.Protected.Concat(settings.Excluded).Append(AppContext.BaseDirectory).ToArray(),
        RuleSet.BuiltIn(settings.DisabledRules).Rules.Concat(optional?.Rules ?? []), SoftwareIndex.Load(@"C:\", settings.SpecialtyPaths),
        () => SoftwareIndex.Load(@"C:\", settings.SpecialtyPaths), ManualProtection.Load());

    public static bool FilesystemError(Exception e) =>
        e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException;

    public static bool Equal(string a, string b) => a.AsSpan().TrimEnd('\\').Equals(b.AsSpan().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    public static bool Under(string path, string directory)
    {
        var parent = directory.AsSpan().TrimEnd('\\');
        return !parent.IsEmpty && path.Length > parent.Length + 1 && path[parent.Length] == '\\' &&
            path.AsSpan().StartsWith(parent, StringComparison.OrdinalIgnoreCase);
    }

    public static bool LocalDrivePath(string path)
    {
        if (path == null || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\') return false;
        if (path[3..].IndexOfAny([':', '/', '*', '?', '"', '<', '>', '|']) >= 0) return false;
        try
        {
            return Equal(path, Path.GetFullPath(path)) && path[3..].Split('\\').All(x =>
                x.Length == 0 || (!x.EndsWith('.') && !x.EndsWith(' ') && !x.Any(char.IsControl)));
        }
        catch (Exception e) when (FilesystemError(e)) { return false; }
    }

    internal static bool ProjectFile(string name) =>
        ProjectNames.Contains(name) || Path.GetExtension(name).ToLowerInvariant() is ".csproj" or ".sln" or ".slnx" or ".vcxproj";

    internal static bool EditorProjectFile(string name) =>
        name.Equals("draft_content.json", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("draft_meta_info.json", StringComparison.OrdinalIgnoreCase);

    static readonly HashSet<string> ProjectNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".hg", ".svn", "package.json", "Cargo.toml", "pyproject.toml", "CMakeLists.txt", "pom.xml",
        "Makefile", "go.mod", "build.gradle", "build.gradle.kts", "composer.json", "Gemfile", "draft_content.json", "draft_meta_info.json"
    };

    public static bool ProjectMarker(string directory) =>
        Directory.EnumerateFileSystemEntries(directory).Any(path => ProjectFile(Path.GetFileName(path)));

    static readonly HashSet<string> ProtectedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "AppData", "node_modules", "Windows", "Windows.old", "$WINDOWS.~BT", "Program Files", "Program Files (x86)",
        "ProgramData", "System Volume Information", "$Recycle.Bin", "Recovery", "Boot", "EFI", "OneDrive", "iCloudDrive",
        "Dropbox", "Google Drive", "SteamLibrary", "SteamApps", "Saved Games", "My Games", "WindowsApps",
        "Packages", "Game Saves", "WeChat Files", "xwechat_files", "Tencent Files", "Codex", "Claude", "GitHub",
        "bin", "obj", "Libraries", "Plugins", "Models", "llama", "Ollama", "ComfyUI", "Stable Diffusion",
        "Adobe Premiere Pro Auto-Save", "Adobe After Effects Auto-Save", "Autosave", "Auto Save", "QQ Files", "WeChat Data"
    };

    static bool ProtectedComponent(string name) => name.StartsWith('.') || ProtectedFolders.Contains(name);
    public bool InPersonal(string folder) => personal.Any(p => Under(folder, p) || Equal(folder, p));

    internal ManualAccess ManualFor(string path, string folder, string name, Kind kind, FileAttributes attributes,
        bool project, AccessLevel level, ManualProtection? current = null, string group = "")
    {
        if ((attributes & FileAttributes.ReparsePoint) != 0) return ManualAccess.Link;
        if (protection.Any(p => Under(path, p) || Equal(path, p))) return ManualAccess.UserProtected;
        if ((attributes & FileAttributes.System) != 0) return ManualAccess.System;
        if ((attributes & Special) != 0) return ManualAccess.Attributes;
        var guard = current ?? manualProtection;
        return guard == null ? ManualAccess.Legacy : guard.Evaluate(this, path, folder, name, kind, project,
            level is AccessLevel.Safe or AccessLevel.Cache, group);
    }

    internal ManualProtection? FreshManualProtection() => refreshSoftware == null ? manualProtection : ManualProtection.Load();

    public (AccessLevel Level, string Group, bool Selected) Classify(string path, FileAttributes attributes,
        DateTime modified, Kind kind, bool project, string? directory = null)
    {
        if (!Under(path, Root) || project ||
            (attributes & Special) != 0 || protection.Any(p => Under(path, p) || Equal(path, p)))
            return (AccessLevel.Protected, "", false);
        string folder = directory ?? Path.GetDirectoryName(path)!;
        string name = Path.GetFileName(path);
        var protectionLevel = PathProtection(path, name);
        if (protectionLevel == CleanupReason.AbsoluteProtection) return (AccessLevel.Protected, "", false);
        bool softwareProtected = protectionLevel == CleanupReason.SoftwareProtection || SoftwareProtected(folder);
        if (MatchRule(path, folder, name, modified, softwareProtected) is { } rule)
            return (rule.Level, rule.Name, rule.Default);
        if (softwareProtected) return (AccessLevel.Protected, "", false);
        if (path[Root.Length..].Split('\\').Any(ProtectedComponent) || (attributes & FileAttributes.Hidden) != 0)
            return (AccessLevel.Protected, "", false);
        if (kind != Kind.Other && InPersonal(folder) && LocalDrivePath(path))
        {
            if (installed.Any(root => Under(path, root))) return (AccessLevel.Protected, "", false);
            return (AccessLevel.Personal, "", false);
        }
        return (AccessLevel.Review, "", false);
    }

    bool SoftwareProtected(string folder)
    {
        if (!Equal(folder, cachedSoftwareFolder))
        {
            cachedSoftwareFolder = folder;
            cachedSoftwareProtection = Software.Protects(folder);
        }
        return cachedSoftwareProtection;
    }

    Rule[] RulesAt(string folder)
    {
        if (cachedFolder.Equals(folder, StringComparison.OrdinalIgnoreCase)) return cachedRules;
        var exact = (ruleFolders.GetValueOrDefault(folder) ?? []).Where(rule => rule.MinDepth == 0).ToArray();
        List<Rule>? inherited = null;
        string? parent = folder;
        for (int n = 1; n <= recursiveDepth && parent != null && Under(parent, Root); n++)
        {
            parent = Path.GetDirectoryName(parent);
            if (parent != null && ruleFolders.TryGetValue(parent, out var rules))
                foreach (var rule in rules)
                    if (rule.MinDepth <= n && rule.Depth >= n) (inherited ??= []).Add(rule);
        }
        cachedRules = inherited == null ? exact : exact.Concat(inherited).ToArray();
        cachedFolder = folder;
        return cachedRules;
    }

    Rule? MatchRule(string path, string folder, string name, DateTime modified, bool softwareProtected)
    {
        if (name.StartsWith('.')) return null;
        var here = RulesAt(folder);
        if (here.Length == 0) return null;
        bool protectedWindows = Under(path, RuleSet.Windows) && !(Equal(folder, WindowsTemp) || Under(folder, WindowsTemp));
        var age = DateTime.UtcNow - modified;
        Rule? winner = null, readOnly = null;
        bool excluded = false;
        foreach (var rule in here)
        {
            if (!RuleSet.MatchesMask(rule, name)) continue;
            if (RuleSet.IsExcluded(rule, folder, name))
            {
                excluded |= rule.Level is AccessLevel.Safe or AccessLevel.Cache;
                continue;
            }
            if (age < TimeSpan.FromDays(rule.Days)) continue;
            if (rule.Level == AccessLevel.Review)
            {
                if (!softwareProtected) readOnly ??= rule;
                continue;
            }
            if (protectedWindows || SensitiveInCache(name, rule) || !LocalDrivePath(path)) continue;
            if (rule.Owner.Length != 0 ? !Software.AllowsProtectedCache(folder, rule) : softwareProtected) continue;
            if (winner == null || winner.Default && !rule.Default) winner = rule;
        }
        return excluded ? readOnly : winner ?? readOnly;
    }

    public Rule? RuleFor(Entry file) => file.Group.Length == 0 ? null : MatchRule(file.Path, file.Folder, file.Name, file.Modified,
        PathProtection(file.Path, file.Name) == CleanupReason.SoftwareProtection || Software.Protects(file.Folder));
    public bool CanCleanRunningState(Entry file, bool fresh = false) => file.Level == AccessLevel.Personal ||
        RuleFor(file) is { } rule && apps.IsClosed(rule.Processes, fresh);

    internal bool CanManuallyCleanRunningState(Entry file)
    {
        if (RuleFor(file) is { Processes.Length: > 0 } rule && !apps.IsClosed(rule.Processes, fresh: true)) return false;
        var owner = Software.Locate(file.Folder);
        return owner == null || apps.IsClosed(ownerProcesses(owner.Name), fresh: true);
    }

    internal (CleanupReason Reason, string? Rule) Explain(Entry file, bool project, CleanupReason? identityFailure)
    {
        if ((file.Attributes & FileAttributes.ReparsePoint) != 0) return (CleanupReason.Link, null);
        if (project) return (CleanupReason.ProjectProtection, null);
        var pathProtection = PathProtection(file.Path, file.Name);
        if (pathProtection == CleanupReason.AbsoluteProtection || (file.Attributes & Special) != 0 ||
            protection.Any(path => Under(file.Path, path) || Equal(file.Path, path)))
            return (CleanupReason.AbsoluteProtection, null);
        if (identityFailure is { } failure) return (failure, file.Group);
        if (file.CanSelect && RuleFor(file) is { } match)
            return (apps.IsClosed(match.Processes) ? CleanupReason.Candidate : CleanupReason.Running, match.Name);
        var inFolder = RulesAt(file.Folder);
        if (pathProtection == CleanupReason.SoftwareProtection || SoftwareProtected(file.Folder))
            return (CleanupReason.SoftwareProtection, inFolder.FirstOrDefault(r => RuleSet.MatchesMask(r, file.Name))?.Name);
        if (file.Group.Length > 0) return (CleanupReason.Unverified, file.Group);
        foreach (var rule in inFolder)
        {
            if (!RuleSet.MatchesMask(rule, file.Name)) continue;
            if (RuleSet.IsExcluded(rule, file.Folder, file.Name)) return (CleanupReason.Excluded, rule.Name);
            if (DateTime.UtcNow - file.Modified < TimeSpan.FromDays(rule.Days)) return (CleanupReason.TooRecent, rule.Name);
            return (CleanupReason.Unverified, rule.Name);
        }
        if (inFolder.Length > 0) return (CleanupReason.WrongFileType, inFolder[0].Name);
        for (string? folder = file.Folder; folder != null && Under(folder, Root); folder = Path.GetDirectoryName(folder))
            if (ruleFolders.TryGetValue(folder, out var rules) && rules.FirstOrDefault(r => RuleSet.MatchesMask(r, file.Name)) is { } rule)
                return (CleanupReason.TooDeep, rule.Name);
        return (ruleFolders.Count == 0 ? CleanupReason.Unmatched : CleanupReason.OutsideRulePath, null);
    }

    static readonly HashSet<string> AlwaysProtected = new(StringComparer.OrdinalIgnoreCase)
    {
        "snkwzQD", ".git", ".svn", ".hg", ".codex", ".claude", ".ssh", "Skills", "ChatHistory", "ChatHistoryData",
        "WeChat Files", "xwechat_files", "Weixin Files", "Tencent Files", "QQ Files", "QQNT Files",
        "MsgAttach", "Msg", "tdata", "Workspace", "Workspaces", "Repos", "db_storage", "nt_db", "com.lveditor.draft",
        "Local Storage", "Session Storage", "Service Worker", "IndexedDB", "Login Data", "Cookies", "LocalState",
        "DriverStore", "WinSxS", "Installer", "System32", "SysWOW64", "SoftwareDistribution", "SystemResources",
        "WindowsApps", "Windows.old", "Recovery", "Boot", "EFI", "Saved Games", "SaveGames", "Game Saves", "steamapps",
        "node_modules", ".venv", "models", "drafts", "autosave", "auto-save"
    };

    static readonly HashSet<string> SoftwareDataComponents = new(StringComparer.OrdinalIgnoreCase)
    {
        "WeChat Files", "xwechat_files", "Weixin Files", "Tencent Files", "QQ Files", "QQNT Files"
    };

    static CleanupReason PathProtection(string path, string name)
    {
        if (name.Equals("AGENTS.md", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith(".env", StringComparison.OrdinalIgnoreCase)) return CleanupReason.AbsoluteProtection;
        var remaining = path.AsSpan(3);
        var protectedNames = AlwaysProtected.GetAlternateLookup<ReadOnlySpan<char>>();
        var softwareNames = SoftwareDataComponents.GetAlternateLookup<ReadOnlySpan<char>>();
        var protectionLevel = CleanupReason.Unmatched;
        foreach (var segment in remaining.Split('\\'))
        {
            var component = remaining[segment];
            if (!protectedNames.Contains(component)) continue;
            if (!softwareNames.Contains(component)) return CleanupReason.AbsoluteProtection;
            protectionLevel = CleanupReason.SoftwareProtection;
        }
        return protectionLevel;
    }

    static readonly System.Text.RegularExpressions.Regex BrowserCacheName = new(
        @"^(index|the-real-index|data_[0-9]+|f_[0-9a-f]{6}|[0-9a-f]{16}_[0-9]+|[0-9a-f]{40})$",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static readonly System.Text.RegularExpressions.Regex EditorLog = new(
        @"^(vedetector|veapptray)_[0-9]{4}-[0-9]{2}-[0-9]{2}t[0-9]{2}-[0-9]{2}-[0-9]{2}\.log$",
        System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    static bool SensitiveInCache(string file, Rule rule)
    {
        string name = file.ToLowerInvariant();
        if (rule.Family == "WeixinLog")
            return name.Length != 16 || !name.AsSpan(3, 8).ToString().All(char.IsAsciiDigit);
        if (rule.Family == "EditorDiagnostic")
            return !EditorLog.IsMatch(name);
        if (rule.Family is "Chromium" or "Firefox" ||
            rule.Name is "Chrome" or "Edge" or "Brave" or "Opera" or "Discord" or "VS Code" or "Firefox")
            return !BrowserCacheName.IsMatch(name);
        if (name is "preferences" or "local state" or "bookmarks" or "login data" or "cookies" or "history" or "lock" ||
            name.StartsWith("manifest-") || name is "current" or "credentials" || name.EndsWith("-journal")) return true;
        string ext = Path.GetExtension(name);
        return (ext is ".db" or ".sqlite" or ".sqlite3" or ".ldb" or ".json" or ".xml" or ".ini" or ".exe" or ".dll" or
            ".key" or ".pem" or ".docx" or ".pdf" or ".jpg" or ".mp4" or ".psd" or ".aep" or ".prproj" or ".gguf"
            or ".safetensors" or ".toml" or ".kdbx" or ".vhdx" or ".config") && rule.Name != "Thumbnails";
    }

    public bool Recheck(Entry file, Native.Snapshot current)
    {
        if (file.Identity != current.Identity || file.Size != current.Size || file.Modified != current.Modified ||
            current.Links != 1 || (current.Attributes & FileAttributes.Directory) != 0) return false;
        for (string? folder = file.Folder; folder != null && Under(folder, Root); folder = Path.GetDirectoryName(folder))
            if (ProjectMarker(folder)) return false;
        var result = Classify(file.Path, current.Attributes, current.Modified, file.Kind, project: false, file.Folder);
        if (result.Level != file.Level || result.Group != file.Group) return false;
        if (refreshSoftware == null || RuleFor(file) is not { Owner.Length: > 0 } rule) return true;
        var currentSoftware = refreshSoftware();
        for (string? folder = file.Folder; folder != null && Under(folder, Root); folder = Path.GetDirectoryName(folder))
            currentSoftware.Observe(folder, project: false);
        return currentSoftware.AllowsProtectedCache(file.Folder, rule);
    }

    public bool RecheckManual(Entry file, Native.Snapshot current, bool riskConfirmed, ManualProtection? guard)
    {
        if (!Under(file.Path, Root) || !LocalDrivePath(file.Path) || file.Identity != current.Identity ||
            file.Size != current.Size || file.Modified != current.Modified || current.Links != 1 ||
            (current.Attributes & FileAttributes.Directory) != 0) return false;
        bool project = false;
        for (string? folder = file.Folder; !project && folder != null && Under(folder, Root); folder = Path.GetDirectoryName(folder))
            project = ProjectMarker(folder);
        var classification = Classify(file.Path, current.Attributes, current.Modified, file.Kind, project, file.Folder);
        var access = ManualFor(file.Path, file.Folder, file.Name, file.Kind, current.Attributes, project,
            classification.Level, guard, classification.Group);
        return access == ManualAccess.Ordinary || access == ManualAccess.HighRisk && riskConfirmed ||
            access == ManualAccess.Legacy && Recheck(file, current);
    }
}

sealed record ScanResult(List<Entry> Files, int Skipped, int Denied = 0, int Linked = 0,
    int Excluded = 0, int FallbackFolders = 0, string Scope = @"C:\", string? RefreshedScope = null);

static class Scanner
{
    static readonly Dictionary<string, Kind> Extensions = new()
    {
        ["mp4 mkv avi mov wmv flv webm ts m4v mpg mpeg"] = Kind.Video,
        ["jpg jpeg png webp bmp gif heic heif tiff tif raw dng avif"] = Kind.Image,
        ["mp3 wav flac aac m4a ogg wma opus aiff"] = Kind.Audio,
        ["pdf doc docx xls xlsx ppt pptx txt rtf odt ods odp epub csv"] = Kind.Document,
        ["zip rar 7z tar gz tgz bz2 xz cab"] = Kind.Archive,
        ["exe msi msix appx appxbundle msixbundle"] = Kind.Installer
    };
    static readonly Dictionary<string, Kind> Types = Extensions.SelectMany(pair =>
        pair.Key.Split(' ').Select(ext => KeyValuePair.Create("." + ext, pair.Value)))
        .ToDictionary(StringComparer.OrdinalIgnoreCase);

    public static Kind Classify(string path) => Types.GetValueOrDefault(Path.GetExtension(path), Kind.Other);
    public static IEnumerable<string> ExtensionsFor(Kind kind) => Types.Where(x => x.Value == kind).Select(x => x.Key);

    public static ScanResult Scan(Policy policy, string[] exclusions, CancellationToken token,
        Action<int>? progress = null, string? scope = null, CleanupDiagnostics? diagnostics = null)
    {
        token.ThrowIfCancellationRequested();
        scope ??= policy.Root;
        if (!Policy.LocalDrivePath(scope) || !(Policy.Equal(scope, policy.Root) || Policy.Under(scope, policy.Root)))
            throw new ArgumentException("Scan scope must be a local directory within C:.");
        if (RuleSet.HasLinks(scope)) throw new IOException("The requested scan path includes a directory link.");

        using var reader = new Native.DirectoryReader();
        var result = new List<Entry>();
        var items = new List<Native.DirectoryEntry>();
        var pending = new Stack<(string Folder, bool Project, bool Hidden)>();
        bool ancestorProject = false, ancestorHidden = false;
        for (var parent = Path.GetDirectoryName(scope); parent != null && Policy.Under(parent, policy.Root);
            parent = Path.GetDirectoryName(parent))
        {
            ancestorProject |= Policy.ProjectMarker(parent);
            ancestorHidden |= (File.GetAttributes(parent) & FileAttributes.Hidden) != 0;
        }
        pending.Push((scope, ancestorProject, ancestorHidden ||
            scope.Length > 3 && (File.GetAttributes(scope) & FileAttributes.Hidden) != 0));
        int skipped = 0, denied = 0, linked = 0, excluded = 0;
        string downloads = Native.KnownFolder("374DE290-123F-4565-9164-39C4925E467B");
        while (pending.TryPop(out var next))
        {
            token.ThrowIfCancellationRequested();
            if (exclusions.Any(p => Policy.Under(next.Folder, p) || Policy.Equal(next.Folder, p)))
            {
                ++excluded;
                if (diagnostics?.Scope(policy, next.Folder) is { } area)
                    diagnostics.Add(area, null, CleanupReason.Excluded, 0, directory: true);
                continue;
            }
            try
            {
                reader.Read(next.Folder, items, token);
                bool editorProject = items.Any(item => Policy.EditorProjectFile(item.Name));
                policy.Software.Observe(next.Folder, editorProject);
                bool project = next.Project || editorProject || items.Any(item => Policy.ProjectFile(item.Name));
                string? diagnosticScope = diagnostics?.Scope(policy, next.Folder);
                foreach (var item in items)
                {
                    token.ThrowIfCancellationRequested();
                    string path = Path.Combine(next.Folder, item.Name);
                    var attributes = item.Attributes;
                    bool link = (attributes & FileAttributes.ReparsePoint) != 0;
                    bool hidden = next.Hidden || (attributes & FileAttributes.Hidden) != 0;
                    if (link) { ++linked; ++skipped; }
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        if (!link) pending.Push((path, project, hidden));
                        else if (diagnosticScope != null) diagnostics!.Add(diagnosticScope, null, CleanupReason.Link, 0, directory: true);
                        continue;
                    }

                    Kind kind = Classify(path);
                    var (level, group, selected) = policy.Classify(path, attributes, item.Modified, kind, project, next.Folder);
                    var manual = policy.ManualFor(path, next.Folder, item.Name, kind, attributes, project, level, group: group);
                    Native.Fingerprint? identity = null;
                    CleanupReason? identityFailure = null;
                    long? allocation = item.Allocation;
                    if (!link && (attributes & (FileAttributes.Compressed | FileAttributes.SparseFile)) != 0)
                        allocation = Native.CompressedBytes(path);
                    if (manual is ManualAccess.Ordinary or ManualAccess.HighRisk &&
                        level is not (AccessLevel.Safe or AccessLevel.Cache or AccessLevel.Personal) &&
                        item.FileId != 0 && item.Created != DateTime.MinValue)
                    {
                        // Use the metadata already returned by directory enumeration. Cleanup still requires the exclusive handle.
                        identity = new(reader.Volume, item.FileId, item.Created.ToFileTimeUtc());
                    }
                    else if (manual is ManualAccess.Ordinary or ManualAccess.HighRisk ||
                        manual == ManualAccess.Legacy && level is AccessLevel.Personal or AccessLevel.Safe or AccessLevel.Cache)
                    {
                        uint access = Native.ReadAttributes;
                        using var handle = Native.Open(path, access, Native.ShareAll);
                        int openError = handle.IsInvalid ? System.Runtime.InteropServices.Marshal.GetLastPInvokeError() : 0;
                        bool opened = Native.TrySnapshot(handle, out var snapshot);
                        if (opened && snapshot.Links == 1 &&
                            (snapshot.Attributes & Policy.Special) == 0 && snapshot.Size == item.Size &&
                            snapshot.Modified == item.Modified)
                        {
                            identity = snapshot.Identity;
                            if (allocation == null && (attributes & (FileAttributes.Compressed | FileAttributes.SparseFile)) == 0)
                                allocation = Native.AllocationBytes(handle);
                        }
                        else
                        {
                            identityFailure = !opened ? CleanupDiagnostics.OpenFailure(openError) : snapshot.Links != 1 ? CleanupReason.Link :
                                CleanupReason.IdentityChanged;
                            manual = identityFailure switch
                            {
                                CleanupReason.Link => ManualAccess.Link,
                                CleanupReason.AccessDenied => ManualAccess.AccessDenied,
                                CleanupReason.InUse => ManualAccess.InUse,
                                _ => ManualAccess.Identity
                            };
                        }
                    }
                    var entry = new Entry(path, item.Size, item.Modified, kind, level, group, Policy.Under(path, downloads),
                        selected && identity != null, identity, allocation, item.FileId, attributes, item.Created, hidden, next.Folder, manual);
                    result.Add(entry);
                    if (diagnosticScope != null)
                    {
                        var reason = policy.Explain(entry, project, identityFailure);
                        diagnostics!.Add(diagnosticScope, reason.Rule, reason.Reason, entry.Size);
                    }
                    if ((result.Count & 8191) == 0) progress?.Invoke(result.Count);
                }
            }
            catch (Exception e) when (Policy.FilesystemError(e) || e is System.ComponentModel.Win32Exception)
            {
                ++skipped;
                if (e is UnauthorizedAccessException or System.ComponentModel.Win32Exception { NativeErrorCode: 5 })
                {
                    ++denied;
                    if (diagnostics?.Scope(policy, next.Folder) is { } area)
                        diagnostics.Add(area, null, CleanupReason.AccessDenied, 0, directory: true);
                }
            }
        }
        progress?.Invoke(result.Count);
        return new(result, skipped, denied, linked, excluded, reader.Fallbacks, scope);
    }
}
