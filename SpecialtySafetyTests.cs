using System.IO;

namespace Cleaner;

static class SpecialtySafetyTests
{
    public static string Verify()
    {
        string root = Path.Combine(Path.GetTempPath(), "SNKWZ-specialty-" + Guid.NewGuid().ToString("N"));
        var dirs = new List<string>();
        var files = new List<string>();
        Directory.CreateDirectory(root);
        dirs.Add(root);
        try
        {
            string wechat = Folder(root, "xwechat_files");
            string wx1 = Folder(wechat, "wxid_sampleA");
            string wx2 = Folder(wechat, "wxid_sampleB");
            string image = Sample(Folder(wx1, "Image"), "sample.jpg");
            string video = Sample(Folder(wx2, "Video"), "sample.mp4");
            string wxDb = Sample(Folder(wx1, "db_storage"), "message.db");
            string qq = Folder(root, "Tencent Files");
            string qq1 = Folder(qq, "11223344");
            string qq2 = Folder(qq, "11223345");
            string received = Sample(Folder(qq1, "FileRecv"), "test.zip");
            string qqVideo = Sample(Folder(qq2, "Video"), "test.mp4");
            string qqDb = Sample(Folder(qq2, "nt_db"), "nt_msg.db");

            string editor1 = Folder(root, "Jianying");
            string editor2 = Folder(root, "CapCut");
            string editor1Log = Sample(Folder(editor1, "Log"), "VeDetector_sample.log");
            string editor2Log = Sample(Folder(editor2, "Log"), "VeDetector_other.log");
            string jianyingProject = Folder(Folder(editor1, "Projects"), "project-a");
            string capcutProject = Folder(Folder(editor2, "Projects"), "project-b");
            Sample(jianyingProject, "draft_content.json");
            Sample(capcutProject, "draft_meta_info.json");
            string jianyingMedia = Sample(jianyingProject, "source.mp4");
            string capcutMedia = Sample(capcutProject, "export.mp4");

            string custom = Folder(root, "relocated-draft");
            Sample(custom, "draft_meta_info.json");
            string sharedMedia = Sample(custom, "unassigned.mp4");
            string appRoot = Folder(root, "declared");
            string otherPersonal = Sample(appRoot, "standalone.mp4");
            var software = new SoftwareIndex([
                new("Jianying", editor1, "App data"), new("CapCut", editor2, "App data"),
                new("WeChat", appRoot, "Protected data"), new("QQ", appRoot, "Protected data")
            ]);
            var logRules = new[] { new Rule("Jianying diagnostics", Path.GetDirectoryName(editor1Log)!, ["VeDetector_*.log"],
                    14, false, AccessLevel.Safe),
                new Rule("CapCut diagnostics", Path.GetDirectoryName(editor2Log)!, ["VeDetector_*.log"], 14, false, AccessLevel.Safe) };
            var policy = new Policy(root, [root], [], logRules, software);
            var scan = Scanner.Scan(policy, [], CancellationToken.None);
            var entries = scan.Files.ToDictionary(file => file.Path, StringComparer.OrdinalIgnoreCase);
            foreach (var path in new[] { image, video, wxDb, received, qqVideo, qqDb, jianyingMedia, capcutMedia, sharedMedia, otherPersonal })
            {
                var file = entries[path];
                Require(!file.CanSelect && !Cleanup.TryApply(policy, file, null, out _) && File.Exists(path), "Data protection");
            }

            var report = SpaceReport.Build(scan, software, CancellationToken.None);
            Require(software.Locate(custom)?.Name == "Shared software data" &&
                software.Locate(appRoot)?.Name == "Shared software data", "Shared / ambiguous attribution");
            Require(report.SpecialtyGroups["WeChat"].Keys.Any(x => x.Category == "Chat images" && x.Account == "wxid_sampleA") &&
                report.SpecialtyGroups["WeChat"].Keys.Any(x => x.Category == "Chat videos" && x.Account == "wxid_sampleB"),
                "WeChat account or attachment classification");
            Require(report.SpecialtyGroups["QQ"].Keys.Any(x => x.Category == "Received files" && x.Account == "11223344") &&
                report.SpecialtyGroups["QQ"].Keys.Any(x => x.Category == "Chat videos" && x.Account == "11223345"),
                "QQ account or attachment classification");
            Require(report.ProgramsUsage["Jianying"].Files == 3 && report.ProgramsUsage["CapCut"].Files == 3 &&
                report.ProgramDeep["Jianying"].Files == 1 && report.ProgramDeep["CapCut"].Files == 1, "Separate editor footprint");
            Require(SpecialtyStorage.TryParseLocation(@"WeChat=D:\TestMedia", out var outside) &&
                outside.Scope == "Other drive · location only" && !SpecialtyStorage.TryParseLocation(@"QQ=D:\", out _),
                "Cross-drive reporting scope");
            Require(SpecialtyStorage.TryParseLocation($"CapCut={custom}", out var chosen) && chosen.Path == custom,
                "Custom location parsing");
            var window = new MainWindow { ShowInTaskbar = false, Opacity = 0 };
            try { Require(window.VerifySpecialtyTabs(policy, scan), "Software category and file views"); }
            finally { window.Close(); }
            var profiles = new[] { ("WeChat", wechat), ("QQ", qq), ("Jianying", editor1), ("CapCut", editor2) };
            var verified = new List<Rule>();
            var registered = new List<SoftwareRoot>();
            var allowed = new List<string>();
            var guarded = new List<string>();
            var userProtected = new List<string>();
            foreach (var (name, directory) in profiles)
            {
                var cache = Folder(directory, "VerifiedFixtureCache");
                allowed.Add(Sample(cache, "scratch_ok.cache"));
                guarded.Add(Sample(Folder(cache, "Nested"), "scratch_other.cache"));
                guarded.Add(Sample(cache, "scratch_secret.db"));
                var lockedCache = Folder(directory, "ProtectedFixtureCache");
                userProtected.Add(lockedCache);
                guarded.Add(Sample(lockedCache, "scratch_user.cache"));
                var projectCache = Folder(directory, "FixtureProject");
                Sample(projectCache, "draft_content.json");
                guarded.Add(Sample(projectCache, "scratch_project.cache"));
                registered.Add(new(name, directory, "Protected data"));
                registered.Add(new(name, Folder(root, name + "-install"), "Program files", "1.2.3"));
                foreach (var target in new[] { cache, lockedCache, projectCache })
                    verified.Add(new(name + " cache fixture", target, ["scratch_*.cache"], 30, false, AccessLevel.Cache,
                        Processes: ["SNKWZ-Test-Nonexistent"], Owner: name, VerifiedVersion: "1.2.3"));
            }
            var qqRule = verified.Single(r => r.Folder == Path.GetDirectoryName(allowed[1]));
            foreach (var invalid in new[] { qqRule with { Owner = "WeChat" }, qqRule with { VerifiedVersion = "1.2.4" } })
            {
                var policyWithoutEvidence = new Policy(root, [], [], [invalid], new SoftwareIndex(registered.ToArray()));
                Require(policyWithoutEvidence.Classify(allowed[1], FileAttributes.Normal, DateTime.UtcNow.AddDays(-70), Kind.Other, false)
                    .Level == AccessLevel.Protected, "Wrong ownership or version cannot override protection");
            }
            var verifiedPolicy = new Policy(root, [], userProtected.ToArray(), verified, new SoftwareIndex(registered.ToArray()));
            var counts = new CleanupDiagnostics();
            var verifiedFiles = Scanner.Scan(verifiedPolicy, [], CancellationToken.None, diagnostics: counts).Files.ToDictionary(e => e.Path);
            foreach (string path in guarded)
                Require(!verifiedFiles[path].CanSelect && File.Exists(path), "Verified exception exceeds protection or depth");
            foreach (string path in allowed)
                Require(verifiedFiles[path].CanSelect && !verifiedFiles[path].DefaultSelected &&
                    Cleanup.TryApply(verifiedPolicy, verifiedFiles[path], null, out _) && !File.Exists(path),
                    "Verified exception fails the same policy at deletion time");
            Require(counts.Report().Contains("SoftwareProtection") && counts.Report().Contains("ProjectProtection") &&
                counts.Report().Contains("AbsoluteProtection"), "Protection diagnostics");

            string normalReceive = Sample(Folder(wx1, "FileRecv"), "manual.zip");
            string renderCache = Sample(Folder(editor1, "RenderCache"), "preview.cache");
            string proxyCache = Sample(Folder(editor2, "ProxyCache"), "proxy.mp4");
            string normalConfig = Sample(editor2, "preferences.ini");
            string serviceLocation = Folder(editor2, "Service");
            string service = Sample(serviceLocation, "service.exe");
            string serviceData = Sample(serviceLocation, "settings.dat");
            string driver = Sample(editor2, "driver.sys");
            string protectedByUser = Sample(userProtected[0], "keep.zip");
            string unknowable = Sample(Folder(root, "Unowned"), "unknown.bin");
            string longFolder = Folder(Folder(editor2, new string('a', 115)), new string('b', 115));
            string cannotRecycle = Sample(longFolder, "download.zip");
            var guard = new ManualProtection([serviceLocation, service]);
            var manualPolicy = new Policy(root, [], userProtected.ToArray(), [], new SoftwareIndex(registered.ToArray()),
                manualProtection: guard, ownerProcesses: _ => ["SNKWZ-Isolated-Fake"]);
            var manualScan = Scanner.Scan(manualPolicy, [], CancellationToken.None);
            var manualFiles = manualScan.Files.ToDictionary(file => file.Path);
            string[] ordinary = [normalReceive, image, qqVideo, renderCache, proxyCache];
            string[] risky = [wxDb, qqDb, jianyingMedia, capcutMedia, normalConfig];
            string[] locked = [service, serviceData, driver, protectedByUser, unknowable];
            foreach (string path in ordinary)
                Require(manualFiles[path].CanManualDelete && !manualFiles[path].RequiresRiskConfirmation &&
                    !manualFiles[path].CanAutoClean && !manualFiles[path].DefaultSelected, "Ordinary manual clean permissions");
            foreach (string path in locked)
                Require(!manualFiles[path].CanSelect && !Apply(path, CleanupMethod.Permanent, true), "System or unverified scope");
            foreach (string path in risky)
                Require(manualFiles[path].RequiresRiskConfirmation && !manualFiles[path].DefaultSelected &&
                    !Apply(path, CleanupMethod.Permanent, false) && File.Exists(path), "Explicit approval required");
            Require(MainWindow.AutomaticCandidates(manualFiles.Values).Length == 0, "No manual files are authorized for automatic cleanup");
            Require(manualPolicy.ManualFor(Path.Combine(RuleSet.Windows, "System32", "winload.exe"),
                Path.Combine(RuleSet.Windows, "System32"), "winload.exe", Kind.Installer, FileAttributes.Normal, false,
                AccessLevel.Safe) == ManualAccess.System, "Trusted rule cannot unlock a Windows boot file");
            var riskWindow = new MainWindow { ShowInTaskbar = false, Opacity = 0 };
            riskWindow.Show();
            try { Require(riskWindow.VerifyManualRiskCancellation(manualPolicy, manualScan, manualFiles[wxDb],
                manualFiles[normalReceive]), "Category, bulk selection and risk-confirmation cancellation"); }
            finally { riskWindow.Close(); }
            Require(!Apply(normalReceive, CleanupMethod.Reviewed, false) && File.Exists(normalReceive), "Reviewed queue rejects ordinary data");
            using var running = System.Diagnostics.Process.GetCurrentProcess();
            var runningPolicy = new Policy(root, [], [], new Rule[0], manualPolicy.Software,
                manualProtection: guard, ownerProcesses: _ => [running.ProcessName]);
            Require(!Cleanup.TryApply(runningPolicy, new CleanupRequest(manualFiles[normalReceive], CleanupMethod.Permanent),
                null, out var runningReason, out _, guard) && runningReason.Contains("Close") && File.Exists(normalReceive),
                "Running owner is skipped");
            Require(cannotRecycle.Length >= 260 && !Apply(cannotRecycle, CleanupMethod.Recycle, true) && File.Exists(cannotRecycle),
                "Recycle failure does not permanently delete");
            long beforeRecycle = Native.RecycleStats(Path.GetPathRoot(root)!).Items;
            Require(Apply(image, CleanupMethod.Recycle, false) && !File.Exists(image) &&
                Native.RecycleStats(Path.GetPathRoot(root)!).Items > beforeRecycle, "Specialty recycle");
            foreach (string path in ordinary.Where(p => p != image))
                Require(Apply(path, CleanupMethod.Permanent, false) && !File.Exists(path), "Ordinary manual deletion through the shared engine");
            foreach (string path in risky)
                Require(Apply(path, CleanupMethod.Permanent, true) && !File.Exists(path), "Approved risky manual deletion");
            return "Specialty fixtures: 4 verified-rule deletions and 10 explicit manual deletions (1 recycle); system and external service protection, separate approval, cancellation, bulk opt-in, and recycle failure verified.";

            bool Apply(string path, CleanupMethod method, bool confirmed) =>
                Cleanup.TryApply(manualPolicy, new CleanupRequest(manualFiles[path], method, confirmed), null,
                    out _, out _, guard);
        }
        finally
        {
            foreach (string file in files) if (File.Exists(file)) File.Delete(file);
            foreach (string directory in dirs.AsEnumerable().Reverse())
                if (Directory.Exists(directory)) Directory.Delete(directory);
        }

        string Folder(string parent, string leaf)
        {
            var folder = Path.Combine(parent, leaf);
            Directory.CreateDirectory(folder);
            dirs.Add(folder);
            return folder;
        }

        string Sample(string folder, string name)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, new byte[512]);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-70));
            files.Add(path);
            return path;
        }

        static void Require(bool condition, string scenario)
        {
            if (!condition) throw new InvalidOperationException($"Specialty fixture failed: {scenario}");
        }
    }
}
