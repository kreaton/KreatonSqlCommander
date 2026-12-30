using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Sql;
using KreatonSqlCommander.Services;
using Microsoft.Win32;

namespace KreatonSqlCommander.Views;

public partial class MainWindow : Window
{
    public static MainWindow Current { get; private set; } = null!;
    bool _closing;
    GridLength _leftWidth = new(270), _rightWidth = new(400);
    string? _left = "explorer", _right;
    /// <summary>Connection used for new tabs: the open tab first, then what is selected in the explorer.</summary>
    LiveConnection? _last;

    public DocumentView? Active => (Tabs.SelectedItem as TabItem)?.Content as DocumentView;

    public MainWindow()
    {
        Current = this;
        InitializeComponent();
        foreach (var c in Cmd.ForDocument)
            CommandBindings.Add(new CommandBinding(c, (_, e) => Active?.RunCommand(e.Command), (_, e) => e.CanExecute = Active?.CanRun(e.Command) == true));
        Bind(Cmd.NewQuery, () => NewQuery());
        Bind(Cmd.Open, OpenFile);
        Bind(Cmd.CloseTab, async () => { if (Tabs.SelectedItem is TabItem t) await CloseTabAsync(t); }, () => Active != null);
        Bind(Cmd.Builder, OpenBuilder);
        Bind(Cmd.Import, () => ImportCsv(null));
        Bind(Cmd.Help, ShowContextHelp);
        Bind(Cmd.Explorer, () => ToggleLeft("explorer"));
        Bind(Cmd.HelpPanel, () => ToggleRight("help"));
        Bind(Cmd.ClaudePanel, () => ToggleRight("claude"));

        ((MenuItem)SamplesMenu).SubmenuOpened += (_, e) => { if (e.OriginalSource == SamplesMenu) FillSamples(); };
        ThemeItem.IsChecked = Workspace.Settings.DarkTheme;
        ExplorerStripe.IsChecked = true;
        StateChanged += (_, _) => FitState();
        // A maximized window is larger than the screen by its resize border
        Workspace.Connected += c => { _last = c; Touch(c, c.DefaultDatabase); UpdateStatus(); };
        Workspace.Disconnected += c => { if (_last == c) _last = null; UpdateStatus(); };
        Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) Dispatcher.BeginInvoke(() => { foreach (var f in files) OpenPath(f); }); };
        Closing += OnClosing;
        UpdateStatus();
    }

    void Bind(RoutedUICommand c, Action run, Func<bool>? can = null) =>
        CommandBindings.Add(new CommandBinding(c, (_, _) => run(), (_, e) => e.CanExecute = can?.Invoke() ?? true));

    void FitState()
    {
        bool max = WindowState == WindowState.Maximized;
        Root.Margin = new Thickness(max ? 7 : 0);
        MaxIcon.Kind = max ? "restore" : "maximize";
    }

    // ---- tabs

    public void AddTab(DocumentView doc)
    {
        var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis };
        var close = new Button { Content = new Icon("close") { Width = 10, Height = 10 }, MinWidth = 18, MinHeight = 18, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(7, 0, -5, 0), ToolTip = "Close (Ctrl+W)", Focusable = false };
        close.SetResourceReference(StyleProperty, "Tool");
        var head = new StackPanel { Orientation = Orientation.Horizontal, Background = System.Windows.Media.Brushes.Transparent };
        head.Children.Add(new Icon(doc.IconKind, doc.IconKind == "table" ? "Icon.Table" : "Icon.Db") { Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0) });
        head.Children.Add(title);
        head.Children.Add(close);
        var tab = new TabItem { Header = head, Content = doc };
        void Update() { title.Text = doc.Title + (doc.IsDirty ? " *" : ""); if (Active == doc) UpdateStatus(); }
        doc.Changed += Update;
        Update();
        close.Click += async (_, _) => await CloseTabAsync(tab);
        head.MouseDown += async (_, e) => { if (e.ChangedButton == MouseButton.Middle) await CloseTabAsync(tab); };
        var menu = new ContextMenu();
        void Add(string text, Func<Task> run) { var m = new MenuItem { Header = text }; m.Click += async (_, _) => await run(); menu.Items.Add(m); }
        Add("Close", () => CloseTabAsync(tab));
        Add("Close others", async () => { foreach (var t in Tabs.Items.OfType<TabItem>().Where(t => t != tab).ToList()) if (!await CloseTabAsync(t)) return; });
        Add("Close all", async () => { foreach (var t in Tabs.Items.OfType<TabItem>().ToList()) if (!await CloseTabAsync(t)) return; });
        tab.ContextMenu = menu;
        Tabs.Items.Add(tab);
        Tabs.SelectedItem = tab;
        Tabs.Visibility = Visibility.Visible;
        Welcome.Visibility = Visibility.Collapsed;
        tab.BringIntoView();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, doc.FocusContent);
    }

    async Task<bool> CloseTabAsync(TabItem tab)
    {
        if (tab.Content is not DocumentView doc) return true;
        if (doc.IsDirty) Tabs.SelectedItem = tab;
        if (!await doc.CanCloseAsync()) return false;
        Tabs.Items.Remove(tab);
        if (Tabs.Items.Count == 0) { Tabs.Visibility = Visibility.Collapsed; Welcome.Visibility = Visibility.Visible; }
        UpdateStatus();
        await doc.CloseAsync();
        return true;
    }

    void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != Tabs) return;
        UpdateStatus();
        if (Active is { } d) { Help.SetKind(d.Kind); if (d.Connection != null) Touch(d.Connection, d.Database); }
        CommandManager.InvalidateRequerySuggested();
    }

    public void UpdateStatus()
    {
        var doc = Active;
        var conn = doc?.Connection ?? (doc is null ? _last : null);
        if (doc?.Connection != null) _last = doc.Connection;
        ConnectionText.Text = conn is null ? "No connection" : conn.Profile.Name + (conn.Profile.Kind == DbKind.MariaDb && doc?.Database is { Length: > 0 } db ? $"  ›  {db}" : "");
        StatusLeft.Text = conn is null ? "Ready" : $"{SqlLanguage.For(conn.Profile.Kind).DisplayName} {conn.Version}   {conn.Profile.Describe()}";
        StatusRight.Text = doc?.Status ?? "";
        Title = (doc is null ? "" : doc.Title + " - ") + "Kreaton SQL Commander";
    }

    /// <summary>What the user touched last: a tab or something in the explorer. New tabs open there.</summary>
    (LiveConnection? Conn, string Db) _touched;
    public void Touch(LiveConnection c, string db) => _touched = (c, db);
    (LiveConnection? Conn, string Db) NewTabTarget() => _touched.Conn is { } c && Workspace.Find(c.Profile) == c ? _touched : CurrentTarget();

    public (LiveConnection? Conn, string Db) CurrentTarget()
    {
        if (Active is { Connection: { } c } d) return (c, d.Database);
        if (Explorer.SelectedTarget is { Conn: not null } t) return t;
        return (_last, _last?.DefaultDatabase ?? "");
    }

    public QueryView NewQuery(string sql = "", LiveConnection? conn = null, string? db = null, bool run = false, string? title = null)
    {
        var target = conn is null ? NewTabTarget() : (conn, db ?? conn.DefaultDatabase);
        var q = new QueryView(sql, target.Item1, target.Item2, title);
        AddTab(q);
        if (run) q.RunCommand(Cmd.Run);
        return q;
    }

    public void OpenTable(LiveConnection conn, string db, TableInfo table, bool structure = false)
    {
        foreach (TabItem t in Tabs.Items)
            if (t.Content is TableView v && v.Connection == conn && v.Database == db && v.TableName == table.Name) { Tabs.SelectedItem = t; v.ShowStructure(structure); return; }
        AddTab(new TableView(conn, db, table, structure));
    }

    public void OpenBuilder() => _ = OpenBuilderAsync();
    async Task OpenBuilderAsync(TableInfo? first = null)
    {
        var (c, db) = NewTabTarget();
        c ??= await ChooseConnectionAsync();
        if (c is null) return;
        if (db.Length == 0) db = c.DefaultDatabase;
        try { AddTab(new BuilderView(c, db, await c.SchemaAsync(db), first)); }
        catch (Exception e) { Msg.Error(e, "Could not read the tables"); }
    }
    public void OpenBuilder(LiveConnection c, string db, DatabaseSchema schema, TableInfo first) => AddTab(new BuilderView(c, db, schema, first));

    /// <summary>Uses the only connection, or lets the user make one.</summary>
    public async Task<LiveConnection?> ChooseConnectionAsync()
    {
        if (_last != null) return _last;
        if (Workspace.Profiles.Count == 1) return await Workspace.ConnectAsync(Workspace.Profiles[0]);
        if (Workspace.Profiles.Count > 1) { Msg.Info("Choose a connection first, in the explorer or at the top of the window."); return null; }
        return await NewConnectionAsync();
    }

    public async void ImportCsv(string? path, LiveConnection? conn = null, string? db = null)
    {
        if (conn is null) { (conn, db) = NewTabTarget(); conn ??= await ChooseConnectionAsync(); }
        if (conn is null) return;
        if (path is null)
        {
            var d = new OpenFileDialog { Filter = "Text files|*.csv;*.tsv;*.txt|All files|*.*", Title = "Import CSV as new table" };
            if (d.ShowDialog(this) != true) return;
            path = d.FileName;
        }
        new CsvImportDialog(conn, string.IsNullOrEmpty(db) ? conn.DefaultDatabase : db, path).ShowDialog();
    }

    // ---- files

    void OpenFile()
    {
        var d = new OpenFileDialog { Filter = "SQL and SQLite|*.sql;*.db;*.sqlite;*.sqlite3;*.db3|All files|*.*", Multiselect = true };
        if (d.ShowDialog(this) == true) foreach (var f in d.FileNames) OpenPath(f);
    }

    public async void OpenPath(string path)
    {
        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".csv" or ".tsv") { ImportCsv(path); return; }
            if (IsSqlite(path) || ext is ".db" or ".sqlite" or ".sqlite3" or ".db3") { await OpenSqliteAsync(path); return; }
            var info = new FileInfo(path);
            if (info.Length > 20_000_000 && !Msg.Confirm("Large file", $"{info.Name} is {info.Length / 1048576:N0} MB. Editing will be slow.", "Open anyway")) return;
            var target = NewTabTarget();
            AddTab(QueryView.FromFile(path, target.Conn, target.Db));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Msg.Error(e, "Could not open the file"); }
    }

    static bool IsSqlite(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var b = new byte[15];
        return f.ReadAtLeast(b, 15, false) == 15 && System.Text.Encoding.ASCII.GetString(b) == "SQLite format 3";
    }

    async Task<LiveConnection?> OpenSqliteAsync(string path)
    {
        var p = Workspace.AddSqlite(path);
        var c = await Workspace.ConnectAsync(p);
        if (c != null) { _last = c; Explorer.Reveal(p); if (Active is null) NewQuery(conn: c); }
        return c;
    }

    // ---- menu

    async Task<LiveConnection?> NewConnectionAsync()
    {
        var d = new ConnectionDialog(null);
        if (d.ShowDialog() != true) return null;
        Workspace.Profiles.Add(d.Profile);
        Workspace.SaveProfiles();
        var c = await Workspace.ConnectAsync(d.Profile);
        if (c != null) Explorer.Reveal(d.Profile);
        return c;
    }
    async void NewConnection_Click(object s, RoutedEventArgs e) => await NewConnectionAsync();
    async void OpenSqlite_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "SQLite database|*.db;*.sqlite;*.sqlite3;*.db3|All files|*.*" };
        if (d.ShowDialog(this) == true) await OpenSqliteAsync(d.FileName);
    }
    async void NewSqlite_Click(object s, RoutedEventArgs e) { if (AskNewFile("New SQLite database", "database.db") is { } f && CreateFile(f)) await OpenSqliteAsync(f); }

    string? AskNewFile(string title, string name)
    {
        var d = new SaveFileDialog { Title = title, FileName = name, Filter = "SQLite database|*.db|All files|*.*", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }
    static bool CreateFile(string path)
    {
        try { File.Delete(path); DbSession.CreateSqliteFile(path); return true; }
        catch (Exception e) { Msg.Error(e, "Could not create the file"); return false; }
    }

    async void Sample_Click(object s, RoutedEventArgs e)
    {
        var (current, _) = CurrentTarget();
        if (current?.Profile.Kind == DbKind.MariaDb)
        {
            var answer = Msg.Show("Sample database", $"Create the database kreaton_sample on {current.Profile.Name}, or a SQLite file?\n\nIf kreaton_sample exists there already, its sample tables are replaced.", $"On {current.Profile.Name}", "Cancel", null, "SQLite file");
            if (answer is null) return;
            if (answer == true) { await RunSampleAsync(current); return; }
        }
        if (AskNewFile("Create sample database", "kreaton_sample.db") is not { } f || !CreateFile(f)) return;
        if (await OpenSqliteAsync(f) is { } c) await RunSampleAsync(c);
    }

    async Task RunSampleAsync(LiveConnection c)
    {
        try
        {
            await using var session = await c.OpenSessionAsync(null);
            var r = await session.ExecuteAsync(File.ReadAllText(SampleFiles(c.Profile.Kind)[0]));
            if (r.FirstOrDefault(x => x.Error != null) is { } bad) { Msg.Info(bad.Error!, "The sample could not be created"); return; }
            await c.LoadDatabasesAsync();
            await c.RefreshAsync(session.Database);
            Explorer.Rebuild();
            Explorer.Reveal(c.Profile);
            var q = NewQuery(File.ReadAllText(SampleFiles(c.Profile.Kind)[2]), c, session.Database, title: "Joins");
            q.RunCommand(Cmd.RunCurrent);
        }
        catch (Exception e) { Msg.Error(e, "The sample could not be created"); }
    }

    static List<string> SampleFiles(DbKind kind)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Samples", kind == DbKind.Sqlite ? "sqlite" : "mariadb");
        return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.sql").Order().ToList() : [];
    }

    void FillSamples()
    {
        SamplesMenu.Items.Clear();
        var kind = Active?.Kind ?? _last?.Profile.Kind ?? DbKind.Sqlite;
        SamplesMenu.Items.Add(new MenuItem { Header = $"For {SqlLanguage.For(kind).DisplayName}", IsEnabled = false });
        foreach (var f in SampleFiles(kind))
        {
            var name = Path.GetFileNameWithoutExtension(f)[3..];
            var m = new MenuItem { Header = name, Icon = new Icon("file") };
            m.Click += (_, _) => NewQuery(File.ReadAllText(f), title: name);
            SamplesMenu.Items.Add(m);
        }
        SamplesMenu.Items.Add(new Separator());
        var create = new MenuItem { Header = "Create the database that the samples use…" };
        create.Click += Sample_Click;
        SamplesMenu.Items.Add(create);
    }

    void Settings_Click(object s, RoutedEventArgs e) { if (new SettingsDialog().ShowDialog() == true) { ThemeItem.IsChecked = Workspace.Settings.DarkTheme; Claude.Refresh(); } }
    void Theme_Click(object s, RoutedEventArgs e)
    {
        Workspace.Settings.DarkTheme = !Workspace.Settings.DarkTheme;
        ThemeItem.IsChecked = Workspace.Settings.DarkTheme;
        App.ApplyTheme();
        Workspace.SaveSettings();
    }
    void Exit_Click(object s, RoutedEventArgs e) => Close();
    void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Maximize_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void History_Click(object s, RoutedEventArgs e) => ToggleLeft("history");
    void HelpTopic_Click(object s, RoutedEventArgs e) { ShowRight("help"); Help.OpenTopic((string)((MenuItem)s).Tag); }
    void About_Click(object s, RoutedEventArgs e) => new AboutDialog().ShowDialog();

    void ConnectionButton_Click(object s, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ConnectionButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var p in Workspace.Profiles)
        {
            var m = new MenuItem { Header = new TextBlock { Text = p.Name }, IsChecked = (Active?.Connection ?? _last)?.Profile == p };
            m.Click += async (_, _) =>
            {
                if (await Workspace.ConnectAsync(p) is not { } c) return;
                _last = c;
                if (Active is QueryView q) await q.UseConnectionAsync(c, c.DefaultDatabase);
                UpdateStatus();
            };
            menu.Items.Add(m);
        }
        if (menu.Items.Count > 0) menu.Items.Add(new Separator());
        var add = new MenuItem { Header = "New connection…", Icon = new Icon("plus") };
        add.Click += NewConnection_Click;
        menu.Items.Add(add);
        menu.IsOpen = true;
    }

    // ---- tool windows

    void LeftStripe_Down(object s, MouseButtonEventArgs e) { ToggleLeft((string)((FrameworkElement)s).Tag); e.Handled = true; }
    void RightStripe_Down(object s, MouseButtonEventArgs e) { ToggleRight((string)((FrameworkElement)s).Tag); e.Handled = true; }

    void ToggleLeft(string name)
    {
        if (_left != null) _leftWidth = LeftCol.Width;
        _left = _left == name ? null : name;
        LeftCol.Width = _left is null ? new GridLength(0) : _leftWidth;
        LeftHost.Visibility = LeftSplit.Visibility = Show(_left != null);
        Explorer.Visibility = Show(_left == "explorer");
        History.Visibility = Show(_left == "history");
        ExplorerStripe.IsChecked = _left == "explorer";
        HistoryStripe.IsChecked = _left == "history";
    }

    void ToggleRight(string name)
    {
        if (_right != null) _rightWidth = RightCol.Width;
        _right = _right == name ? null : name;
        RightCol.Width = _right is null ? new GridLength(0) : _rightWidth;
        RightHost.Visibility = RightSplit.Visibility = Show(_right != null);
        Help.Visibility = Show(_right == "help");
        Claude.Visibility = Show(_right == "claude");
        HelpStripe.IsChecked = _right == "help";
        ClaudeStripe.IsChecked = _right == "claude";
        if (_right == "claude") Claude.Refresh();
    }
    static Visibility Show(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
    public void ShowRight(string name) { if (_right != name) ToggleRight(name); }

    void ShowContextHelp()
    {
        ShowRight("help");
        if (Active is { } d) Help.SetKind(d.Kind);
        if (Active is QueryView q && q.Editor.WordAtCaret() is { Length: > 0 } word) Help.LookUp(word);
    }

    /// <summary>Inserts text from help or Claude in the open query, or in a new one.</summary>
    public void InsertSql(string sql)
    {
        if (Active is QueryView q) q.Editor.InsertAtCaret(sql); else NewQuery(sql);
    }

    // ---- closing

    async void OnClosing(object? s, System.ComponentModel.CancelEventArgs e)
    {
        if (_closing) return;
        // Asking about unsaved work takes time, so the first close is stopped and repeated when all is clear
        e.Cancel = true;
        await System.Windows.Threading.Dispatcher.Yield();
        foreach (var t in Tabs.Items.OfType<TabItem>().ToList()) if (!await CloseTabAsync(t)) { Updater.CloseCancelled(); return; }
        foreach (var p in Workspace.Profiles.ToList()) if (Workspace.Find(p) is { } c) await Workspace.DisconnectAsync(c);
        _closing = true;
        Close();
    }
}
