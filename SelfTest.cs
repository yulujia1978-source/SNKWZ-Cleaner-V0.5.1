using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Cleaner;

static class SelfTest
{
    public static string ReadOnlyAudit(bool diagnose = false)
    {
        var watch = Stopwatch.StartNew();
        var rules = RuleSet.BuiltIn();
        var catalog = RuleSet.BuiltIn(resolve: false);
        var settings = diagnose ? Settings.Load() : new Settings();
        var policy = Policy.ForDrive(settings, diagnose ? Settings.AdditionalRules() : null);
        var diagnostics = diagnose ? new CleanupDiagnostics() : null;
        var results = Scanner.Scan(policy, settings.Excluded, CancellationToken.None, diagnostics: diagnostics);
        TimeSpan scanning = watch.Elapsed;
        var report = SpaceReport.Build(results, policy.Software, CancellationToken.None);
        return $"OS build {Environment.OSVersion.Version}\nElapsed {scanning}\nAnalysis elapsed {(watch.Elapsed - scanning)}\n" +
            $"Unique files {report.Total.Files:N0}; hard-link aliases {report.HardLinkAliases:N0}; unknown allocation {report.Total.Files - report.Total.Measured:N0}\n" +
            $"Physical bytes {report.Total.Allocated:N0}; logical bytes {report.Total.Logical:N0}\n" +
            $"Denied {results.Denied:N0}; linked {results.Linked:N0}; fallback folders {results.FallbackFolders:N0}\n" +
            $"Accounted category bytes {report.Categories.Values.Sum(x => x.Allocated):N0}\n" +
            $"C: read-only, {results.Files.Count:N0} files, {results.Skipped:N0} skipped paths\n" +
            $"Matched {rules.Rules.Length} installed reviewed rule targets\n" +
            $"Catalog sections {catalog.Sections}; A/B/C sections {string.Join("/", new[] { "A", "B", "C" }.Select(t => catalog.Rules.Where(r => r.Tier == t).Select(r => r.Name).Distinct().Count()))}\n" +
            $"Default candidate bytes {results.Files.Where(e => e.CanSelect && e.DefaultSelected).Sum(e => e.Allocation ?? e.Size):N0}\n" +
            $"Optional candidate bytes {results.Files.Where(e => e.CanSelect && !e.DefaultSelected && e.Level is AccessLevel.Safe or AccessLevel.Cache).Sum(e => e.Allocation ?? e.Size):N0}\n" +
            $"Matched cleanup groups {string.Join(", ", results.Files.Where(e => e.CanSelect && e.Level is AccessLevel.Safe or AccessLevel.Cache).Select(e => e.Group).Distinct().Order())}\n" +
            $"Specialty location records {policy.Software.Locations.Count()}; outside C {policy.Software.Locations.Count(x => x.Scope != "C: scan")}\n" +
            string.Join(Environment.NewLine, SpecialtyStorage.Apps.Select(app =>
                $"{app}: owned={report.ProgramsUsage.GetValueOrDefault(app).Allocated:N0} B, " +
                $"A={report.ProgramCache.GetValueOrDefault(app).Allocated:N0} B, B={report.ProgramDeep.GetValueOrDefault(app).Allocated:N0} B")) + Environment.NewLine +
            $"Reviewed candidates {results.Files.Count(e => e.CanSelect && e.Level is AccessLevel.Safe or AccessLevel.Cache):N0}\n" +
            $"Personal candidates {results.Files.Count(e => e.CanSelect && e.Level == AccessLevel.Personal):N0}\n" +
            $"Unexpected default selection {results.Files.Count(e => e.Selected && !e.CanAutoClean)}" +
            Environment.NewLine + "Manual access (observed file paths):" + Environment.NewLine +
            string.Join(Environment.NewLine, SpecialtyStorage.Apps.Select(app =>
            {
                var entries = report.SpecialtyFiles.Where(group => group.Key.App == app).SelectMany(group => group.Value).ToArray();
                return $"{app}: ordinary={entries.Count(file => file.CanManualDelete && !file.RequiresRiskConfirmation && !file.CanAutoClean):N0}; " +
                    $"high risk={entries.Count(file => file.CanManualDelete && file.RequiresRiskConfirmation):N0}; " +
                    $"locked/unavailable={entries.Count(file => !file.CanManualDelete):N0}";
            })) +
            (diagnostics == null ? "" : Environment.NewLine + Environment.NewLine + diagnostics.Report());
    }

    public static async Task<string> Run()
    {
        var results = new List<string> { RuleSafetyTests.Verify(), SpecialtySafetyTests.Verify() };
        // Keep every fixture in a unique isolated folder. Only generated files are removed.
        string root = Path.Combine(Path.GetTempPath(), "SNKWZ-test-" + Guid.NewGuid().ToString("N"));
        string personal = Path.Combine(root, "personal");
        string reviewed = Path.Combine(root, "cache");
        string protectedDir = Path.Combine(root, "protected");
        string optionalRoot = Path.Combine(root, "optional");
        string project = Path.Combine(personal, "repo");
        var created = new List<string>();
        foreach (string dir in new[] { personal, reviewed, protectedDir, project, optionalRoot }) Directory.CreateDirectory(dir);
        string junction = Path.Combine(reviewed, "junction");
        string denied = Path.Combine(root, "denied");
        string longFolder = Path.Combine(root, new string('a', 105), new string('b', 115));
        var deniedDir = Directory.CreateDirectory(denied);
        DirectorySecurity? originalAcl = null;
        Directory.CreateDirectory(longFolder);
        try
        {
            string temp = Fixture(reviewed, "safe.tmp", 1048576);
            Fixture(optionalRoot, "optional-cache.tmp", 2077);
            string locked = Fixture(reviewed, "locked.tmp", 1024);
            string altered = Fixture(reviewed, "changed.tmp", 1024);
            string protectedPath = Fixture(protectedDir, "secret.tmp", 2048);
            string protectedImage = Fixture(protectedDir, "system-resource.jpg", 1231);
            string photo = Fixture(personal, "写真测试.jpg", 1024);
            string video = Fixture(personal, "猫.mp4", 1024);
            string removeDirect = Fixture(personal, "direct.mov", 4097);
            string keepDirect = Fixture(personal, "direct-copy.mov", 4097);
            string duplicate = Fixture(personal, "photo-copy.jpg", 1024);
            string linkTarget = Fixture(personal, "hardlink.jpg", 111);
            string hardLink = Path.Combine(personal, "hardlink-copy.jpg");
            Check(CreateHardLinkW(hardLink, linkTarget, 0), "NTFS hard link fixture");
            string sparse = Fixture(protectedDir, "sparse.bin", 4096);
            using (var stream = new FileStream(sparse, FileMode.Open, FileAccess.ReadWrite))
            {
                Check(DeviceIoControl(stream.SafeFileHandle, 0x000900C4, 0, 0, 0, 0, out _, 0), "NTFS sparse fixture");
                stream.SetLength(16L * 1024 * 1024);
            }
            created.Add(hardLink);
            Fixture(project, ".git", 64);
            string repoMedia = Fixture(project, "repo.mp4", 128);
            string unknown = Fixture(personal, "unknown.bin", 256);
            string longPath = Fixture(longFolder, "長いパス测试.tmp", 512);
            Fixture(denied, "unreadable.tmp", 87);
            originalAcl = deniedDir.GetAccessControl();
            var blocked = deniedDir.GetAccessControl();
            using (var identity = WindowsIdentity.GetCurrent())
                blocked.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.ListDirectory, AccessControlType.Deny));
            deniedDir.SetAccessControl(blocked);

            using (var link = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{junction}\" \"{protectedDir}\"")
                { CreateNoWindow = true, UseShellExecute = false }))
            {
                link!.WaitForExit();
                Check(link.ExitCode == 0, "NTFS junction fixture");
            }

            var rule = new Rule("Test cache", reviewed, ["*.tmp"], 2, true, AccessLevel.Safe);
            var policy = new Policy(root, [personal], [protectedDir], [rule, rule with { Folder = longFolder }, new Rule("Optional sample cache", optionalRoot, ["*.tmp"], 2, false, AccessLevel.Cache)]);
            var scan = Scanner.Scan(policy, [], CancellationToken.None);
            var files = scan.Files.ToDictionary(e => e.Path, StringComparer.OrdinalIgnoreCase);
            var disk = SpaceReport.Build(scan, policy.Software, CancellationToken.None);
            Check(files[hardLink].FileId != 0 && files[hardLink].FileId == files[linkTarget].FileId &&
                disk.HardLinkAliases == 1 && disk.Total.Files == scan.Files.Count - 1,
                "Native file ID deduplicates NTFS hard links in space reports");
            results.Add($"INFO Sparse fixture: logical {files[sparse].Size:N0} B, allocated {files[sparse].Allocation:N0} B");
            Check(files[sparse].Allocation is > 0 && files[sparse].Allocation < files[sparse].Size && files[sparse].Size == 16L * 1024 * 1024 &&
                disk.Categories.Values.Sum(u => u.Allocated) == disk.Total.Allocated &&
                disk.Categories.Values.Sum(u => u.Logical) == disk.Total.Logical,
                "Sparse allocation and exclusive category totals");
            var partial = Scanner.Scan(policy, [], CancellationToken.None, scope: personal);
            Check(partial.Files.All(e => Policy.Under(e.Path, personal)) && Policy.Equal(partial.Scope, personal),
                "Custom folder scope stays inside the requested root");
            Check(!files[photo].Selected && !files[video].Selected && files[photo].CanSelect &&
                files[photo].Kind == Kind.Image && files[video].Kind == Kind.Video, "Photo/video classification and default opt-out");
            Check(files[temp].Selected && !files[unknown].CanSelect && !files[protectedPath].CanSelect &&
                !files[repoMedia].CanSelect && !files[protectedImage].CanSelect, "Reviewed selection, unknown and protected paths");
            Check(!files.ContainsKey(Path.Combine(junction, "secret.tmp")), "Junction skipped");
            Check(scan.Skipped >= 2 && files.Values.All(e => !Policy.Under(e.Path, denied)), "Access-denied directory skipped");
            Check(longPath.Length > 260 && files[longPath].Selected && Cleanup.TryApply(policy, files[longPath], null, out _),
                "Unicode long path scanned and fixture deleted safely");
            Check(!files[hardLink].CanSelect && !files[linkTarget].CanSelect, "Hard links excluded from selection");
            var optional = new Entry(locked, files[locked].Size, files[locked].Modified, Kind.Other,
                AccessLevel.Cache, "Opt-in cache", false, false, files[locked].Identity) { Selected = true };
            files[photo].Selected = true;
            files[temp].Selected = false;
            var auto = MainWindow.AutomaticCandidates([files[temp], files[photo], files[unknown], files[protectedPath], optional]);
            Check(auto.SequenceEqual([files[temp]]), "Beginner cleanup uses only the reviewed defaults from the fresh scan");
            files[photo].Selected = false;
            var matches = Duplicates.Find(files.Values, CancellationToken.None);
            Check(matches.TryGetValue(files[photo], out int group) && group == matches[files[duplicate]] &&
                !matches.ContainsKey(files[video]), "Size, sampled hash, SHA-256 and byte verification");
            files[photo].Duplicate = group;
            Check(!Cleanup.TryApply(policy, files[photo], null, out _), "Duplicate group requires a keeper");
            using (var hold = File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check(!Cleanup.TryApply(policy, files[locked], null, out _), "In-use file skipped");
            File.AppendAllText(altered, "changed since scan");
            Check(!Cleanup.TryApply(policy, files[altered], null, out _), "Changed file skipped");
            Check(!Cleanup.TryApply(policy, files[protectedPath], null, out _), "Protected file cannot be deleted");
            var drive = new DriveInfo(Path.GetPathRoot(root)!);
            long before = drive.AvailableFreeSpace;
            bool deleted = Cleanup.TryApply(policy, files[temp], null, out string why);
            Check(deleted && !File.Exists(temp), $"Reviewed fixture deletion ({why})");
            results.Add($"INFO C: observed free-space change {drive.AvailableFreeSpace - before:N0} B after deleting 1,048,576 logical bytes");
            long itemsBefore = Native.RecycleStats(drive.Name).Items;
            bool recycled = Cleanup.TryApply(policy, files[photo], files[duplicate], out string recycleWhy);
            Check(recycled && !File.Exists(photo) && File.Exists(duplicate) && Native.RecycleStats(drive.Name).Items > itemsBefore, $"Native Recycle Bin keeps verified duplicate ({recycleWhy})");
            files[removeDirect].Duplicate = matches[files[removeDirect]];
            Check(!Cleanup.TryApply(policy, files[removeDirect], null, out _, out _, permanentPersonal: true) &&
                !Cleanup.TryApply(policy, files[protectedPath], null, out _, out _, permanentPersonal: true),
                "Permanent personal deletion rejects protected files and duplicate groups without a keeper");
            using (var hold = File.Open(removeDirect, FileMode.Open, FileAccess.Read, FileShare.None))
                Check(!Cleanup.TryApply(policy, files[removeDirect], files[keepDirect], out _, out _, permanentPersonal: true),
                    "Permanent personal deletion skips busy files");
            long recycleCount = Native.RecycleStats(drive.Name).Items;
            bool removed = Cleanup.TryApply(policy, files[removeDirect], files[keepDirect], out string directWhy, out _, permanentPersonal: true);
            Check(removed && !File.Exists(removeDirect) && File.Exists(keepDirect) && Native.RecycleStats(drive.Name).Items == recycleCount,
                $"Permanent deletion removes only the chosen personal copy without recycling ({directWhy})");
            foreach (string bad in new[] { @"%WinDir%", @"%LocalAppData%\..\..\Windows", @"C:\", @"%AppData%\*",
                @"%TEMP%\Folder", @"%WinDir%\Temp\..\System32", @"%WinDir%\Temp:stream" })
            {
                bool rejected = false;
                try { RuleSet.Parse($"; Version=0.1\n[bad]\nDetectFile={bad}\nFileKey1={bad}|*"); }
                catch (FormatException) { rejected = true; }
                Check(rejected, $"Rule path rejected: {bad}");
            }
            var external = RuleSet.Parse("; Version=1.0\n[External]\nDetectFile=%LocalAppData%\\Temp\nFileKey1=%LocalAppData%\\Temp|*.tmp\nMinAge=2\nDefault=1\nLevel=Safe");
            Check(external.Rules.All(x => x.Level == AccessLevel.Review && !x.Default), "External rules analyze only");
            using var cancel = new CancellationTokenSource();
            bool cancelled = false;
            try { Scanner.Scan(policy, [], cancel.Token, _ => cancel.Cancel()); cancel.Token.ThrowIfCancellationRequested(); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "Scan cancellation");
            foreach (var locale in new[] { ("zh", "文件管理"), ("ja", "ファイル管理"), ("en", "File manager") })
            {
                Words.Language = locale.Item1;
                Check(Words.Get("File manager") == locale.Item2, "Language dictionary " + locale.Item1);
            }
            Check(History.Load() != null, "History reader");
            var window = new MainWindow { ShowInTaskbar = false, Opacity = 0 };
            window.Show();
            try
            {
                Check(window.VerifyTestViews(policy, scan), "Three-language layouts, home cleanup drilldowns, larger report and protected media");
                Check(await window.VerifyBeginnerCancellation(files[locked]), "Beginner confirm button opens the list and closing it keeps the file");
                Check(await window.VerifyBeginnerPermanentCancellation(files[video]),
                    "Beginner permanent deletion previews only the chosen video and preserves it on cancellation");
            }
            finally { window.Close(); }
            return string.Join(Environment.NewLine, results);
        }
        catch (Exception e)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, results), e);
        }
        finally
        {
            if (originalAcl != null) deniedDir.SetAccessControl(originalAcl);
            if (Directory.Exists(junction)) Directory.Delete(junction);
            foreach (string path in created) if (File.Exists(path)) File.Delete(path);
            foreach (string path in new[] { project, personal, reviewed, protectedDir, optionalRoot, denied, longFolder, Path.GetDirectoryName(longFolder)!, root })
                if (Directory.Exists(path)) Directory.Delete(path, recursive: false);
        }

        string Fixture(string folder, string name, int size)
        {
            string path = Path.Combine(folder, name);
            byte[] body = new byte[size];
            if (name == "猫.mp4" || name == "safe.tmp") body.AsSpan().Fill(31);
            File.WriteAllBytes(path, body);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-30));
            created.Add(path);
            return path;
        }
        void Check(bool test, string title)
        {
            results.Add((test ? "PASS " : "FAIL ") + title);
            if (!test) throw new InvalidOperationException(title);
        }
    }

    [DllImport("kernel32", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle file, uint code, nint input,
        uint inputSize, nint output, uint outputSize, out uint returned, nint overlapped);

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern bool CreateHardLinkW(string newFile, string oldFile, nint security);
}
