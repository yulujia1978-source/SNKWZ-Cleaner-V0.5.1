using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Cleaner;

public partial class MainWindow
{
    static readonly (string Title, string Short, string Icon, string Color, string Description)[] DashboardCategories =
    [
        ("Windows junk", "Windows", "⊞", "#2988EF", "Temporary files, thumbnails, and error reports"),
        ("General app caches", "App caches", "▦", "#A98AE9", "Browser and application temporary data"),
        ("WeChat", "WeChat", "☏", "#80D987", "Reviewed WeChat caches and logs"),
        ("QQ", "QQ", "♟", "#FFCD5E", "Reviewed QQ caches and logs"),
        ("Jianying", "Jianying", "✂", "#F78AC8", "Reviewed Jianying caches and logs"),
        ("CapCut", "CapCut", "⋈", "#9ADCF7", "Reviewed CapCut caches and logs"),
        ("My pictures", "Image", "▧", "#B8C4D3", "Review personal files individually"),
        ("My videos", "Video", "▶", "#779DBD", "Review personal files individually")
    ];
    readonly HashSet<string> expandedDashboardGroups = ["WeChat"];
    bool dashboardToolsOpen;
    TimeSpan? lastScanDuration;
    SpaceReport? dashboardSource;
    Entry[][] dashboardEntries = [];

    static SolidColorBrush Paint(string hex) => new((Color)ColorConverter.ConvertFromString(hex));
    static LinearGradientBrush Gradient(string start, string end) =>
        new(Paint(start).Color, Paint(end).Color, new Point(0, 0), new Point(1, .65));
    static long DisplayBytes(IEnumerable<Entry> entries) => entries.Sum(e => e.Allocation ?? e.Size);

    Entry[][] DashboardEntries()
    {
        if (ReferenceEquals(dashboardSource, space)) return dashboardEntries;
        var sets = DashboardCategories.Select(_ => new List<Entry>()).ToArray();
        var owners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in files)
        {
            if (!entry.CanSelect) continue;
            if (entry.Level == AccessLevel.Personal)
            {
                if (entry.Kind == Kind.Image) sets[6].Add(entry);
                if (entry.Kind == Kind.Video) sets[7].Add(entry);
                continue;
            }
            if (!entry.CanAutoClean) continue;
            int index;
            if (entry.Group is "WindowsTemp" or "UserTemp" or "Thumbnails" or "ErrorReports" or "CrashDumps" or
                "User WER archive" or "Windows archived WER dumps" or "User Temp nested temporary files" or
                "Windows Temp nested temporary files" or "Windows Temp archived setup logs" or "Windows Temp WER dumps")
                index = 0;
            else if (!owners.TryGetValue(entry.Folder, out index))
            {
                string? name = policy?.Software.Locate(entry.Folder)?.Name;
                int app = Array.IndexOf(SpecialtyStorage.Apps, name);
                index = app == -1 ? 1 : app + 2;
                owners.Add(entry.Folder, index);
            }
            sets[index].Add(entry);
        }
        dashboardSource = space;
        return dashboardEntries = sets.Select(set => set.ToArray()).ToArray();
    }

    FrameworkElement Dashboard(bool beginner)
    {
        bool scanned = space.Scan != null;
        var sets = DashboardEntries();
        var sizes = sets.Select(DisplayBytes).ToArray();
        var cleanup = sets.Take(6).SelectMany(set => set).ToArray();
        var pending = beginner ? beginnerPreview.ToHashSet() : null;
        string Size(long bytes) => scanned ? Format.Bytes(bytes) : "—";
        var selectedSize = AccentText("", 34);
        var selectionCount = Label("", 15, true);
        var reviewedTotal = DisplayBytes(cleanup);
        var scan = Button(scanned ? "Scan again" : "Scan C:", async () => await Scan(beginnerScan: beginner), !Busy, !scanned);
        scan.Margin = new(0);
        var clean = Button(beginner ? "Confirm cleanup" : "Clean selected junk", () =>
        {
            if (beginner) _ = ConfirmBeginnerCleanup();
            else ConfirmSelection(onlyReviewed: true);
        }, primary: true);
        NameDashboardControl(clean, beginner ? "Confirm cleanup" : "Clean selected junk");
        clean.Margin = new(0);
        clean.FontSize = 19;
        clean.Padding = new(12, 18, 12, 18);

        var tools = DashboardTools(beginner, scanned, reviewedTotal);
        var table = new StackPanel();
        var groupRows = new FrameworkElement[sets.Length];
        var checkboxes = new List<(CheckBox Control, Entry[] Entries)>();
        var rows = DashboardCard(table, new Thickness(0));
        var chart = Distribution(sizes, scanned);
        var advice = DashboardAdvice(beginner);
        var right = Stack(chart, advice);
        var grid = new Grid();
        grid.Children.Add(rows);
        grid.Children.Add(right);
        var body = Stack(beginner ? BeginnerDriveHero(scan) : ExpertScanHero(scan, selectedSize, scanned, cleanup.Length, Size(reviewedTotal)));
        var scroll = Scroll(body);
        UniformGrid? tiles = null;
        if (!beginner)
        {
            tiles = new UniformGrid { Columns = 9, Margin = new(0, 0, -10, 7) };
            for (int i = 0; i < sets.Length; i++)
            {
                int index = i;
                var meta = DashboardCategories[index];
                var tile = Button(meta.Short, () => OpenTile(index), !Busy && scanned);
                var tileName = Label(T(meta.Short), 13);
                tileName.TextAlignment = TextAlignment.Center;
                var tileSize = Label(Size(sizes[index]), 12, true);
                tileSize.TextAlignment = TextAlignment.Center;
                tile.Content = Stack(DashboardIcon(meta.Icon), tileName, tileSize);
                tile.Padding = new(4, 8, 4, 8);
                tile.Margin = new(0, 0, 10, 9);
                NameDashboardControl(tile, meta.Short);
                tiles.Children.Add(tile);
            }
            var more = Button("More", () => { tools.IsExpanded = true; tools.BringIntoView(); }, !Busy);
            more.Content = Stack(DashboardIcon("•••"), Label(T("More"), 13));
            more.Margin = new(0, 0, 10, 9);
            tiles.Children.Add(more);
            body.Children.Add(tiles);
            right.Children.Add(clean);
        }
        body.Children.Add(grid);
        var screen = new DockPanel();
        if (beginner)
        {
            var footer = new Grid { Margin = new(0) };
            footer.ColumnDefinitions.Add(new() { Width = new(62, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new() { Width = new(38, GridUnitType.Star) });
            footer.Children.Add(selectionCount);
            Grid.SetColumn(clean, 1);
            footer.Children.Add(clean);
            var footerCard = DashboardCard(footer, new(15));
            footerCard.Margin = new(0, 9, 0, 0);
            footerCard.Visibility = scanned ? Visibility.Visible : Visibility.Collapsed;
            DockPanel.SetDock(footerCard, Dock.Bottom);
            screen.Children.Add(footerCard);
            if (beginnerResult is { } result)
                body.Children.Add(DashboardCard(Stack(
                    Label($"{T("Deleted")}  {result.Deleted:N0}   {T("Skipped")}  {result.Skipped:N0}   {T("Failed")}  {result.Failed:N0}"),
                    Label($"{T("Observed C: free-space change")}  {Format.Bytes(result.FreeDelta)}")), new(15)));
        }
        body.Children.Add(tools);
        FillRows();
        UpdateSelection();
        Resize(Width);
        scroll.SizeChanged += (_, _) => Resize(ActualWidth);
        screen.Children.Add(scroll);
        return screen;

        void Resize(double width)
        {
            bool narrow = width < 1150;
            if (grid.Tag is bool previous && previous == narrow) return;
            grid.Tag = narrow;
            if (tiles != null) tiles.Columns = narrow ? 5 : 9;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            if (narrow)
            {
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            }
            else
            {
                grid.ColumnDefinitions[0].Width = new(beginner ? 1.95 : 2.35, GridUnitType.Star);
                grid.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star), MinWidth = 335 });
            }
            Grid.SetRow(right, narrow ? 1 : 0);
            Grid.SetColumn(right, narrow ? 0 : 1);
            right.Margin = narrow ? new(0, 16, 0, 0) : new(18, 0, 0, 0);
        }

        void OpenTile(int index)
        {
            if (index >= 6) Navigate("File manager", DashboardCategories[index].Title);
            else
            {
                expandedDashboardGroups.Add(DashboardCategories[index].Title);
                FillRows();
                groupRows[index].BringIntoView();
            }
        }

        bool IsSelected(Entry e) => pending?.Contains(e) ?? e.Selected;
        void UpdateSelection()
        {
            var selected = pending?.AsEnumerable() ?? cleanup.Where(e => e.Selected);
            long bytes = DisplayBytes(selected);
            int count = selected.Count();
            selectedSize.Text = Size(bytes);
            selectionCount.Text = "✓  " + string.Format(T("{0:N0} items selected"), count);
            string action = beginner ? "Confirm cleanup" : "Clean selected junk";
            clean.Content = !scanned ? T(action) : $"{T(action)}  ({Format.Bytes(bytes)})";
            if (beginner && !scanned) clean.Visibility = Visibility.Collapsed;
            clean.IsEnabled = !Busy && count != 0;
            foreach (var (checkbox, entries) in checkboxes)
            {
                int checkedCount = entries.Count(IsSelected);
                checkbox.IsChecked = checkedCount == 0 ? false : checkedCount == entries.Length ? true : null;
            }
        }

        void FillRows()
        {
            table.Children.Clear();
            checkboxes.Clear();
            if (!beginner)
                table.Children.Add(DashboardHeader());
            for (int i = 0; i < sets.Length; i++)
            {
                var entries = sets[i];
                var meta = DashboardCategories[i];
                bool media = i >= 6;
                bool expanded = expandedDashboardGroups.Contains(meta.Title);
                var inspection = space.SpecialtyGroups.TryGetValue(meta.Title, out var categories)
                    ? categories.Where(pair => pair.Key.Category is not ("Safe candidates" or "Deep candidates"))
                        .GroupBy(pair => pair.Key.Category).OrderBy(group => T(group.Key))
                        .Select(group => (Name: group.Key, Usage: group.Select(pair => pair.Value).Aggregate((a, b) => a.Add(b)),
                            Entries: space.SpecialtyFiles.GetValueOrDefault((meta.Title, group.Key)) ?? []))
                        .ToArray()
                    : [];
                Action? disclose = media ? () => Navigate("File manager", meta.Title) : entries.Length + inspection.Length == 0 ? null : () =>
                {
                    if (!expandedDashboardGroups.Remove(meta.Title)) expandedDashboardGroups.Add(meta.Title);
                    FillRows();
                };
                groupRows[i] = BuildRow(meta.Title, meta.Description, meta.Icon, entries, Size(sizes[i]),
                    media, expanded, disclose, child: false, alternate: i % 2 == 1);
                table.Children.Add(groupRows[i]);
                if (!media && expanded)
                {
                    if (SpecialtyStorage.IsSpecialty(meta.Title))
                        table.Children.Add(BuildRow("View app files", "", "", [], "",
                            false, false, () => OpenApp(meta.Title), child: true, alternate: i % 2 == 1, manualGroup: true));
                    foreach (var child in ChildGroups(entries))
                        table.Children.Add(BuildRow(child.Key, "", "", child.ToArray(), Size(DisplayBytes(child)),
                            false, false, null, child: true, alternate: i % 2 == 1));
                    foreach (var (name, usage, candidates) in inspection)
                        table.Children.Add(BuildRow(name, "", "", candidates, usage.Measured == 0 ? "—" : Size(usage.Allocated),
                            false, false, () => OpenApp(meta.Title, name), child: true, alternate: i % 2 == 1, manualGroup: true));
                }
            }
        }

        void OpenApp(string app, string? group = null)
        {
            softwareFilter = app;
            specialtyCategory = group;
            Navigate("Deep clean", group == null ? "App cleanup" : "App category");
        }

        FrameworkElement BuildRow(string title, string description, string icon, IReadOnlyList<Entry> entries, string bytes,
            bool media, bool expanded, Action? open, bool child, bool alternate, bool manualGroup = false)
        {
            var layout = DashboardRowGrid(beginner);
            layout.MinHeight = child ? (beginner ? 42 : 29) : beginner ? 66 : 48;
            layout.Margin = new(child ? 37 : 12, child ? 3 : 5, 12, child ? 3 : 5);
            if (open != null)
            {
                var arrow = DashboardLink(expanded && !media ? "⌄" : "›", open, !Busy && (!media || scanned));
                arrow.FontSize = 18;
                NameDashboardControl(arrow, media ? "View files ›" : expanded ? "Collapse details" : "Expand details");
                Put(layout, arrow, beginner ? 6 : 0);
            }
            var selectable = media || manualGroup ? [] : beginner ? AutomaticCandidates(entries) : entries.Where(e => e.CanAutoClean).ToArray();
            if (selectable.Length != 0)
            {
                int count = selectable.Count(IsSelected);
                var checkbox = new CheckBox { IsEnabled = !Busy, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, IsChecked = count == 0 ? false : count == selectable.Length ? true : null };
                checkboxes.Add((checkbox, selectable));
                AutomationProperties.SetName(checkbox, T(title));
                checkbox.Click += (_, _) =>
                {
                    bool value = !selectable.All(IsSelected);
                    foreach (var entry in selectable)
                    {
                        if (pending == null) entry.Selected = value;
                        else if (value) pending.Add(entry);
                        else pending.Remove(entry);
                    }
                    if (pending != null) beginnerPreview = cleanup.Where(pending.Contains).ToArray();
                    UpdateSelection();
                };
                Put(layout, checkbox, beginner ? 0 : 1);
            }
            if (!child) Put(layout, DashboardIcon(icon), 2);
            var nameText = Label(T(title), child ? 13 : 16, !child);
            FrameworkElement name = nameText;
            if (open != null)
            {
                var link = DashboardLink(title, open, !Busy && (!media || scanned));
                link.Content = nameText;
                if (media) NameDashboardControl(link, title);
                name = link;
            }
            var caption = Stack(name);
            caption.VerticalAlignment = VerticalAlignment.Center;
            if (description.Length != 0) caption.Children.Add(MutedText(T(description), 12));
            Put(layout, caption, 3);
            Put(layout, Label(bytes, child ? 13 : 15, true), 4);
            bool safe = entries.Any(e => e.DefaultSelected);
            bool deep = entries.Any(e => !e.DefaultSelected);
            if (entries.Count > 0 || media)
                Put(layout, DashboardBadge(manualGroup ? entries.Any(e => e.CanManualDelete && e.RequiresRiskConfirmation) ? "Risk" :
                    entries.Any(e => e.CanManualDelete) ? "Manual" : "ReadOnly" :
                    media ? "Personal" : safe && deep ? "Mixed" : safe ? "Safe" : "Deep", beginner), 5);
            if (!beginner && !child && (media || safe || deep))
                Put(layout, MutedText(T(media ? "Review files" : deep ? "Manually select" : "Recommended"), 12), 6);
            var frame = new Border { Child = layout, BorderThickness = new(0, 0, 0, 1) };
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            if (alternate) frame.SetResourceReference(Border.BackgroundProperty, "Soft");
            return frame;
        }
    }

    static IEnumerable<IGrouping<string, Entry>> ChildGroups(Entry[] entries) =>
        entries.GroupBy(entry => entry.Group.Length == 0 ? "Reviewed files" : entry.Group).OrderBy(group => T(group.Key));

    static DockPanel HeroLayout(string icon)
    {
        var orb = new Border
        {
            Width = 82, Height = 82, CornerRadius = new(41), BorderThickness = new(9),
            BorderBrush = Paint("#B8D7FF"), Background = Gradient("#81BAFF", "#0870EE"),
            Margin = new(0, 0, 24, 0)
        };
        var symbol = Label(icon, 37, true);
        symbol.Foreground = Brushes.White;
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        orb.Child = symbol;
        var layout = new DockPanel();
        DockPanel.SetDock(orb, Dock.Left);
        layout.Children.Add(orb);
        return layout;
    }

    FrameworkElement BeginnerDriveHero(Button scan)
    {
        var layout = HeroLayout("▣");
        var drive = new DriveInfo(@"C:\");
        long used = drive.TotalSize - drive.TotalFreeSpace;
        long free = drive.AvailableFreeSpace;
        var freeSpace = Stack(Label(T("Available on C:"), 15, true), AccentText(Format.Bytes(free), 36));
        freeSpace.Margin = new(0, 0, 26, 0);
        freeSpace.VerticalAlignment = VerticalAlignment.Center;
        layout.Children.Add(freeSpace);
        var summary = new DockPanel();
        var percentage = Label($"{(double)used / drive.TotalSize:P1} {T("Used")}", 14, true);
        DockPanel.SetDock(percentage, Dock.Right);
        summary.Children.Add(percentage);
        summary.Children.Add(Label(T("C: drive usage"), 15, true));
        var meter = new ProgressBar
        {
            Maximum = drive.TotalSize, Value = used, Height = 15, Foreground = Paint("#0BB13D"),
            Background = Paint("#DCE3EB"), BorderThickness = new(0), Margin = new(0, 10, 0, 8)
        };
        var driveInfo = Stack(summary, meter,
            Label($"{T("Capacity")} {Format.Bytes(drive.TotalSize)}   |   {T("Used")} {Format.Bytes(used)}   |   {T("Available")} {Format.Bytes(free)}", 13));
        scan.Margin = new(16, 0, 0, 0);
        scan.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(scan, Dock.Right);
        layout.Children.Add(scan);
        driveInfo.VerticalAlignment = VerticalAlignment.Center;
        layout.Children.Add(driveInfo);
        return HeroCard(layout);
    }

    FrameworkElement ExpertScanHero(Button scan, TextBlock selected, bool scanned, int candidates, string total)
    {
        var layout = HeroLayout(Busy ? "⌕" : "✓");
        var heroMetrics = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Orientation = Orientation.Horizontal };
        selected.Margin = new(0, 2, 0, 0);
        var outcome = Stack(Label(T(status), 27, true),
            Label(scanned ? string.Format(T("{0:N0} cleanup candidates found"), candidates) : T("The scan only checks files."), 13));
        if (space.Scan is { } scanResult)
        {
            string duration = lastScanDuration is { } elapsed ? elapsed.ToString(@"hh\:mm\:ss") : "—";
            string timeLabel = scanResult.RefreshedScope != null ? "Refresh duration" : "Scan duration";
            outcome.Children.Add(MutedText($"{T(timeLabel)} {duration}    |    {T("Scan scope")} {scanResult.Scope}", 12));
        }
        foreach (var item in new FrameworkElement[] { outcome, Stack(Label(T("Selected cleanup"), 13), selected),
                     Stack(Label(T("Total cleanup candidates"), 13), Label(total, 34, true)), scan })
        {
            item.Margin = new(0, 2, 20, 2);
            item.VerticalAlignment = VerticalAlignment.Center;
            if (item == outcome) item.MaxWidth = 300;
            heroMetrics.Children.Add(item);
        }
        layout.Children.Add(heroMetrics);
        return HeroCard(layout);
    }

    Border HeroCard(DockPanel layout)
    {
        var card = DashboardCard(layout, new(25, 19, 18, 19));
        card.SetResourceReference(Border.BackgroundProperty, "Hero");
        card.CornerRadius = new(13);
        card.Margin = new(0, 0, 0, 18);
        return card;
    }

    FrameworkElement DashboardAdvice(bool beginner)
    {
        var content = Stack(Label(T(beginner ? "Cleanup notes" : "Cleanup advice"), 20, true));
        foreach (var (icon, title, guidance) in new[]
        {
            ("✓", "Safe cleanup", "Only verified temporary data is selected for quick cleanup."),
            ("▤", "Deep candidates", "Optional caches may be rebuilt after cleaning."),
            ("▧", "Personal files", "Photos and videos require individual selection."),
            ("ⓘ", "Important", "Windows components are locked. Chats and projects require a separate risk confirmation.")
        })
        {
            var iconText = DashboardIcon(icon);
            iconText.FontSize = 21;
            iconText.Margin = new(0, 0, 10, 0);
            var row = new DockPanel { Margin = new(0, 0, 0, 0) };
            row.Children.Add(iconText);
            var detail = MutedText(T(guidance), 12);
            detail.Margin = new(0, 3, 0, 0);
            row.Children.Add(Stack(Label(T(title), 14, true), detail));
            var line = new Border { Child = row, Padding = new(0, 10, 0, 10), BorderThickness = new(0, 1, 0, 0) };
            line.SetResourceReference(Border.BorderBrushProperty, "Line");
            if (content.Children.Count == 1) line.Margin = new(0, 9, 0, 0);
            content.Children.Add(line);
        }
        return DashboardCard(content, new(15));
    }

    Expander DashboardTools(bool beginner, bool scanned, long reviewedTotal)
    {
        var shortcuts = Row(Button("Empty C: Recycle Bin", EmptySystemRecycleBin, !Busy));
        if (beginner)
        {
            shortcuts.Children.Add(Button("File manager", () => Navigate("File manager", "All"), !Busy && scanned));
            shortcuts.Children.Add(DashboardShortcut("Deep candidates",
                Format.Bytes(DisplayBytes(DashboardEntries().Take(6).SelectMany(set => set).Where(IsOptionalCleanup))),
                () => Navigate("Deep clean", "Deep candidates"), scanned));
        }
        else
        {
            shortcuts.Children.Add(Button("See my large files", () => Navigate("File manager", "Space files"), !Busy && scanned));
            shortcuts.Children.Add(Button("Recycle Bin", () => Launch("shell:RecycleBinFolder"), !Busy));
            shortcuts.Children.Add(Button("All items", () => Navigate("Deep clean", "All items"), !Busy && scanned));
            shortcuts.Children.Add(Button("Scan folder", async () => await ScanFolder(), !Busy));
            shortcuts.Children.Add(Button("Refresh one folder", async () => await ScanFolder(refresh: true), !Busy && scanned));
        }
        var details = Row();
        if (beginner)
        {
            details.Children.Add(Metric("App cache usage", Format.Bytes(space.Caches.Values.Sum(u => u.Allocated))));
            details.Children.Add(Metric("Large files", Format.Bytes(space.LargeUsage.Allocated)));
        }
        else
        {
            details.Children.Add(DashboardShortcut("Safe candidates", Format.Bytes(reviewedTotal),
                () => Navigate("Deep clean", "Reviewed files"), scanned));
            details.Children.Add(DashboardShortcut("Review files", Format.Bytes(files.Where(IsForReview).Sum(e => e.Size)),
                () => Navigate("File manager", "Review files"), scanned));
        }
        details.Children.Add(Metric("Files scanned", scanned ? files.Count.ToString("N0") : "—"));
        details.Children.Add(Metric("Skipped paths", scanned ? skipped.ToString("N0") : "—"));
        details.Children.Add(Metric("Last cleanup", History.Load().FirstOrDefault()?.Time.ToLocalTime().ToString("g") ?? "—"));
        var panel = Stack(shortcuts);
        if (!beginner) panel.Children.Add(WindowsCleanupActions());
        panel.Children.Add(details);
        if (scanned)
        {
            var permissions = Row();
            foreach (string key in new[] { "Verified safe files", "Manual cleanup", "High risk", "Windows protection" })
                permissions.Children.Add(Metric(key, Format.Bytes(space.ManualUsage.GetValueOrDefault(key).Allocated)));
            panel.Children.Add(permissions);
        }
        var section = new Expander { Header = T("Scan details"), IsExpanded = dashboardToolsOpen, Content = panel,
            Margin = new(0, 16, 0, 6), Padding = new(0, 8, 0, 0) };
        section.SetResourceReference(ForegroundProperty, "Ink");
        section.Expanded += (_, _) => dashboardToolsOpen = true;
        section.Collapsed += (_, _) => dashboardToolsOpen = false;
        return section;
    }

    Button DashboardShortcut(string label, string value, Action open, bool scanned)
    {
        var item = Button(label, open, !Busy && scanned);
        item.Content = Stack(Label(T(label)), Label(scanned ? value : "—", 17, true));
        item.HorizontalContentAlignment = HorizontalAlignment.Left;
        NameDashboardControl(item, label);
        return item;
    }

    Button DashboardLink(string title, Action open, bool enabled)
    {
        var link = Button(title, open, enabled);
        link.Margin = new(0);
        link.Padding = new(0);
        link.BorderThickness = new(0);
        link.Background = Brushes.Transparent;
        link.HorizontalContentAlignment = HorizontalAlignment.Left;
        return link;
    }

    static void NameDashboardControl(DependencyObject element, string key) =>
        AutomationProperties.SetName(element, T(key));

    static void Put(Grid grid, FrameworkElement child, int column)
    {
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }

    Border DashboardCard(UIElement content, Thickness padding)
    {
        var card = Card(content);
        card.CornerRadius = new(12);
        card.Padding = padding;
        card.Margin = new(0, 0, 0, 12);
        card.VerticalAlignment = VerticalAlignment.Top;
        return card;
    }

    TextBlock DashboardIcon(string symbol)
    {
        var text = AccentText(symbol, 26);
        text.FontFamily = new("Segoe UI Symbol, Microsoft YaHei");
        text.HorizontalAlignment = HorizontalAlignment.Center;
        return text;
    }

    TextBlock AccentText(string text, int size)
    {
        var label = Label(text, size, true);
        label.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        return label;
    }

    TextBlock MutedText(string text, int size)
    {
        var label = Label(text, size);
        label.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        return label;
    }

    Border DashboardBadge(string level, bool beginner)
    {
        var (label, bg, ink) = level switch
        {
            "Safe" => (beginner ? "Safe cleanup" : "A · Safe", "#D9F6DF", "#087C25"),
            "Deep" => (beginner ? "Deep clean" : "B · Deep", "#E0E7FF", "#244DC4"),
            "Mixed" => ("A + B", "#E0E7FF", "#244DC4"),
            "ReadOnly" => ("Read only", "#E7EDF5", "#405570"),
            "Risk" => ("High risk", "#FFF0D5", "#995B00"),
            "Manual" => ("Manual cleanup", "#E0E7FF", "#244DC4"),
            _ => ("Personal files", "#FFF0D5", "#995B00")
        };
        var text = Label(T(label), 11);
        text.Foreground = Paint(ink);
        text.TextAlignment = TextAlignment.Center;
        var badge = new Border { Child = text, Background = Paint(bg), CornerRadius = new(12), Padding = new(6, 4, 6, 4),
            Margin = new(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        return badge;
    }

    FrameworkElement DashboardHeader()
    {
        var layout = DashboardRowGrid(false);
        layout.Margin = new(12, 0, 12, 0);
        layout.MinHeight = 54;
        foreach (var (index, key) in new[] { (3, "Cleanup item"), (4, "Space used"), (5, "Cleanup level"), (6, "Suggested action") })
            Put(layout, Label(T(key), 13, true), index);
        var frame = new Border { Child = layout, CornerRadius = new(11, 11, 0, 0) };
        frame.SetResourceReference(Border.BackgroundProperty, "TableHeader");
        return frame;
    }

    static Grid DashboardRowGrid(bool beginner)
    {
        var grid = new Grid();
        int[] widths = beginner ? [24, 0, 42, 0, 88, 104, 24] : [20, 22, 38, 0, 76, 91, 76];
        for (int i = 0; i < widths.Length; i++)
            grid.ColumnDefinitions.Add(new() { Width = i == 3 ? new(1, GridUnitType.Star) : new(widths[i]) });
        return grid;
    }

    FrameworkElement Distribution(long[] sizes, bool scanned)
    {
        long total = sizes.Sum();
        var donut = new Grid { Width = 145, Height = 145, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
        var neutral = new Ellipse { StrokeThickness = 20, Margin = new(0), Stretch = Stretch.Fill };
        neutral.SetResourceReference(Shape.StrokeProperty, "Line");
        donut.Children.Add(neutral);
        double start = -90;
        for (int i = 0; i < sizes.Length; i++)
        {
            if (sizes[i] == 0) continue;
            var color = Paint(DashboardCategories[i].Color);
            if (sizes[i] == total)
            {
                donut.Children.Add(new Ellipse { Stroke = color, StrokeThickness = 20 });
                break;
            }
            double sweep = Math.Min(359.999, 360.0 * sizes[i] / total);
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(PointOnRing(start), false, false);
                context.ArcTo(PointOnRing(start + sweep), new Size(62.5, 62.5), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            geometry.Freeze();
            donut.Children.Add(new System.Windows.Shapes.Path { Data = geometry, Stroke = color, StrokeThickness = 20 });
            start += sweep;
        }
        var center = Stack(Label(T("Candidates and media"), 11), Label(scanned ? Format.Bytes(total) : "—", 18, true));
        center.HorizontalAlignment = HorizontalAlignment.Center;
        center.VerticalAlignment = VerticalAlignment.Center;
        foreach (TextBlock line in center.Children) line.TextAlignment = TextAlignment.Center;
        donut.Children.Add(center);
        AutomationProperties.SetName(donut, $"{T("Cleanup space distribution")} · {(scanned ? Format.Bytes(total) : "—")}");
        var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < sizes.Length; i++)
        {
            var line = new DockPanel { Margin = new(0, 3, 0, 3) };
            var dot = new Border { Width = 8, Height = 8, Background = Paint(DashboardCategories[i].Color),
                CornerRadius = new(1), Margin = new(0, 0, 5, 0) };
            var size = Label(scanned ? Format.Bytes(sizes[i]) : "—", 11, true);
            size.Margin = new(5, 0, 0, 0);
            DockPanel.SetDock(size, Dock.Right);
            line.Children.Add(size);
            line.Children.Add(dot);
            var name = Label(T(DashboardCategories[i].Short), 11);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = T(DashboardCategories[i].Title);
            line.Children.Add(name);
            legend.Children.Add(line);
        }
        var content = new DockPanel();
        content.Children.Add(donut);
        content.Children.Add(legend);
        var title = Label(T("Cleanup space distribution"), 20, true);
        title.Margin = new(0, 0, 0, 12);
        return DashboardCard(Stack(title, content), new(15));

        static Point PointOnRing(double degrees)
        {
            double angle = degrees * Math.PI / 180;
            return new(72.5 + 62.5 * Math.Cos(angle), 72.5 + 62.5 * Math.Sin(angle));
        }
    }
}
