using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cleaner;

public partial class MainWindow
{
    static DataGrid SpaceGrid(IEnumerable<SpaceRow> rows, string tail = "Path")
    {
        var table = new DataGrid { ItemsSource = rows.ToArray() };
        table.Columns.Add(Column("Name", nameof(SpaceRow.Name), 182));
        table.Columns.Add(Column("Allocated on disk", nameof(SpaceRow.Disk), 115, sort: nameof(SpaceRow.Bytes)));
        table.Columns.Add(Column("File size", nameof(SpaceRow.FileSize), 104, sort: nameof(SpaceRow.Logical)));
        table.Columns.Add(Column("Files scanned", nameof(SpaceRow.Count), 79, sort: "Usage.Files"));
        table.Columns.Add(Column(tail, tail == "Path" ? nameof(SpaceRow.Path) : nameof(SpaceRow.Note),
            new DataGridLength(1, DataGridLengthUnitType.Star)));
        return table;
    }

    static IEnumerable<SpaceRow> Ranked(Dictionary<string, SpaceUsage> data, bool names, int limit = 300) =>
        data.OrderByDescending(x => x.Value.Allocated).ThenByDescending(x => x.Value.Logical).Take(limit)
            .Select(x => names ? new SpaceRow(T(x.Key), "", x.Value) :
                new SpaceRow(Path.GetFileName(x.Key), x.Key, x.Value));

    FrameworkElement Analysis()
    {
        if (space.Scan is not { } scan) return Label(T("Scan C:"));
        var drive = new DriveInfo(@"C:\");
        long used = drive.TotalSize - drive.TotalFreeSpace;
        var cards = Row(Metric("Allocated on disk", Format.Bytes(space.Total.Allocated)),
            Metric("File size", Format.Bytes(space.Total.Logical)), Metric("No allocation reading", (space.Total.Files - space.Total.Measured).ToString("N0")));
        if (Policy.Equal(scan.Scope, @"C:\"))
            cards.Children.Add(Metric("Volume usage difference", Format.Bytes(used - space.Total.Allocated)));
        var note = Label($"{scan.Scope}     {T("Access denied")} {scan.Denied:N0}     " +
            $"{T("Link paths")} {scan.Linked:N0}     {T("Hard-link aliases counted once")} {space.HardLinkAliases:N0}     " +
            $"{T("Excluded paths")} {scan.Excluded:N0}");
        if (scan.RefreshedScope is { } refreshed) note.Text += $"{Environment.NewLine}{T("Last folder refresh")}  {refreshed}";
        note.Margin = new(0, 0, 0, 10);
        var tabs = new TabControl();
        Add("Space categories", SpaceGrid(Ranked(space.Categories, names: true).Select(r => r with
        {
            Note = used == 0 ? "—" : $"{(double)r.Bytes / used:P1}"
        }), "%"));
        Add("Folder tree", FolderTree());
        Add("Folders by size", SpaceGrid(Ranked(space.Folders, names: false).Where(r => !Policy.Equal(r.Path, scan.Scope))));
        Add("File types", SpaceGrid(Ranked(space.Types, names: true).Select(r => r with
        {
            Note = space.Total.Allocated == 0 ? "—" : $"{(double)r.Bytes / space.Total.Allocated:P1}"
        }), "%"));
        Add("Largest files", SpaceGrid(space.Large));
        Add("App cache usage", SpaceGrid(Ranked(space.Caches, names: true), "Safety"));
        Add("User folders", SpaceGrid(Ranked(space.Users, names: false)));
        Add("Hidden folders", SpaceGrid(Ranked(space.Hidden, names: false)));
        var panel = new DockPanel();
        var top = Stack(cards, CategoryBar(), note);
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(tabs);
        return panel;

        void Add(string name, FrameworkElement content) => tabs.Items.Add(new TabItem { Header = T(name), Content = content });
    }

    FrameworkElement CategoryBar()
    {
        var bar = new Grid { Height = 11, Margin = new(0, 0, 0, 9), HorizontalAlignment = HorizontalAlignment.Stretch };
        string[] palette = ["#2F77DF", "#2F9F88", "#D38434", "#725BCC", "#49A5C2", "#BB6278", "#709148"];
        int index = 0;
        foreach (var row in Ranked(space.Categories, names: true).Where(row => row.Bytes > 0))
        {
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(row.Bytes, GridUnitType.Star) });
            var segment = new Border
            {
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette[index % palette.Length])),
                ToolTip = $"{row.Name}  {row.Disk}"
            };
            Grid.SetColumn(segment, index++);
            bar.Children.Add(segment);
        }
        return bar;
    }

    FrameworkElement FolderTree()
    {
        var tree = new TreeView();
        tree.SetResourceReference(Control.BackgroundProperty, "Panel");
        VirtualizingStackPanel.SetIsVirtualizing(tree, true);
        VirtualizingStackPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        if (space.Scan is { } scan)
        {
            var root = Folder(scan.Scope);
            tree.Items.Add(root);
            root.IsExpanded = true;
        }
        return tree;

        TreeViewItem Folder(string path)
        {
            var usage = space.Folders.GetValueOrDefault(path);
            var node = new TreeViewItem
            {
                Header = Label($"{(Path.GetFileName(path) is { Length: > 0 } name ? name : path)}    {Format.Bytes(usage.Allocated)}"),
                ToolTip = path
            };
            if (!space.Children.Contains(path)) return node;
            node.Items.Add("");
            node.Expanded += (_, args) =>
            {
                if (!ReferenceEquals(args.OriginalSource, node) || node.Items.Count != 1 || node.Items[0] is not string) return;
                node.Items.Clear();
                foreach (string child in space.Children[path].OrderByDescending(p => space.Folders[p].Allocated))
                    node.Items.Add(Folder(child));
            };
            return node;
        }
    }

    sealed record AppRow(string Name, long Bytes, long Cache, long Deep, long Protected, long Media)
    {
        public string Disk => Format.Bytes(Bytes);
        public string SafeSize => Format.Bytes(Cache);
        public string DeepSize => Format.Bytes(Deep);
        public string ProtectedSize => Format.Bytes(Protected);
        public string MediaSize => Format.Bytes(Media);
    }

    FrameworkElement SoftwareView()
    {
        var programs = new DataGrid
        {
            ItemsSource = space.ProgramsUsage.OrderByDescending(app => app.Value.Allocated)
                .Select(app => new AppRow(app.Key, app.Value.Allocated,
                    space.ProgramCache.GetValueOrDefault(app.Key).Allocated, space.ProgramDeep.GetValueOrDefault(app.Key).Allocated,
                    space.ProgramProtected.GetValueOrDefault(app.Key).Allocated,
                    space.ProgramMedia.GetValueOrDefault(app.Key).Allocated)).ToArray()
        };
        programs.Columns.Add(Column("Name", nameof(AppRow.Name), new DataGridLength(1, DataGridLengthUnitType.Star)));
        programs.Columns.Add(Column("Allocated on disk", nameof(AppRow.Disk), 140, sort: nameof(AppRow.Bytes)));
        programs.Columns.Add(Column("Safe candidates", nameof(AppRow.SafeSize), 135, sort: nameof(AppRow.Cache)));
        programs.Columns.Add(Column("Deep candidates", nameof(AppRow.DeepSize), 135, sort: nameof(AppRow.Deep)));
        programs.Columns.Add(Column("Protected data", nameof(AppRow.ProtectedSize), 120, sort: nameof(AppRow.Protected)));
        programs.Columns.Add(Column("Media and projects", nameof(AppRow.MediaSize), 128, sort: nameof(AppRow.Media)));
        var detail = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = Label(T("Select an app to see its folders"))
        };
        programs.SelectionChanged += (_, _) =>
        {
            if (programs.SelectedItem is not AppRow row || !space.ProgramFolders.TryGetValue(row.Name, out var folders)) return;
            var rows = folders.Values.OrderByDescending(x => x.Bytes).Select(x => x with { Note = T(x.Note) });
            var list = SpaceGrid(rows, "Safety");
            list.Columns.Add(Column("Path", nameof(SpaceRow.Path), 260));
            var info = Stack(Label(row.Name, 17, true), Label(T("App folder attribution is based on known paths and install records.")));
            var actions = Row(Button("App cleanup", () => { softwareFilter = row.Name; Navigate("Deep clean", "App cleanup"); },
                    !Busy),
                Button("Open folder", () => { if (list.SelectedItem is SpaceRow item) Launch(item.Path); }));
            if (SpecialtyStorage.IsSpecialty(row.Name))
                actions.Children.Add(Button("App storage guidance", () => MessageBox.Show(this,
                    T(row.Name is "WeChat" or "QQ" ? "Chat app storage guidance" : "Editor app storage guidance"), T(row.Name))));
            var dock = new DockPanel();
            DockPanel.SetDock(info, Dock.Top);
            DockPanel.SetDock(actions, Dock.Bottom);
            dock.Children.Add(info);
            dock.Children.Add(actions);
            dock.Children.Add(list);
            detail.Content = dock;
            if (space.SpecialtyGroups.TryGetValue(row.Name, out var grouped))
            {
                var categories = new DataGrid
                {
                    ItemsSource = grouped.OrderByDescending(x => x.Value.Allocated)
                        .Select(item => new AppCategoryRow(item.Key, item.Value)).ToArray()
                };
                categories.Columns.Add(Column("Name", nameof(AppCategoryRow.Caption), 170));
                categories.Columns.Add(Column("Account folder", "Item.Account", 125));
                categories.Columns.Add(Column("Allocated on disk", nameof(AppCategoryRow.Disk), 108, sort: "Usage.Allocated"));
                categories.Columns.Add(Column("Files scanned", nameof(AppCategoryRow.Count), 85, sort: "Usage.Files"));
                categories.Columns.Add(Column("Path", "Item.AppPath", new DataGridLength(1, DataGridLengthUnitType.Star)));
                var browse = Button("View app category files", ViewCategory, enabled: false, primary: true);
                categories.SelectionChanged += (_, _) => browse.IsEnabled = !Busy && categories.SelectedItem is AppCategoryRow;
                categories.MouseDoubleClick += (_, _) => ViewCategory();
                var view = new DockPanel();
                DockPanel.SetDock(browse, Dock.Bottom);
                view.Children.Add(browse);
                view.Children.Add(categories);
                var tabs = new TabControl();
                tabs.Items.Add(new TabItem { Header = T("App storage categories"), Content = view });
                tabs.Items.Add(new TabItem { Header = T("Folders by size"), Content = dock });
                detail.Content = tabs;

                void ViewCategory()
                {
                    if (Busy || categories.SelectedItem is not AppCategoryRow selected) return;
                    softwareFilter = row.Name;
                    specialtyFilter = selected.Item;
                    Navigate("Deep clean", "App files");
                }
            }
        };
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
        layout.RowDefinitions.Add(new RowDefinition());
        var splitter = new GridSplitter { Height = 6, HorizontalAlignment = HorizontalAlignment.Stretch };
        Grid.SetRow(splitter, 1);
        Grid.SetRow(detail, 2);
        layout.Children.Add(programs);
        layout.Children.Add(splitter);
        layout.Children.Add(detail);
        var views = new TabControl();
        views.Items.Add(new TabItem { Header = T("Software space"), Content = layout });
        var locations = new DataGrid
        {
            ItemsSource = policy?.Software.Locations.OrderBy(x => x.App).Select(x => new
            {
                App = T(x.App), x.Path, Scope = T(x.Scope), Evidence = T(x.Evidence)
            }).ToArray()
        };
        locations.Columns.Add(Column("Name", "App", 125));
        locations.Columns.Add(Column("Storage scope", "Scope", 155));
        locations.Columns.Add(Column("Rule source", "Evidence", 148));
        locations.Columns.Add(Column("Path", "Path", new DataGridLength(1, DataGridLengthUnitType.Star)));
        views.Items.Add(new TabItem { Header = T("App storage locations"), Content = locations });
        return views;
    }

    internal bool VerifySpecialtyTabs(Policy testPolicy, ScanResult snapshot)
    {
        settings.ExpertMode = true;
        policy = testPolicy;
        files = snapshot.Files;
        ApplyReport(SpaceReport.Build(snapshot, testPolicy.Software, CancellationToken.None), []);
        var view = (TabControl)SoftwareView();
        if (view.Items[0] is not TabItem { Content: Grid overview }) return false;
        var programs = overview.Children.OfType<DataGrid>().Single();
        var detail = overview.Children.OfType<ContentControl>().Single();
        var products = programs.ItemsSource.Cast<AppRow>().Where(row => SpecialtyStorage.IsSpecialty(row.Name)).ToArray();
        if (products.Length != SpecialtyStorage.Apps.Length) return false;
        foreach (AppRow product in products)
        {
            programs.SelectedItem = product;
            if (detail.Content is not TabControl categories ||
                categories.Items[0] is not TabItem { Content: DockPanel categoryLayout }) return false;
            var table = categoryLayout.Children.OfType<DataGrid>().Single();
            var row = table.ItemsSource.Cast<AppCategoryRow>().First();
            table.SelectedItem = row;
            var open = categoryLayout.Children.OfType<Button>().Single();
            if (!open.IsEnabled) return false;
            open.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            if (category != "App files" || Body.Content is not DockPanel fileLayout ||
                fileLayout.Children.OfType<DataGrid>().Single().ItemsSource is not List<Entry> listed ||
                listed.Count != row.Usage.Files) return false;
        }
        return true;
    }

    sealed record AppCategoryRow(SpecialtyItem Item, SpaceUsage Usage)
    {
        public string Caption => T(Item.Category);
        public string Disk => Format.Bytes(Usage.Allocated);
        public string Count => Usage.Files.ToString("N0");
    }

    FrameworkElement Findings()
    {
        var details = SpaceGrid(space.Clues.Values.OrderByDescending(x => x.Bytes).Take(400)
            .Select(row => row with { Note = T(row.Note) }), "Safety");
        details.Columns.Add(Column("Path", nameof(SpaceRow.Path), 255));
        return details;
    }
}
