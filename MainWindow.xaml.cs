using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Cleaner;

public partial class MainWindow : Window
{
    static readonly string[] Pages = ["Overview", "Deep clean", "File manager", "Disk analysis", "Software space", "App leftovers", "History", "Settings"];
    readonly Settings settings = Settings.Load();
    List<Entry> files = [];
    CancellationTokenSource? job;
    Policy? policy;
    bool cleaning;
    bool Busy => job != null || cleaning;
    string page = "Overview", category = "All", status = "Ready to scan";
    int skipped;
    string? softwareFilter;
    SpecialtyItem? specialtyFilter;
    HistoryItem? beginnerResult;
    Entry[] beginnerPreview = [];
    static string T(string key) => Words.Get(key);
    static string AppVersion => $"V{typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}";

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = AppVersion;
        Words.Language = settings.Language;
        Theme();
        Render();
        SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged || (e.PreviousSize.Width < 1150) == (e.NewSize.Width < 1150)) return;
            SidebarColumn.Width = new GridLength(e.NewSize.Width < 1150 ? 170 : 220);
        };
        Closing += (_, e) => { if (cleaning) e.Cancel = true; else job?.Cancel(); };
    }

    void Theme()
    {
        bool dark = settings.Dark;
        Set("Base", dark ? "#101926" : "#F0F5FB");
        Set("Panel", dark ? "#182335" : "#FFFFFF");
        Set("Soft", dark ? "#202D42" : "#F7FAFF");
        Set("Ink", dark ? "#EDF3FB" : "#14213A");
        Set("Muted", dark ? "#AABDD3" : "#52627B");
        Set("Line", dark ? "#34435A" : "#DCE6F2");
        Set("Accent", dark ? "#89C4FF" : "#0759CE");
        Set("TableHeader", dark ? "#263B58" : "#EAF1FB");
        Resources["Primary"] = Gradient("#1681FF", "#0752BD");
        Resources["Hero"] = dark ? Gradient("#203A5F", "#192C48") : Gradient("#E9F2FF", "#D5E4FA");
        void Set(string key, string hex) => Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    Button Button(string text, Action action, bool enabled = true, bool primary = false)
    {
        var b = new Button { Content = T(text), IsEnabled = enabled, BorderThickness = new(primary ? 0 : 1),
            HorizontalContentAlignment = HorizontalAlignment.Center };
        if (primary)
        {
            b.SetResourceReference(Control.BackgroundProperty, "Primary");
            b.Foreground = Brushes.White;
            b.FontWeight = FontWeights.Bold;
        }
        b.Click += (_, _) => action();
        return b;
    }
    static TextBlock Label(string text, int size = 13, bool bold = false) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };
    static StackPanel Stack(params UIElement[] items)
    {
        var p = new StackPanel();
        foreach (var item in items) p.Children.Add(item);
        return p;
    }
    static WrapPanel Row(params UIElement[] items)
    {
        var p = new WrapPanel();
        foreach (var item in items) p.Children.Add(item);
        return p;
    }
    static ScrollViewer Scroll(UIElement child) => new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    Border Card(UIElement content)
    {
        var b = new Border { Child = content, Margin = new(0, 0, 10, 10), Padding = new(16), BorderThickness = new(1), CornerRadius = new(10) };
        b.SetResourceReference(Border.BackgroundProperty, "Panel");
        b.SetResourceReference(Border.BorderBrushProperty, "Line");
        return b;
    }

    void Render()
    {
        bool expert = settings.ExpertMode;
        SidebarColumn.Width = new GridLength((ActualWidth > 0 ? ActualWidth : Width) < 1150 ? 170 : 220);
        string[] icons = ["⌂", "♧", "▱", "◷", "▤", "▦", "≡", "⚙"];
        Nav.Children.Clear();
        for (int i = 0; i < Pages.Length; i++)
        {
            string key = Pages[i];
            bool expertOnly = i > 2;
            var button = Button(key, () =>
            {
                if (!expert && expertOnly) SwitchMode(true);
                string filter = !expert ? key switch
                {
                    "Deep clean" => "Deep candidates",
                    "File manager" => "Space files",
                    _ => "All"
                } : "All";
                Navigate(key, filter);
            }, !Busy, key == page);
            if (!expert && expertOnly) button.ToolTip = T("Expert mode");
            button.Content = $"{icons[i]}   {T(key)}";
            NameDashboardControl(button, key);
            button.Padding = new(13, 11, 5, 11);
            button.Margin = new(0, 0, 0, 7);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            Nav.Children.Add(button);
        }
        bool personalSpace = page == "File manager" && category is "Space files" or "My videos" or "My pictures";
        bool optionalCleanup = page == "Deep clean" && category == "Deep candidates";
        bool appCleanup = page == "Deep clean" && category is "App cleanup" or "App files" or "App category";
        bool dashboard = page == "Overview" || expert && page == "Deep clean" && category == "All";
        TitleText.Text = appCleanup ? $"{T("App cleanup")} · {T(softwareFilter ?? "")}" :
            T(optionalCleanup ? "Deep candidates" : personalSpace ? category : page);
        SubText.Text = page switch
        {
            _ when dashboard => T("Find system and app caches, temporary files, and logs to free disk space."),
            "File manager" when personalSpace => T("Largest files first. Select only what you no longer need."),
            "File manager" when category == "Review files" => T("Select individual high-risk files. Close the associated app before deleting."),
            "Deep clean" when optionalCleanup => T("Optional caches may be rebuilt after cleaning."),
            "Deep clean" when appCleanup => T("Select individual high-risk files. Close the associated app before deleting."),
            "Deep clean" => T("Windows-managed entries can be reviewed in Windows Storage."),
            "Disk analysis" => T("Allocation differs from disk usage when some data cannot be measured."),
            "App leftovers" => T("Application storage and possible leftovers are read-only here."),
            _ => ""
        };
        Actions.Children.Clear();
        if (personalSpace || optionalCleanup || appCleanup || (page == "Deep clean" && category == "Reviewed files") ||
            (page == "File manager" && category == "Review files"))
            Actions.Children.Add(Button("Back to home", () => Navigate("Overview", "All"), !cleaning));
        Actions.Children.Add(Button("Beginner mode", () => SwitchMode(false), !Busy, !expert));
        Actions.Children.Add(Button("Expert mode", () => SwitchMode(true), !Busy, expert));
        if (job != null)
            Actions.Children.Add(Button("Cancel", () => job?.Cancel()));
        else if (expert && !dashboard && !personalSpace)
            Actions.Children.Add(Button("Scan C:", async () => await Scan(), !cleaning, true));
        Body.Content = dashboard ? Dashboard(!expert) : optionalCleanup ? FileTable(deep: true) : personalSpace ? SpaceFiles() : page switch
        {
            "Deep clean" => FileTable(deep: true),
            "File manager" => FileTable(deep: false),
            "Disk analysis" => Analysis(),
            "Software space" => SoftwareView(),
            "App leftovers" => Findings(),
            "History" => HistoryView(),
            _ => SettingsView()
        };
        Footer.Text = T(status);
        Progress.Visibility = Busy ? Visibility.Visible : Visibility.Collapsed;
        Progress.IsIndeterminate = Busy;
    }

    void SwitchMode(bool expert)
    {
        if (Busy || settings.ExpertMode == expert) return;
        settings.ExpertMode = expert;
        beginnerPreview = !expert && space.Scan is { } snapshot && Policy.Equal(snapshot.Scope, @"C:\")
            ? AutomaticCandidates(files) : [];
        if (beginnerPreview.Length > 0) status = "Scan complete";
        try { settings.Save(); }
        catch (Exception e) when (Policy.FilesystemError(e)) { Error(e); }
        Navigate("Overview", "All");
    }

    async Task ScanFolder(bool refresh = false)
    {
        if (Busy) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = @"C:\" };
        if (dialog.ShowDialog(this) == true) await Scan(scope: dialog.FolderName, refresh: refresh);
    }

    void Navigate(string target, string filter)
    {
        page = target;
        category = filter;
        search = "";
        Render();
    }

    Border Metric(string caption, string value)
    {
        var card = Card(Stack(Label(T(caption)), Label(value, 21, true)));
        card.MinWidth = 147;
        return card;
    }

    DataGrid EntryGrid(bool editable, bool simple = false)
    {
        var table = new DataGrid { SelectionMode = DataGridSelectionMode.Extended };
        if (editable)
        {
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetValue(CheckBox.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(CheckBox.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(Entry.Selected))
                { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            if (Busy) check.SetValue(CheckBox.IsEnabledProperty, false);
            else check.SetBinding(CheckBox.IsEnabledProperty, new Binding(nameof(Entry.CanSelect)));
            table.Columns.Add(new DataGridTemplateColumn { Header = "✓", Width = 35, CellTemplate = new DataTemplate { VisualTree = check },
                SortMemberPath = nameof(Entry.Selected) });
        }
        table.Columns.Add(Column("", nameof(Entry.Icon), 27));
        table.Columns.Add(Column("Name", nameof(Entry.Name), 174));
        table.Columns.Add(Column("Size", nameof(Entry.SizeText), 83, sort: nameof(Entry.Size)));
        if (!simple)
        {
            table.Columns.Add(Column("Type", nameof(Entry.Extension), 52));
            table.Columns.Add(Column("Modified", nameof(Entry.LocalTime), 126, "g"));
            table.Columns.Add(Column("Group", nameof(Entry.DuplicateText), 55, sort: nameof(Entry.Duplicate)));
        }
        var safety = Column("Safety", nameof(Entry.Status), 155);
        var safetyStyle = new Style(typeof(TextBlock));
        foreach (var (key, color) in new[] { ("Verified safe files", "#198754"), ("Manual cleanup", "#2468B5"),
                     ("High risk", "#B86A00"), ("Windows protection", "#C22D37") })
        {
            var trigger = new DataTrigger { Binding = new Binding(nameof(Entry.StatusKey)), Value = key };
            trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, Paint(color)));
            safetyStyle.Triggers.Add(trigger);
        }
        safety.ElementStyle = safetyStyle;
        table.Columns.Add(safety);
        table.Columns.Add(Column("Path", nameof(Entry.Path), new DataGridLength(1, DataGridLengthUnitType.Star)));
        return table;
    }

    static DataGridTextColumn Column(string header, string binding, DataGridLength width, string? format = null, string? sort = null) =>
        new() { Header = T(header), Binding = new Binding(binding) { StringFormat = format }, Width = width, SortMemberPath = sort ?? binding };

    void Launch(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) { Error(e); }
    }
    void Error(Exception e) => MessageBox.Show(this, e.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    internal async Task<bool> VerifyBeginnerCancellation(Entry candidate)
    {
        settings.ExpertMode = false;
        beginnerPreview = [candidate];
        Navigate("Overview", "All");
        var confirm = DashboardButton("Confirm cleanup");
        if (confirm == null || !confirm.IsEnabled) return false;

        bool previewOpened = false;
        var dismiss = Dispatcher.BeginInvoke(new Action(() =>
        {
            var preview = Application.Current.Windows.OfType<Window>().SingleOrDefault(w => w.Owner == this && w.IsVisible);
            if (preview == null) return;
            previewOpened = true;
            preview.Close();
        }));
        confirm.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await dismiss;
        return previewOpened && beginnerPreview.SequenceEqual([candidate]) && File.Exists(candidate.Path);
    }

    Button? DashboardButton(string key) => ViewElements(Body).OfType<Button>().FirstOrDefault(button =>
        System.Windows.Automation.AutomationProperties.GetName(button) == T(key) || Equals(button.Content, T(key)));

    internal bool VerifyManualRiskCancellation(Policy testPolicy, ScanResult snapshot, Entry risky, Entry ordinary)
    {
        policy = testPolicy;
        files = snapshot.Files;
        ApplyReport(SpaceReport.Build(snapshot, testPolicy.Software, CancellationToken.None), []);
        settings.ExpertMode = false;
        softwareFilter = "WeChat";
        specialtyCategory = "Received files";
        Navigate("Deep clean", "App category");
        var list = ViewElements(Body).OfType<DataGrid>().Single();
        if (!list.ItemsSource.Cast<Entry>().Contains(ordinary) || list.ItemsSource.Cast<Entry>().Contains(risky)) return false;
        Navigate("Deep clean", "App cleanup");
        Raise(DashboardButton("Select visible")!);
        if (!ordinary.Selected || risky.Selected) return false;
        Raise(DashboardButton("Clear visible")!);
        risky.Selected = true;
        bool verified = false;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var initial = Application.Current.Windows.OfType<Window>().SingleOrDefault(w => w.Owner == this && w.IsVisible);
            if (initial == null) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var warning = Application.Current.Windows.OfType<Window>().SingleOrDefault(w => w.Owner == this && w.IsVisible);
                if (warning == null) return;
                verified = warning.Title == T("Confirm high-risk deletion") &&
                    ViewElements(warning).OfType<DataGrid>().Single().ItemsSource.Cast<Entry>().SequenceEqual([risky]) &&
                    ViewElements(warning).OfType<Button>().Any(button => Equals(button.Content, T("Cancel")) && button.IsDefault);
                warning.Close();
            }));
            initial.DialogResult = true;
        }));
        Raise(DashboardButton("Permanently delete selected files")!);
        risky.Selected = false;
        return verified && File.Exists(risky.Path);

        static void Raise(Button button) =>
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    static IEnumerable<DependencyObject> ViewElements(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var element in ViewElements(child))
                yield return element;
    }

    internal async Task<bool> VerifyBeginnerPermanentCancellation(Entry candidate)
    {
        settings.ExpertMode = false;
        Navigate("File manager", "My videos");
        if (Body.Content is not DockPanel layout) return false;
        var button = layout.Children.OfType<WrapPanel>().SelectMany(panel => panel.Children.OfType<Button>())
            .SingleOrDefault(item => Equals(item.Content, T("Permanently delete selected personal files")));
        if (button == null || !button.IsEnabled) return false;

        candidate.Selected = true;
        bool confirmedList = false;
        var dismiss = Dispatcher.BeginInvoke(new Action(() =>
        {
            var preview = Application.Current.Windows.OfType<Window>().SingleOrDefault(w => w.Owner == this && w.IsVisible);
            if (preview == null) return;
            confirmedList = preview.Title == T("Permanently delete") && preview.Content is DockPanel previewLayout &&
                previewLayout.Children.OfType<DataGrid>().Single().ItemsSource is Entry[] entries &&
                entries.SequenceEqual([candidate]);
            preview.Close();
        }));
        try
        {
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await dismiss;
            return confirmedList && candidate.Selected && File.Exists(candidate.Path);
        }
        finally { candidate.Selected = false; }
    }

    internal bool VerifyTestViews(Policy testPolicy, ScanResult testScan)
    {
        if (page != "Overview" || TitleText.Text != T("Overview") || Nav.Children.Count != Pages.Length ||
            DashboardButton("Scan C:") is not { IsEnabled: true }) return false;
        policy = testPolicy;
        files = testScan.Files;
        foreach (var entry in files.Where(e => e.Selected)) entry.Selected = false;
        ApplyReport(SpaceReport.Build(testScan, testPolicy.Software, CancellationToken.None), []);
        string prior = Words.Language;
        try
        {
            foreach (string language in new[] { "zh", "ja", "en" })
            {
                Words.Language = language;
                settings.Dark = language == "ja";
                Theme();
                settings.ExpertMode = false;
                Navigate("Overview", "All");
                if (Nav.Children.Count != Pages.Length || Sidebar.Visibility != Visibility.Visible ||
                    TitleText.Text != T("Overview") || VersionText.Text != AppVersion ||
                    VersionText.Visibility != Visibility.Visible || Actions.Children.Count != 2 ||
                    DashboardButton("Empty C: Recycle Bin") is not { IsEnabled: true }) return false;
                if (Nav.Children.OfType<Button>().Any(button =>
                    System.Windows.Automation.AutomationProperties.GetName(button) == T("Clean C: drive"))) return false;
                Navigate("File manager", "Space files");
                var homeNav = Nav.Children.OfType<Button>().Single(button =>
                    System.Windows.Automation.AutomationProperties.GetName(button) == T("Overview"));
                homeNav.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (TitleText.Text != T("Overview") || settings.ExpertMode ||
                    DashboardButton("Scan again") is not { IsEnabled: true } ||
                    !ReferenceEquals(space.Scan, testScan)) return false;
                var grouped = DashboardEntries();
                if (!grouped.Take(6).SelectMany(e => e).ToHashSet().SetEquals(files.Where(e => e.CanSelect && IsReviewed(e))) ||
                    !grouped[6].ToHashSet().SetEquals(PersonalFiles(Kind.Image)) ||
                    !grouped[7].ToHashSet().SetEquals(PersonalFiles(Kind.Video))) return false;
                string dashboardBytes = Format.Bytes(grouped.Sum(DisplayBytes));
                if (!ViewElements(Body).OfType<Grid>().Any(element =>
                    System.Windows.Automation.AutomationProperties.GetName(element) ==
                    $"{T("Cleanup space distribution")} · {dashboardBytes}")) return false;
                foreach (var (title, kind) in new[] { ("My videos", Kind.Video), ("My pictures", Kind.Image) })
                {
                    var entryButton = DashboardButton(title);
                    if (entryButton is not { IsEnabled: true }) return false;
                    entryButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    if (TitleText.Text != T(title) || settings.ExpertMode || Body.Content is not DockPanel media ||
                        media.Children.OfType<DataGrid>().Single().ItemsSource is not Entry[] visible ||
                        visible.Length == 0 || visible.Any(e => e.Kind != kind || e.Selected || !e.CanSelect || e.Level != AccessLevel.Personal) ||
                        !media.Children.OfType<WrapPanel>().SelectMany(panel => panel.Children.OfType<Button>())
                            .Any(button => Equals(button.Content, T("Permanently delete selected personal files"))))
                        return false;
                    var back = Actions.Children.OfType<Button>().SingleOrDefault(button => Equals(button.Content, T("Back to home")));
                    if (back == null || !back.IsEnabled || VersionText.Text != AppVersion) return false;
                    back.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    if (TitleText.Text != T("Overview") || page != "Overview" || !ReferenceEquals(files, testScan.Files))
                        return false;
                }
                var optional = DashboardButton("Deep candidates");
                if (optional is not { IsEnabled: true }) return false;
                optional.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (settings.ExpertMode || TitleText.Text != T("Deep candidates") ||
                    Body.Content is not DockPanel optionalLayout ||
                    optionalLayout.Children.OfType<DataGrid>().Single().ItemsSource is not List<Entry> optIn ||
                    optIn.Count == 0 || optIn.Any(e => !IsOptionalCleanup(e) || e.Selected)) return false;

                settings.ExpertMode = true;
                Navigate("Deep clean", "All");
                int selectableGroup = Array.FindIndex(grouped, set => set.Any(e => IsReviewed(e)));
                if (selectableGroup < 0) return false;
                var selectionBox = ViewElements(Body).OfType<CheckBox>().SingleOrDefault(box =>
                    System.Windows.Automation.AutomationProperties.GetName(box) == T(DashboardCategories[selectableGroup].Title));
                if (selectionBox is not { IsEnabled: true } || DashboardButton("Clean selected junk") is not { IsEnabled: false })
                    return false;
                selectionBox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (grouped[selectableGroup].Any(e => !e.Selected) ||
                    grouped.Skip(6).SelectMany(set => set).Any(e => e.Selected) ||
                    DashboardButton("Clean selected junk") is not { IsEnabled: true } cleanupButton ||
                    !cleanupButton.Content.ToString()!.Contains(Format.Bytes(DisplayBytes(grouped[selectableGroup])))) return false;
                selectionBox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if (grouped[selectableGroup].Any(e => e.Selected)) return false;

                var report = CleanupReport(new(DateTime.UtcNow, 0, 2, 0, 0), []);
                bool readable = report.Content is DockPanel reportLayout &&
                    reportLayout.Children.OfType<ScrollViewer>().Single().Content is StackPanel reportRows &&
                    reportRows.Children.OfType<TextBlock>().Count(row => row.FontSize >= 17) == 8;
                report.Close();
                if (!readable) return false;
                foreach (string view in Pages)
                {
                    Navigate(view, "All");
                    Measure(new Size(1260, 770));
                    Arrange(new Rect(0, 0, 1260, 770));
                    UpdateLayout();
                    if (Nav.Children.Count != Pages.Length || TitleText.Text != T(view) ||
                        Body.Content is not FrameworkElement) return false;
                }
                Navigate("File manager", "Space files");
                if (TitleText.Text != T("Space files") || Body.Content is not DockPanel personalLayout ||
                    personalLayout.Children.OfType<DataGrid>().Single().ItemsSource is not Entry[] personal ||
                    personal.Length == 0 || personal.Any(e => !e.CanSelect || e.Level != AccessLevel.Personal || e.Selected) ||
                    !personal.Select(e => e.Size).SequenceEqual(personal.Select(e => e.Size).OrderDescending())) return false;
                foreach (var (caption, expectedPage, expectedFilter) in new[]
                         { ("Safe candidates", "Deep clean", "Reviewed files"), ("Review files", "File manager", "Review files") })
                {
                    Navigate("Overview", "All");
                    var details = ViewElements(Body).OfType<Expander>().Single();
                    details.IsExpanded = true;
                    var card = DashboardButton(caption);
                    if (card is not { IsEnabled: true }) return false;
                    card.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    if (page != expectedPage || category != expectedFilter || Body.Content is not DockPanel drilldown ||
                        drilldown.Children.OfType<DataGrid>().Single().ItemsSource is not List<Entry> result || result.Count == 0)
                        return false;
                    if (expectedPage == "Deep clean" && result.Any(e => !e.CanSelect || !IsReviewed(e))) return false;
                    if (expectedPage == "File manager" && (result.Any(e => !IsForReview(e) ||
                        e.Level == AccessLevel.Review && e.CanSelect) ||
                        !drilldown.Children.OfType<WrapPanel>().SelectMany(panel => panel.Children.OfType<Button>())
                            .Any(button => Equals(button.Content, T("Permanently delete selected files"))))) return false;
                }
            }
            return true;
        }
        finally { Words.Language = prior; }
    }

}
