using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Cleaner;

public partial class MainWindow
{
    string search = "";
    string? specialtyCategory;
    long minMiB = 100;
    List<ReportRow> groups = [];

    static bool IsForReview(Entry entry) => entry.Level is AccessLevel.Personal or AccessLevel.Review ||
        entry.CanManualDelete && !entry.CanAutoClean;

    IEnumerable<Entry> PersonalFiles(Kind? kind = null) =>
        files.Where(e => e.Level == AccessLevel.Personal && e.CanSelect && (kind == null || e.Kind == kind));

    FrameworkElement SpaceFiles()
    {
        var table = EntryGrid(editable: true, simple: true);
        Kind? kind = category switch { "My videos" => Kind.Video, "My pictures" => Kind.Image, _ => null };
        var personal = PersonalFiles(kind).OrderByDescending(e => e.Size).ToArray();
        table.ItemsSource = personal;
        var note = Label(T("Recycled files keep using space until you empty the Recycle Bin."));
        note.Margin = new(0, 0, 0, 10);
        var actions = Row(Button("Move selected to Recycle Bin",
                () => ConfirmSelection(onlyPersonal: true, scope: personal), !Busy && personal.Length > 0, true),
            Button("Preview", async () => await Preview(table.SelectedItem as Entry), !cleaning),
            Button("Recycle Bin", () => Launch("shell:RecycleBinFolder"), !cleaning));
        if (personal.Length != 0)
            actions.Children.Add(Button("Permanently delete selected personal files",
                () => ConfirmSelection(onlyPersonal: true, scope: personal, permanentPersonal: true), !Busy));
        DockPanel.SetDock(note, Dock.Top);
        DockPanel.SetDock(actions, Dock.Bottom);
        actions.Margin = new(0, 8, 0, 0);
        table.MouseDoubleClick += async (_, _) => await Preview(table.SelectedItem as Entry);
        var layout = new DockPanel();
        layout.Children.Add(note);
        layout.Children.Add(actions);
        if (personal.Length == 0) layout.Children.Add(Label(T("No personal files are available to remove."), 15));
        else layout.Children.Add(table);
        return layout;
    }

    FrameworkElement FileTable(bool deep)
    {
        var table = EntryGrid(editable: true);
        var finder = new TextBox { Width = 185, Text = search, ToolTip = T("Search by name or path"), Margin = new(0, 0, 8, 5) };
        AutomationProperties.SetName(finder, T("Search by name or path"));
        var toolbar = Row(finder);
        var categories = Row();
        string? folderOnly = null;
        Button? folderFilter = null;
        if (deep && settings.ExpertMode)
        {
            categories.Children.Add(Category("All items"));
            categories.Children.Add(Category("Reviewed files"));
            categories.Children.Add(Category("Deep candidates"));
            categories.Children.Add(Category("Video"));
            categories.Children.Add(Category("Image"));
            foreach (var g in groups)
                categories.Children.Add(Category(g.Name, $"{T(g.Name)} · {g.Info} · {g.Size}"));
        }
        else if (!deep)
            foreach (string name in new[] { "All", "Video", "Image", "Audio", "Document", "Archive", "Installer",
                         "Downloads", "Large files", "Duplicates", "Review files", "Other" }) categories.Children.Add(Category(name));
        string? extension = null;
        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(230) };
        debounce.Tick += (_, _) => { debounce.Stop(); Refresh(); };
        finder.TextChanged += (_, _) => { search = finder.Text; ScheduleRefresh(); };
        finder.Unloaded += (_, _) => debounce.Stop();
        if (!deep && category is "Image" or "Video")
        {
            var formats = new ComboBox { Width = 108, Margin = new(0, 0, 8, 5), ToolTip = T("File format"),
                ItemsSource = new[] { T("All formats") }.Concat(Scanner.ExtensionsFor(Enum.Parse<Kind>(category)).Order()).ToArray(),
                SelectedIndex = 0 };
            formats.SelectionChanged += (_, _) => { extension = formats.SelectedIndex > 0 ? formats.SelectedItem as string : null; ScheduleRefresh(); };
            toolbar.Children.Add(formats);
        }
        if (!deep && category == "Large files")
        {
            var presets = new ComboBox { Width = 104, Margin = new(0, 0, 8, 5), ItemsSource = new[] { "100 MiB", "500 MiB", "1 GiB", "5 GiB", "10 GiB" } };
            var threshold = new TextBox { Width = 81, Text = minMiB.ToString(), ToolTip = T("Custom minimum (MiB)"), Margin = new(0, 0, 8, 5) };
            presets.SelectionChanged += (_, _) => { if (presets.SelectedIndex >= 0) threshold.Text = new[] { 100, 500, 1024, 5120, 10240 }[presets.SelectedIndex].ToString(); };
            threshold.TextChanged += (_, _) =>
            {
                if (long.TryParse(threshold.Text, out long value) && value > 0) { minMiB = value; ScheduleRefresh(); }
            };
            toolbar.Children.Add(presets);
            toolbar.Children.Add(threshold);
        }
        toolbar.Children.Add(Button("Select visible", () => Toggle(true), !Busy));
        toolbar.Children.Add(Button("Clear visible", () => Toggle(false), !Busy));
        bool reviewedOnly = deep && category is "Reviewed files" or "Deep candidates";
        bool appFiles = deep && category is "App cleanup" or "App files" or "App category";
        toolbar.Children.Add(Button(reviewedOnly ? "Clean selected junk" : "Move selected to Recycle Bin",
            () => ConfirmSelection(onlyReviewed: reviewedOnly, scope: table.ItemsSource.Cast<Entry>()), !Busy, true));
        if (deep && settings.ExpertMode) toolbar.Children.Add(Button("Windows Disk Cleanup",
            () => OpenWindowsTool("cleanmgr.exe", "/d C"), !Busy));
        if (!deep) toolbar.Children.Add(Button("Find duplicates", async () => await FindDuplicates(), !Busy && files.Count != 0));
        var actions = Row(Button("Preview", async () => await Preview(table.SelectedItem as Entry)),
            Button("Open file", () => { if (table.SelectedItem is Entry e) Launch(e.Path); }),
            Button("Open folder", () => { if (table.SelectedItem is Entry e) Launch(e.Folder); }));
        folderFilter = Button("Show files in this folder", () =>
        {
            if (folderOnly == null && table.SelectedItem is not Entry) return;
            folderOnly = folderOnly == null ? ((Entry)table.SelectedItem).Folder : null;
            Refresh();
        });
        if (settings.ExpertMode) actions.Children.Add(folderFilter);
        if (!reviewedOnly)
            actions.Children.Add(Button("Permanently delete selected files",
                () => ConfirmSelection(scope: table.ItemsSource.Cast<Entry>(), permanentPersonal: true), !Busy));
        table.MouseDoubleClick += async (_, _) => await Preview(table.SelectedItem as Entry);
        var layout = new DockPanel();
        DockPanel.SetDock(categories, Dock.Top);
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(actions, Dock.Bottom);
        actions.Margin = new(0, 8, 0, 0);
        layout.Children.Add(categories);
        layout.Children.Add(toolbar);
        if (deep && settings.ExpertMode || appFiles)
        {
            var ruleDetails = MutedText("", 12);
            ruleDetails.Margin = new(0, 2, 0, 7);
            ruleDetails.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(ruleDetails, Dock.Top);
            layout.Children.Add(ruleDetails);
            table.SelectionChanged += (_, _) =>
            {
                var selected = table.SelectedItem as Entry;
                var rule = selected == null ? null : policy?.RuleFor(selected);
                ruleDetails.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
                if (selected == null) return;
                if (rule == null)
                {
                    ruleDetails.Text = selected.Status;
                    return;
                }
                string advice = rule.Level == AccessLevel.Review ? "Unconfirmed · read only" :
                    rule.Default ? "Safe cleanup" : "Optional caches may be rebuilt after cleaning.";
                ruleDetails.Text = $"{T("Rule source")} {rule.Source}   ·   {T(rule.Name)}   ·   {T(advice)}";
            };
        }
        layout.Children.Add(actions);
        layout.Children.Add(table);
        Refresh();
        return layout;

        Button Category(string key, string? text = null) =>
            Button(text ?? key, () => { category = key; Render(); }, primary: key == category);
        void ScheduleRefresh() { debounce.Stop(); debounce.Start(); }
        void Refresh()
        {
            string query = finder.Text.Trim();
            IEnumerable<Entry> filtered = files.Where(e => category switch
            {
                "All" or "All items" => !deep || e.Group.Length != 0 || e.Kind is Kind.Video or Kind.Image || ManagedGroup(e.Path).Length != 0,
                "Reviewed files" => e.CanAutoClean,
                "Deep candidates" => IsOptionalCleanup(e),
                "App cleanup" => softwareFilter != null &&
                    policy?.Software.Owns(e.Folder, softwareFilter) == true,
                "App files" => specialtyFilter is { } target && policy?.Software.Locate(e.Folder) is { } owner &&
                    owner.Name == softwareFilter && Policy.Equal(owner.Path, target.AppPath) && SpecialtyStorage.Describe(e, owner) == target,
                "App category" => false,
                "Review files" => IsForReview(e),
                "Downloads" => e.Downloaded,
                "Large files" => (double)e.Size / 1048576 >= minMiB,
                "Duplicates" => e.Duplicate > 0,
                _ => e.Kind.ToString() == category || deep && (e.Group == category || ManagedGroup(e.Path) == category)
            });
            if (category == "App category" && softwareFilter != null && specialtyCategory != null &&
                space.SpecialtyFiles.TryGetValue((softwareFilter, specialtyCategory), out var categoryFiles))
                filtered = categoryFiles;
            if (category == "App cleanup" && softwareFilter != null && SpecialtyStorage.IsSpecialty(softwareFilter))
                filtered = space.SpecialtyFiles.Where(group => group.Key.App == softwareFilter).SelectMany(group => group.Value);
            if (query.Length != 0) filtered = filtered.Where(e => e.Path.Contains(query, StringComparison.OrdinalIgnoreCase));
            if (folderOnly != null) filtered = filtered.Where(e => Policy.Equal(e.Folder, folderOnly));
            if (extension != null) filtered = filtered.Where(e => e.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase));
            if (category == "Duplicates") filtered = filtered.OrderBy(e => e.Duplicate);
            if (category is "Large files" or "App cleanup" or "App files" or "App category") filtered = filtered.OrderByDescending(e => e.Size);
            table.ItemsSource = filtered.ToList();
            if (folderFilter != null) folderFilter.Content = T(folderOnly == null ? "Show files in this folder" : "Clear folder filter");
        }
        void Toggle(bool value)
        {
            var rows = table.SelectedItems.Count > 1 ? table.SelectedItems.Cast<Entry>() : table.ItemsSource.Cast<Entry>();
            foreach (var e in rows.Where(e => e.CanSelect && (!value || !e.RequiresRiskConfirmation))) e.Selected = value;
        }
    }

    async Task Preview(Entry? entry)
    {
        if (entry == null) return;
        try
        {
            bool placeholder = (entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0;
            var image = !placeholder && entry.Kind is Kind.Image or Kind.Video ? await RunSta(() => Native.Thumbnail(entry.Path)) : null;
            var content = new DockPanel { Margin = new(17) };
            var rule = policy?.RuleFor(entry);
            string source = rule == null ? "—" : $"{rule.Tier} · {T(rule.Name)} · {rule.Source}";
            var info = Stack(Label(entry.Name, 17, true), Label(entry.Path), Label($"{entry.Status}  ·  {T("File size")} {entry.SizeText}  ·  {T("Allocated on disk")} {entry.AllocationText}"),
                Label($"{T("Modified")} {entry.LocalTime:g}  ·  {T("File attributes")} {entry.Attributes}"),
                Label($"{T("Created")} {entry.LocalCreated:g}    {T("Modified")} {entry.LocalTime:g}"),
                Label($"{T("Attributes")} {entry.Attributes}    {T("Rule source")} {source}"),
                Row(Button("Open file", () => Launch(entry.Path)), Button("Open folder", () => Launch(entry.Folder))));
            DockPanel.SetDock(info, Dock.Bottom);
            content.Children.Add(info);
            content.Children.Add(image == null ? Label(entry.Icon, 42) : new Image { Source = image, Stretch = Stretch.Uniform });
            Dialog(entry.Name, 560, 420, content).ShowDialog();
        }
        catch (Exception e) { Error(e); }
    }

    Window Dialog(string name, int width, int height, UIElement content)
    {
        var dialog = new Window { Owner = this, Title = name, Width = width, Height = height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = content };
        foreach (var key in Resources.Keys) dialog.Resources[key] = Resources[key];
        dialog.SetResourceReference(BackgroundProperty, "Base");
        return dialog;
    }

    static Task<T> RunSta<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(work()); }
            catch (Exception e) { done.SetException(e); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }
}
