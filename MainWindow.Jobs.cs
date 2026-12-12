using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Cleaner;

public partial class MainWindow
{
    async Task Scan(bool beginnerScan = false, string? scope = null, bool refresh = false)
    {
        if (Busy || beginnerScan && settings.ExpertMode) return;
        ScanResult? baseline = refresh ? space.Scan : null;
        if (refresh && (baseline == null || scope == null ||
            !(Policy.Equal(scope, baseline.Scope) || Policy.Under(scope, baseline.Scope))))
        {
            MessageBox.Show(this, T("Choose a folder within the last scan."), Title);
            return;
        }
        beginnerPreview = [];
        if (beginnerScan) beginnerResult = null;
        job = new();
        status = "Scanning";
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        Render();
        try
        {
            var token = job.Token;
            IProgress<int> progress = new Progress<int>(n => { if (status == "Scanning") Footer.Text = $"{T(status)}  ·  {n:N0}"; });
            var output = await Task.Run(() =>
            {
                var current = Policy.ForDrive(settings, Settings.AdditionalRules());
                var scan = Scanner.Scan(current, settings.Excluded, token, progress.Report, scope);
                if (baseline != null && !Policy.Equal(scan.Scope, baseline.Scope))
                {
                    var merged = new List<Entry>(baseline.Files.Count + scan.Files.Count);
                    foreach (Entry entry in baseline.Files)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!Policy.Under(entry.Path, scan.Scope)) merged.Add(entry);
                    }
                    merged.AddRange(scan.Files);
                    scan = baseline with { Files = merged, RefreshedScope = scan.Scope };
                }
                var report = SpaceReport.Build(scan, current.Software, token);
                return (current, scan, report, cleanGroups: CleanupGroups(scan.Files, token));
            }, token);
            token.ThrowIfCancellationRequested();
            files = output.scan.Files;
            if (beginnerScan) beginnerPreview = AutomaticCandidates(files);
            foreach (Entry entry in files)
                entry.Selected = !beginnerScan && settings.ExpertMode && entry.DefaultSelected && entry.CanAutoClean;
            skipped = output.scan.Skipped;
            policy = output.current;
            ApplyReport(output.report, output.cleanGroups);
            lastScanDuration = elapsed.Elapsed;
            status = beginnerScan && beginnerPreview.Length == 0 ? "Nothing to clean" : "Scan complete";
        }
        catch (OperationCanceledException) { status = "Scan cancelled"; }
        catch (Exception e) { status = "Ready to scan"; Error(e); }
        finally { job.Dispose(); job = null; Render(); }

        if (beginnerScan && beginnerPreview.Length > 0) await ConfirmBeginnerCleanup();
    }

    async Task ConfirmBeginnerCleanup()
    {
        if (Busy || settings.ExpertMode || policy is not { } activePolicy || beginnerPreview.Length == 0) return;
        var requested = beginnerPreview;
        if (!Confirm(requested, recycle: false, simple: true)) return;
        beginnerPreview = [];
        await ApplyCleanup(activePolicy, requested.Select(file => new CleanupRequest(file, CleanupMethod.Reviewed)).ToArray(),
            [], beginnerRun: true);
    }

    async Task FindDuplicates()
    {
        if (Busy) return;
        job = new();
        status = "Hashing duplicates";
        Render();
        try
        {
            var matches = await Task.Run(() => Duplicates.Find(files, job.Token), job.Token);
            job.Token.ThrowIfCancellationRequested();
            foreach (var file in files) file.Duplicate = matches.GetValueOrDefault(file);
            page = "File manager";
            category = "Duplicates";
            status = "Scan complete";
        }
        catch (OperationCanceledException) { status = "Scan cancelled"; }
        catch (Exception e) { status = "Scan complete"; Error(e); }
        finally { job.Dispose(); job = null; Render(); }
    }

    static bool IsReviewed(Entry e) => e.Level is AccessLevel.Safe or AccessLevel.Cache;
    static bool IsOptionalCleanup(Entry e) => e.CanAutoClean && !e.DefaultSelected;
    internal static Entry[] AutomaticCandidates(IEnumerable<Entry> entries) =>
        entries.Where(e => e.DefaultSelected && e.CanAutoClean).ToArray();

    async void ConfirmSelection(bool onlyReviewed = false, bool onlyPersonal = false, IEnumerable<Entry>? scope = null,
        bool permanentPersonal = false)
    {
        if (Busy || policy is not { } activePolicy || permanentPersonal && scope == null) return;
        var selected = (scope ?? files).Where(e => e.Selected &&
            (onlyReviewed ? e.CanAutoClean : e.CanManualDelete) &&
            (!onlyPersonal || e.Level == AccessLevel.Personal)).DistinctBy(e => e.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        if (selected.Length == 0) { MessageBox.Show(this, T("Nothing selected"), Title); return; }
        var chosen = selected.Select(e => e.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var keepers = files.Where(e => e.Duplicate > 0 && !chosen.Contains(e.Path))
            .GroupBy(e => e.Duplicate).ToDictionary(g => g.Key, g => g.First());
        if (selected.Any(e => e.Duplicate > 0 && !keepers.ContainsKey(e.Duplicate)))
        {
            MessageBox.Show(this, T("Leave at least one unselected file in every duplicate group."), Title);
            return;
        }

        var method = onlyReviewed ? CleanupMethod.Reviewed : permanentPersonal ? CleanupMethod.Permanent : CleanupMethod.Recycle;
        if (!Confirm(selected, recycle: method == CleanupMethod.Recycle, simple: onlyPersonal,
            permanentPersonal: permanentPersonal)) return;
        if (onlyReviewed && settings.ExtraSafeConfirmation &&
            MessageBox.Show(this, T("Permanent reviewed-file deletion"), Title, MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var risk = selected.Where(e => e.RequiresRiskConfirmation).ToHashSet();
        if (risk.Count != 0 && !Confirm(risk.ToArray(), recycle: method == CleanupMethod.Recycle,
            simple: false, permanentPersonal: permanentPersonal, riskStage: true)) return;
        await ApplyCleanup(activePolicy, selected.Select(e => new CleanupRequest(e, method, risk.Contains(e))).ToArray(),
            keepers, beginnerRun: false);
    }

    async Task ApplyCleanup(Policy activePolicy, CleanupRequest[] requested, Dictionary<int, Entry> keepers, bool beginnerRun)
    {
        cleaning = true;
        status = "Cleaning";
        Render();
        try
        {
            var drive = new DriveInfo(@"C:\");
            long before = drive.AvailableFreeSpace;
            var applied = await RunSta(() =>
            {
                var success = new List<CleanupRequest>();
                var failures = new List<(Entry File, string Reason, bool Failed)>();
                var guard = activePolicy.FreshManualProtection();
                foreach (var request in requested)
                {
                    if (Cleanup.TryApply(activePolicy, request, keepers.GetValueOrDefault(request.File.Duplicate), out string reason, out bool failed, guard))
                        success.Add(request);
                    else failures.Add((request.File, reason, failed));
                }
                return (success, failures);
            });
            var recycled = applied.success.Where(request => request.Method == CleanupMethod.Recycle).ToArray();
            var removed = applied.success.Select(request => request.File).ToHashSet();
            int failed = applied.failures.Count(e => e.Failed);
            var record = new HistoryItem(DateTime.UtcNow, applied.success.Count - recycled.Length, recycled.Length, applied.failures.Count - failed,
                drive.AvailableFreeSpace - before, failed, applied.success.Where(request => request.Method != CleanupMethod.Recycle)
                    .Sum(request => request.File.Size), recycled.Sum(request => request.File.Size));
            files.RemoveAll(removed.Contains);
            foreach (var request in requested) request.File.Selected = false;
            foreach (var group in files.Where(e => e.Duplicate > 0).GroupBy(e => e.Duplicate))
                if (group.Count() == 1) group.First().Duplicate = 0;
            try { History.Add(record); }
            catch (Exception e) when (Policy.FilesystemError(e) && beginnerRun) { }
            catch (Exception e) when (Policy.FilesystemError(e)) { Error(e); }
            if (space.Scan is { } snapshot)
            {
                var refreshed = await Task.Run(() => (SpaceReport.Build(snapshot, activePolicy.Software, CancellationToken.None),
                    CleanupGroups(files, CancellationToken.None)));
                ApplyReport(refreshed.Item1, refreshed.Item2);
            }
            status = "Cleanup complete";
            if (beginnerRun)
            {
                beginnerResult = record;
                return;
            }
            CleanupReport(record, applied.failures.Take(8).Select(x => $"{x.File.Path} · {x.Reason}")).ShowDialog();
        }
        catch (Exception e) { status = "Ready to scan"; Error(e); }
        finally { cleaning = false; Render(); }
    }

    Window CleanupReport(HistoryItem record, IEnumerable<string> failures)
    {
        var rows = Stack(
            Label(T("Cleanup complete"), 23, true),
            SummaryLine("Deleted", record.Deleted.ToString("N0")),
            SummaryLine("Recycled", record.Recycled.ToString("N0")),
            SummaryLine("Skipped", record.Skipped.ToString("N0")),
            SummaryLine("Failed", record.Failed.ToString("N0")),
            SummaryLine("Deleted file size", Format.Bytes(record.DeletedLogicalBytes)),
            SummaryLine("Recycled file size", Format.Bytes(record.RecycledLogicalBytes)),
            SummaryLine("Observed C: free-space change", Format.Bytes(record.FreeDelta)));
        var messages = failures.ToArray();
        if (messages.Length > 0)
        {
            var caption = Label(T("Files that could not be processed"), 16, true);
            caption.Margin = new(0, 12, 0, 3);
            rows.Children.Add(caption);
            foreach (string message in messages) rows.Children.Add(Label(message, 14));
        }
        var content = new DockPanel { Margin = new(22) };
        var dialog = Dialog(T("Cleanup complete"), 580, 405, content);
        var close = Button("Close report", () => dialog.DialogResult = true, primary: true);
        close.IsCancel = true;
        close.IsDefault = true;
        close.FontSize = 15;
        close.MinWidth = 100;
        var actions = Row(close);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new(0, 10, 0, 0);
        DockPanel.SetDock(actions, Dock.Bottom);
        content.Children.Add(actions);
        content.Children.Add(Scroll(rows));
        return dialog;

        static TextBlock SummaryLine(string key, string value)
        {
            var line = Label($"{T(key)}   {value}", 17);
            line.Margin = new(0, 7, 0, 0);
            return line;
        }
    }

    bool Confirm(Entry[] selection, bool recycle, bool simple, bool permanentPersonal = false, bool riskStage = false)
    {
        var grid = EntryGrid(editable: false, simple: simple);
        grid.ItemsSource = selection;
        string estimated = selection.All(e => e.Allocation.HasValue)
            ? $"{T("Estimated allocated bytes")}  {Format.Bytes(selection.Sum(e => e.Allocation!.Value))}"
            : $"{T("Selected logical size")}  {Format.Bytes(selection.Sum(e => e.Size))}";
        string disposition = recycle ? T("Recycle selected files. This keeps the space in use until the Recycle Bin is emptied.") :
            permanentPersonal ? T("Selected files will be permanently deleted and cannot be restored from the Recycle Bin.") :
            T("Permanent reviewed-file deletion");
        if (selection.Any(IsOptionalCleanup)) disposition += Environment.NewLine + T("Optional caches may be rebuilt after cleaning.");
        if (selection.Any(e => policy?.Software.Locate(e.Folder) != null || policy?.RuleFor(e)?.Processes is { Length: > 0 }))
            disposition += Environment.NewLine + T("Files for running apps will be skipped.");
        if (selection.Any(e => e.RequiresRiskConfirmation))
            disposition += Environment.NewLine + T("Deleting these files can damage an app or project, remove chats or settings, or require you to sign in again.");
        var owners = selection.Select(e => policy?.Software.Locate(e.Folder)?.Name).OfType<string>().Distinct().Take(8).ToArray();
        if (owners.Length != 0) disposition += Environment.NewLine + $"{T("Software space")}: {string.Join(", ", owners.Select(T))}";
        var note = Label($"{estimated}    ·    {selection.Length:N0} {T("file count unit")}{Environment.NewLine}{disposition}", 14);
        note.Margin = new(0, 0, 0, 12);
        var content = new DockPanel { Margin = new(18) };
        string confirm = permanentPersonal ? "Permanently delete" : recycle ? "Recycle selected files" : "Clean";
        var dialog = Dialog(T(riskStage ? "Confirm high-risk deletion" :
            permanentPersonal ? "Permanently delete" : recycle ? "Recycle selected files" : "Clean selected junk"),
            simple ? 790 : 1010, 520, content);
        var cancel = Button("Cancel", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        cancel.IsDefault = true;
        dialog.Loaded += (_, _) => cancel.Focus();
        var actions = Row(Button(confirm, () => dialog.DialogResult = true, primary: true), cancel);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new(0, 10, 0, 0);
        DockPanel.SetDock(note, Dock.Top);
        DockPanel.SetDock(actions, Dock.Bottom);
        content.Children.Add(note);
        content.Children.Add(actions);
        content.Children.Add(grid);
        return dialog.ShowDialog() == true;
    }
}
