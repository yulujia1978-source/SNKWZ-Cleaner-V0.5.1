using System.IO;

namespace Cleaner;

sealed record SpaceRow(string Name, string Path, SpaceUsage Usage, string Note = "")
{
    public long Bytes => Usage.Allocated;
    public long Logical => Usage.Logical;
    public string Disk => Usage.Measured == 0 ? "—" : Format.Bytes(Usage.Allocated);
    public string FileSize => Format.Bytes(Logical);
    public string Count => Usage.Files.ToString("N0");
}

readonly record struct SpaceUsage(long Logical, long Allocated, int Files, int Measured)
{
    public SpaceUsage Add(Entry entry) => new(Logical + entry.Size, Allocated + entry.Allocation.GetValueOrDefault(),
        Files + 1, Measured + (entry.Allocation.HasValue ? 1 : 0));
    public SpaceUsage Add(SpaceUsage direct) =>
        new(Logical + direct.Logical, Allocated + direct.Allocated, Files + direct.Files, Measured + direct.Measured);
}

sealed class SpaceReport
{
    static readonly string Programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static readonly string ProgramsX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    public static readonly SpaceReport Empty = new();
    public SpaceUsage Total { get; private set; }
    public int HardLinkAliases { get; private set; }
    public int CloudOrLinkedFiles { get; private set; }
    public SpaceUsage LargeUsage { get; private set; }
    public Dictionary<string, SpaceUsage> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> Categories { get; } = new();
    public Dictionary<string, SpaceUsage> Types { get; } = new();
    public Dictionary<string, SpaceUsage> ManualUsage { get; } = new();
    public Dictionary<string, SpaceUsage> Users { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> Hidden { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> Caches { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> ProgramsUsage { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> ProgramCache { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> ProgramDeep { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> ProgramProtected { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceUsage> ProgramMedia { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, Dictionary<SpecialtyItem, SpaceUsage>> SpecialtyGroups { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<(string App, string Category), List<Entry>> SpecialtyFiles { get; } = [];
    public Dictionary<string, Dictionary<string, SpaceRow>> ProgramFolders { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SpaceRow> Clues { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SpaceRow> Large { get; private set; } = [];
    public ILookup<string, string> Children { get; private set; } = Array.Empty<string>().ToLookup(_ => "");
    public ScanResult? Scan { get; private set; }

    public static SpaceReport Build(ScanResult scan, SoftwareIndex software, CancellationToken token)
    {
        var report = new SpaceReport { Scan = scan };
        var firstLinks = new Dictionary<ulong, Entry>(scan.Files.Count);
        foreach (Entry entry in scan.Files)
        {
            token.ThrowIfCancellationRequested();
            if (entry.FileId == 0) continue;
            if (firstLinks.TryAdd(entry.FileId, entry)) continue;
            Entry prior = firstLinks[entry.FileId];
            prior.BlockHardLink();
            entry.BlockHardLink();
            if (LinkPriority(entry) > LinkPriority(prior)) firstLinks[entry.FileId] = entry;
        }

        var owners = new Dictionary<string, SoftwareRoot?>(StringComparer.OrdinalIgnoreCase);
        var largeFiles = new PriorityQueue<Entry, long>();
        foreach (Entry entry in scan.Files)
        {
            token.ThrowIfCancellationRequested();
            if (entry.FileId != 0 && !ReferenceEquals(firstLinks[entry.FileId], entry))
            {
                report.HardLinkAliases++;
                continue;
            }

            string folder = entry.Folder;
            SoftwareRoot? owner = FindOwner(folder);
            string category = Category(entry, owner);
            report.Total = report.Total.Add(entry);
            Add(report.Categories, category, entry);
            Add(report.Types, entry.Kind.ToString(), entry);
            Add(report.ManualUsage, entry.StatusKey, entry);
            if ((entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                report.CloudOrLinkedFiles++;
            if (entry.Level == AccessLevel.Cache) Add(report.Caches, entry.Group, entry);
            if (entry.HiddenPath) Add(report.Hidden, folder, entry);
            if (Policy.Under(folder, @"C:\Users"))
            {
                int end = folder.IndexOf('\\', 9);
                Add(report.Users, end == -1 ? folder : folder[..end], entry);
            }

            Add(report.Folders, folder, entry);

            if (owner is not null)
            {
                Add(report.ProgramsUsage, owner.Name, entry);
                if (entry.CanAutoClean)
                    Add(entry.DefaultSelected ? report.ProgramCache : report.ProgramDeep, owner.Name, entry);
                else if (!entry.CanManualDelete) Add(report.ProgramProtected, owner.Name, entry);
                if (SpecialtyStorage.IsSpecialty(owner.Name))
                {
                    var item = SpecialtyStorage.Describe(entry, owner);
                    if (!report.SpecialtyGroups.TryGetValue(owner.Name, out var group))
                        report.SpecialtyGroups[owner.Name] = group = new();
                    group[item] = group.GetValueOrDefault(item).Add(entry);
                    var categoryKey = (owner.Name, item.Category);
                    if (!report.SpecialtyFiles.TryGetValue(categoryKey, out var categoryFiles))
                        report.SpecialtyFiles[categoryKey] = categoryFiles = [];
                    categoryFiles.Add(entry);
                    if (item.Category is "Chat videos" or "Chat images" or "Received files" or "Voice attachments" or
                        "Editor exports" or "Editor source or output media" or "Editor projects and drafts")
                        Add(report.ProgramMedia, owner.Name, entry);
                }
                if (!report.ProgramFolders.TryGetValue(owner.Name, out var app))
                {
                    app = new(StringComparer.OrdinalIgnoreCase);
                    report.ProgramFolders.Add(owner.Name, app);
                }
                string key = owner.Path;
                if (Policy.Under(folder, owner.Path))
                {
                    int childEnd = folder.IndexOf('\\', owner.Path.Length + 1);
                    key = childEnd == -1 ? folder : folder[..childEnd];
                }
                string note = entry.Level is AccessLevel.Cache or AccessLevel.Safe ? "Includes reviewed cache" : owner.Role;
                if (app.TryGetValue(key, out var row))
                    app[key] = row with { Usage = row.Usage.Add(entry), Note = note == "Includes reviewed cache" ? note : row.Note };
                else app[key] = new(Path.GetFileName(key), key, new SpaceUsage().Add(entry), note);
                if (owner.Name == "Discord" && Path.GetFileName(key).StartsWith("app-", StringComparison.OrdinalIgnoreCase) &&
                    Version.TryParse(Path.GetFileName(key)[4..], out _))
                    Clue(key, key, entry, "Version folder; check active version and rollback use");
            }

            if (entry.Level == AccessLevel.Review && owner == null)
            {
                if (entry.Size >= 100L * 1024 * 1024) Clue(folder, folder, entry, "Contains unknown large files");
                else if (entry.Modified < DateTime.UtcNow.AddDays(-60) &&
                    entry.Extension.Equals(".log", StringComparison.OrdinalIgnoreCase))
                    Clue(folder + "|log", folder, entry, "Logs older than 60 days");
            }

            if (entry.Size >= 100L * 1024 * 1024) report.LargeUsage = report.LargeUsage.Add(entry);
            if (largeFiles.Count < 200) largeFiles.Enqueue(entry, entry.Size);
            else if (largeFiles.TryPeek(out _, out long smallest) && entry.Size > smallest)
                largeFiles.EnqueueDequeue(entry, entry.Size);
        }

        foreach (var (folder, direct) in report.Folders.ToArray())
        {
            token.ThrowIfCancellationRequested();
            if (Policy.Equal(folder, scan.Scope)) continue;
            for (string? parent = Path.GetDirectoryName(folder);
                parent != null && (Policy.Under(parent, scan.Scope) || Policy.Equal(parent, scan.Scope));
                parent = Path.GetDirectoryName(parent))
                report.Folders[parent] = report.Folders.GetValueOrDefault(parent).Add(direct);
        }
        foreach (var (app, folders) in report.ProgramFolders)
        {
            if (software.HasInstallEvidence(app)) continue;
            foreach (SpaceRow folder in folders.Values.Where(row => row.Note == "App data" && row.Bytes >= 100L * 1024 * 1024))
                report.Clues.TryAdd(folder.Path, folder with { Name = app, Note = "App data without a matching install path" });
        }

        report.Large = largeFiles.UnorderedItems.OrderByDescending(x => x.Priority)
            .Select(x => new SpaceRow(x.Element.Name, x.Element.Path, new SpaceUsage().Add(x.Element))).ToList();
        report.Children = report.Folders.Keys.Where(p => !Policy.Equal(p, scan.Scope))
            .ToLookup(p => Path.GetDirectoryName(p) ?? "", StringComparer.OrdinalIgnoreCase);
        return report;

        SoftwareRoot? FindOwner(string directory)
        {
            if (owners.TryGetValue(directory, out var known)) return known;
            var direct = software.Find(directory);
            if (direct == null && Path.GetDirectoryName(directory) is { } parent) direct = FindOwner(parent);
            owners[directory] = direct;
            return direct;
        }
        void Clue(string key, string path, Entry entry, string note)
        {
            if (report.Clues.TryGetValue(key, out var row)) report.Clues[key] = row with { Usage = row.Usage.Add(entry) };
            else report.Clues[key] = new(Path.GetFileName(path), path, new SpaceUsage().Add(entry), note);
        }
    }

    static int LinkPriority(Entry entry) => Policy.Under(entry.Path, RuleSet.Windows) ? 3
        : Policy.Under(entry.Path, Programs) || Policy.Under(entry.Path, ProgramsX86) ? 2
        : entry.Level == AccessLevel.Protected ? 1 : 0;

    static string Category(Entry entry, SoftwareRoot? owner)
    {
        string path = entry.Path;
        if (Policy.Under(path, @"C:\$Recycle.Bin")) return "Recycle Bin";
        if (Policy.Under(path, @"C:\System Volume Information") || Policy.Under(path, @"C:\Recovery") ||
            Policy.Under(path, @"C:\EFI") || Policy.Under(path, @"C:\Boot") ||
            Policy.Equal(entry.Folder, @"C:\") && entry.Name.ToLowerInvariant() is "pagefile.sys" or "hiberfil.sys" or "swapfile.sys")
            return "System reserved files";
        if (entry.Level == AccessLevel.Cache) return "App cache usage";
        if (entry.Level == AccessLevel.Safe) return "Reviewed temporary files";
        if (Policy.Under(path, RuleSet.Windows) || Policy.Under(path, @"C:\Windows.old")) return "Windows system";
        if (path.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase)) return "Game files";
        if (owner != null)
        {
            if (SoftwareIndex.IsDeveloper(owner.Name)) return "Development data";
            return owner.Role == "Program files" ? "Installed apps" : "App data";
        }
        if (Policy.Under(path, Programs) || Policy.Under(path, ProgramsX86)) return "Installed apps";
        if (entry.Downloaded) return "Downloads";
        if (entry.Level == AccessLevel.Personal) return entry.Kind.ToString();
        return "Unclassified files";
    }

    static void Add(Dictionary<string, SpaceUsage> target, string key, Entry entry) =>
        target[key] = target.GetValueOrDefault(key).Add(entry);
}
