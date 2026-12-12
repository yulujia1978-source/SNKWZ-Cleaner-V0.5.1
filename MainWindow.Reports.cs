using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Cleaner;

public partial class MainWindow
{
    record ReportRow(string Name, long Bytes, string Info)
    {
        public string Size => Format.Bytes(Bytes);
    }
    SpaceReport space = SpaceReport.Empty;
    static readonly string Updates = Path.Combine(RuleSet.Windows, "SoftwareDistribution", "Download");
    static readonly string Logs = Path.Combine(RuleSet.Windows, "Logs");

    void ApplyReport(SpaceReport value, List<ReportRow> cleanGroups) { space = value; groups = cleanGroups; }

    static string ManagedGroup(string path)
    {
        if (Policy.Under(path, Updates)) return "Update downloads";
        if (Policy.Under(path, Logs) && (path.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".etl", StringComparison.OrdinalIgnoreCase))) return "Old logs";
        return Policy.Under(path, @"C:\Windows.old") || Policy.Under(path, @"C:\$WINDOWS.~BT") ? "Installation leftovers" : "";
    }

    static List<ReportRow> CleanupGroups(IEnumerable<Entry> entries, CancellationToken token)
    {
        var counts = new Dictionary<string, (long Bytes, int Count)>();
        foreach (Entry item in entries)
        {
            token.ThrowIfCancellationRequested();
            string group = item.Group.Length > 0 ? item.Group : ManagedGroup(item.Path);
            if (group.Length == 0) continue;
            var prior = counts.GetValueOrDefault(group);
            counts[group] = (prior.Bytes + (item.Allocation ?? item.Size), prior.Count + 1);
        }
        return counts.OrderByDescending(x => x.Value.Bytes)
            .Select(x => new ReportRow(x.Key, x.Value.Bytes, x.Value.Count.ToString("N0"))).ToList();
    }

    FrameworkElement HistoryView()
    {
        var grid = new DataGrid { ItemsSource = History.Load().Select(x => new
        {
            Time = x.Time.ToLocalTime(), x.Deleted, x.Recycled, x.Skipped, x.Failed, x.FreeDelta, x.DeletedLogicalBytes, x.RecycledLogicalBytes,
            Delta = Format.Bytes(x.FreeDelta), Logical = Format.Bytes(x.DeletedLogicalBytes), RecycledSize = Format.Bytes(x.RecycledLogicalBytes)
        }).ToArray() };
        grid.Columns.Add(Column("Modified", "Time", 160, "g"));
        grid.Columns.Add(Column("Deleted", "Deleted", 100));
        grid.Columns.Add(Column("Recycled", "Recycled", 125));
        grid.Columns.Add(Column("Skipped", "Skipped", 100));
        grid.Columns.Add(Column("Failed", "Failed", 75));
        grid.Columns.Add(Column("Deleted file size", "Logical", 132, sort: "DeletedLogicalBytes"));
        grid.Columns.Add(Column("Recycled file size", "RecycledSize", 132, sort: "RecycledLogicalBytes"));
        grid.Columns.Add(Column("Observed C: free-space change", "Delta", 195, sort: "FreeDelta"));
        return grid;
    }

    FrameworkElement SettingsView()
    {
        var language = new ComboBox { ItemsSource = new[] { "简体中文", "日本語", "English" }, Width = 175, HorizontalAlignment = HorizontalAlignment.Left,
            SelectedIndex = settings.Language == "ja" ? 1 : settings.Language == "en" ? 2 : 0 };
        var theme = new ComboBox { ItemsSource = new[] { T("Light"), T("Dark") }, Width = 175,
            HorizontalAlignment = HorizontalAlignment.Left, SelectedIndex = settings.Dark ? 1 : 0 };
        var specialtyPaths = Paths(settings.SpecialtyPaths);
        var disabledRules = Paths(settings.DisabledRules);
        var protection = Paths(settings.Protected);
        var exclusions = Paths(settings.Excluded);
        var confirmation = new CheckBox { IsChecked = settings.ExtraSafeConfirmation, Content = T("Confirm verified cleanup twice") };
        string version = Settings.AdditionalRules()?.Version ?? "—";
        return Scroll(Card(Stack(
            Label(T("Language"), 15, true), language, Gap(), Label(T("Theme"), 15, true), theme, Gap(),
            Label(T("Protected folders, one per line"), 15, true), protection, Label(T("Excluded folders, one per line"), 15, true), exclusions,
            Label(T("App storage locations"), 15, true), specialtyPaths,
            Label(T("One entry per line: WeChat, QQ, Jianying or CapCut, then = and the folder path.")),
            Label(T("Disabled cleanup rules, one exact name per line"), 15, true), disabledRules,
            confirmation, Gap(), Row(Button("Save settings", Save, !Busy, true)), Gap(), Label($"{AppVersion} · INI {RuleSet.BuiltIn(resolve: false).Version} / {version}", 15, true),
            Label(T("Rule changes apply after rescanning.")),
            Row(Button("View built-in rules", ShowRules), Button("Check upstream rules", () => Launch("https://github.com/MoscaDotTo/Winapp2/releases")),
                Button("Import rule file for analysis", Import, !Busy),
                Button("Roll back imported rules", () => ChangeRules(Settings.RestoreRules), !Busy)))));

        static TextBox Paths(string[] values) => new() { Text = string.Join(Environment.NewLine, values), AcceptsReturn = true,
            Height = 70, Margin = new(0, 5, 0, 9), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        static Border Gap() => new() { Height = 13 };
        static string[] Lines(string text) => text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        void Save()
        {
            string[] protect = Lines(protection.Text), exclude = Lines(exclusions.Text);
            if (protect.Concat(exclude).Any(path => !Policy.LocalDrivePath(path)))
            {
                MessageBox.Show(this, T("Use a normalized local drive path on each line."), Title);
                return;
            }
            string[] appPaths = Lines(specialtyPaths.Text).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (appPaths.Any(path => !SpecialtyStorage.TryParseLocation(path, out _)))
            {
                MessageBox.Show(this, T("One entry per line: WeChat, QQ, Jianying or CapCut, then = and the folder path."), Title);
                return;
            }
            string[] disabled = Lines(disabledRules.Text).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var knownRules = RuleSet.BuiltIn(resolve: false).Rules
                .Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (disabled.Any(rule => !knownRules.Contains(rule)))
            {
                MessageBox.Show(this, T("Use an exact name from the built-in rule list."), Title);
                return;
            }
            bool invalidate = !settings.Protected.SequenceEqual(protect) || !settings.Excluded.SequenceEqual(exclude) ||
                !settings.DisabledRules.SequenceEqual(disabled) || !settings.SpecialtyPaths.SequenceEqual(appPaths);
            settings.SpecialtyPaths = appPaths;
            settings.DisabledRules = disabled;
            settings.Protected = protect;
            settings.Excluded = exclude;
            settings.Dark = theme.SelectedIndex == 1;
            settings.ExtraSafeConfirmation = confirmation.IsChecked == true;
            settings.Language = new[] { "zh", "ja", "en" }[Math.Max(0, language.SelectedIndex)];
            try { settings.Save(); }
            catch (Exception e) when (Policy.FilesystemError(e)) { Error(e); }
            Words.Language = settings.Language;
            Theme();
            if (invalidate) ResetResults();
            Render();
        }
        void ShowRules()
        {
            var ruleText = new TextBox { Text = RuleSet.BuiltInText(), IsReadOnly = true, Margin = new(16),
                FontFamily = new System.Windows.Media.FontFamily("Consolas"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            Dialog(T("View built-in rules"), 800, 570, ruleText).ShowDialog();
        }
        void Import()
        {
            var input = new OpenFileDialog { Filter = "INI (*.ini)|*.ini", CheckFileExists = true };
            if (input.ShowDialog(this) == true) ChangeRules(() => Settings.ImportRules(input.FileName));
        }
        void ChangeRules(Action action)
        {
            try { action(); ResetResults(); Render(); }
            catch (Exception e) when (Policy.FilesystemError(e) || e is FormatException) { Error(e); }
        }
    }

    void ResetResults()
    {
        files = [];
        beginnerPreview = [];
        policy = null;
        skipped = 0;
        status = "Ready to scan";
        ApplyReport(SpaceReport.Empty, []);
    }
}
