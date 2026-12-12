using System.Diagnostics;
using System.IO;

namespace Cleaner;

static class RuleSafetyTests
{
    public static string Verify()
    {
        string root = Path.Combine(Path.GetTempPath(), "SNKWZ-rules-" + Guid.NewGuid().ToString("N"));
        var folders = new List<string>();
        var created = new List<string>();
        Directory.CreateDirectory(root);
        folders.Add(root);
        try
        {
            var catalog = RuleSet.BuiltIn(resolve: false);
            var targets = new List<Rule>();
            var expected = new List<(string Path, Rule Rule)>();
            for (int i = 0; i < catalog.Rules.Length; i++)
            {
                Rule original = catalog.Rules[i];
                string directory = Folder(root, $"r{i:D3}");
                var local = original with { Folder = directory, Exclusions = [], Processes = [] };
                targets.Add(local);
                string matchFolder = local.Depth > 0 ? Folder(directory, "cache-subdir") : directory;
                string mask = local.Masks.First();
                string sample = local.Family == "WeixinLog" ? "mm_20250123.xlog" :
                    local.Family == "EditorDiagnostic" ? "VeDetector_2025-01-23T14-03-02.log" : local.Family is "Chromium" or "Firefox" ||
                    local.Name is "Chrome" or "Edge" or "Brave" or "Opera" or "Discord" or "VS Code" or "Firefox"
                    ? "f_001afe"
                    : mask == "*" ? "sample.bin" : mask.Replace("*", "sample").Replace("?", "a");
                string accepted = FileAt(matchFolder, sample);
                expected.Add((accepted, local));

                foreach (string guarded in new[] { "AGENTS.md", "history.sqlite", "Cookies", "project.aep", "movie.mp4", ".env" })
                    FileAt(directory, guarded);
            }

            string excludedRoot = Folder(root, "excluded-case");
            string excludedSub = Folder(excludedRoot, "Support");
            string outside = Folder(Folder(Folder(excludedRoot, "level-1"), "level-2"), "level-3");
            string protectedSub = Folder(excludedRoot, "snkwzQD");
            string excludedLog = FileAt(excludedSub, "support.log");
            string tooDeep = FileAt(outside, "trace.log");
            string workspace = FileAt(protectedSub, "trace.log");
            string excludedName = FileAt(excludedRoot, "keep.log");
            string recentFile = FileAt(excludedRoot, "recent.log");
            File.SetLastWriteTimeUtc(recentFile, DateTime.UtcNow);
            var localIni = """
                ; Version=0.3
                [Bounded test]
                DetectFile=%LocalAppData%\excluded-case
                FileKey1=%LocalAppData%\excluded-case|*.log|RECURSE
                ExcludeKey1=PATH|%LocalAppData%\excluded-case\Support|*
                ExcludeKey2=FILE|%LocalAppData%\excluded-case|keep.log
                MaxDepth=2
                MinAge=14
                Default=0
                Level=Safe
                """;
            var bases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["LocalAppData"] = root };
            targets.AddRange(RuleSet.Parse(localIni, trusted: true, roots: bases).Rules);
            var profileRoot = Folder(root, "profiles");
            Folder(Folder(profileRoot, "Default"), "Cache");
            Folder(Folder(profileRoot, "Profile 2"), "Cache");
            Folder(Folder(profileRoot, "Local Storage"), "Cache");
            var profiles = RuleSet.Parse("""
                ; Version=0.3
                [Profile test]
                DetectFile=%LocalAppData%\profiles
                Detect=HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer
                FileKey1=%LocalAppData%\profiles\{Chromium}\Cache|*.bin
                MinAge=4
                Default=0
                Level=Cache
                """, trusted: true, roots: bases);
            Check(profiles.Rules.Length == 2 && profiles.Rules.All(r => !r.Folder.Contains("Local Storage")),
                "Profile matching left the recognized configuration scope");
            var external = RuleSet.Parse(localIni, roots: bases);
            Check(external.Rules.All(r => !r.Default && r.Level == AccessLevel.Review), "External rule promotion");
            foreach (string unsafeLine in new[] { "Command=arbitrary", "RegKey1=HKCU\\Software\\Test", "ExcludeKey3=UNKNOWN|%LocalAppData%\\excluded-case|*", "FileKey9=%LocalAppData%\\excluded-case|*|REMOVESELF" })
            {
                bool rejected = false;
                try { RuleSet.Parse(localIni + Environment.NewLine + unsafeLine, roots: bases); }
                catch (FormatException) { rejected = true; }
                Check(rejected, $"Unsupported directive accepted: {unsafeLine}");
            }

            string runningFolder = Folder(root, "running-case");
            using var process = Process.GetCurrentProcess();
            targets.Add(new("Guarded process fixture", runningFolder, ["*.log"], 7, false,
                AccessLevel.Safe, Processes: [process.ProcessName]));
            string runningFile = FileAt(runningFolder, "trace.log");

            string temp = Folder(root, "Temp");
            string nested = Folder(temp, "nested");
            string low = Folder(temp, "Low");
            var tempPack = RuleSet.BuiltInPacks().Single(text => text.Contains("[User Temp nested temporary files]"));
            var tempBases = new Dictionary<string, string>(bases, StringComparer.OrdinalIgnoreCase) { ["WinDir"] = root };
            var tempCatalog = RuleSet.Parse(tempPack, trusted: true, resolve: false, roots: tempBases);
            var tempRule = tempCatalog.Rules.Single(r => r.Name == "User Temp nested temporary files");
            string oldTemp = FileAt(nested, "old.tmp");
            string excludedTemp = FileAt(low, "old.tmp");
            string rootTemp = FileAt(temp, "old.tmp");
            string beyond = FileAt(Folder(Folder(nested, "next"), "deeper"), "old.tmp");
            var actualTempPolicy = new Policy(root, [], [], [tempRule]);
            var actualTempScan = Scanner.Scan(actualTempPolicy, [], CancellationToken.None).Files.ToDictionary(e => e.Path);
            Check(actualTempScan[oldTemp].CanSelect && !actualTempScan[oldTemp].DefaultSelected &&
                new[] { excludedTemp, rootTemp, beyond }.All(path => !actualTempScan[path].CanSelect),
                "Original Temp excludes and depth boundaries");
            var conflicting = new Policy(root, [], [], [tempRule with { Default = true, Name = "Fixture A" }, tempRule]);
            Check(!conflicting.Classify(oldTemp, FileAttributes.Normal, DateTime.UtcNow.AddDays(-90), Kind.Other, false).Selected,
                "Overlapping opt-in target must not become default");

            var policy = new Policy(root, [], [], targets);
            var scan = Scanner.Scan(policy, [], CancellationToken.None).Files.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
            foreach (string path in new[] { excludedLog, excludedName, tooDeep, workspace, recentFile })
                Check(!scan[path].CanSelect, $"Excluded, out-of-scope, protected or recent path: {path[root.Length..]}");
            var diagnostic = new CleanupDiagnostics();
            Check(!Cleanup.TryApply(policy, scan[runningFile], null, out _, out _, diagnostics: diagnostic) &&
                File.Exists(runningFile) && diagnostic.Report().Contains("Running"), "Running process was not blocked or counted");
            using (var hold = File.Open(oldTemp, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check(!Cleanup.TryApply(actualTempPolicy, actualTempScan[oldTemp], null, out _, out _, diagnostics: diagnostic) &&
                    diagnostic.Report().Contains("InUse"), "In-use file was not counted");
            var positivePaths = expected.Select(x => x.Path).Append(runningFile).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Check(scan.Values.Where(e => !positivePaths.Contains(e.Path)).All(e => !e.CanSelect), "Protected samples were matched");

            var executableGroups = new HashSet<string>();
            int deleted = 0;
            long logical = 0;
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            long before = drive.AvailableFreeSpace;
            foreach (var (path, rule) in expected)
            {
                Entry entry = scan[path];
                Check(entry.Group == rule.Name && entry.DefaultSelected == rule.Default, $"Unexpected recognition for {rule.Name}");
                if (rule.Level == AccessLevel.Review)
                {
                    Check(!entry.CanSelect && File.Exists(path), $"Review-only target enabled: {rule.Name}");
                    continue;
                }
                bool success = Cleanup.TryApply(policy, entry, null, out string reason);
                Check(success && !File.Exists(path), $"Isolated cleanup failed for {rule.Name}: {reason}");
                executableGroups.Add(rule.Name);
                deleted++;
                logical += entry.Size;
            }
            return $"Rule fixtures: {catalog.Sections} sections, {expected.Count} targets, {executableGroups.Count} executable sections, " +
                $"{deleted} deleted fixtures, {logical:N0} logical bytes, observed volume delta {drive.AvailableFreeSpace - before:N0} B";
        }
        finally
        {
            foreach (string path in created) if (File.Exists(path)) File.Delete(path);
            foreach (string directory in folders.AsEnumerable().Reverse())
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: false);
        }

        string Folder(string parent, string leaf)
        {
            string folder = Path.Combine(parent, leaf);
            Directory.CreateDirectory(folder);
            folders.Add(folder);
            return folder;
        }
        string FileAt(string parent, string name)
        {
            string path = Path.Combine(parent, name);
            File.WriteAllBytes(path, new byte[4096]);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-90));
            created.Add(path);
            return path;
        }
        static void Check(bool result, string reason)
        {
            if (!result) throw new InvalidOperationException(reason);
        }
    }
}
