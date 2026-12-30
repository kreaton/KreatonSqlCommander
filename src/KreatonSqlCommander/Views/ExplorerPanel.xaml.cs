using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class ExplorerPanel : UserControl
{
    sealed record Node(string Type, string Path, ConnectionProfile Profile, string Database = "", string Name = "", TableInfo? Table = null);
    readonly HashSet<string> _expanded = [];

    public ExplorerPanel()
    {
        InitializeComponent();
        Workspace.Profiles.CollectionChanged += (_, _) => Rebuild();
        Workspace.Connected += c => { c.SchemaChanged += _ => Rebuild(); _expanded.Add(IdOf(c.Profile)); Rebuild(); };
        Workspace.Disconnected += c => { _expanded.RemoveWhere(x => x.StartsWith(IdOf(c.Profile))); Rebuild(); };
        Rebuild();
    }

    static string IdOf(ConnectionProfile p) => p.Id.ToString();

    public (LiveConnection? Conn, string Db) SelectedTarget
    {
        get
        {
            if ((Tree.SelectedItem as TreeViewItem)?.Tag is not Node n || Workspace.Find(n.Profile) is not { } c) return (null, "");
            return (c, n.Database.Length > 0 ? n.Database : c.DefaultDatabase);
        }
    }

    public void Reveal(ConnectionProfile p)
    {
        _expanded.Add(IdOf(p));
        if (Workspace.Find(p) is { } c)
        {
            if (p.Kind == DbKind.MariaDb && c.DefaultDatabase.Length > 0) _expanded.Add($"{IdOf(p)}/{c.DefaultDatabase}");
            _expanded.Add($"{IdOf(p)}/{(p.Kind == DbKind.Sqlite ? "main" : c.DefaultDatabase)}/Tables");
        }
        Rebuild();
        if (Tree.Items.OfType<TreeViewItem>().FirstOrDefault(i => ((Node)i.Tag).Profile == p) is { } item) { item.IsSelected = true; item.BringIntoView(); }
    }

    // ---- building the tree

    bool _rebuilding;
    public void Rebuild()
    {
        _rebuilding = true;
        var selected = ((Tree.SelectedItem as TreeViewItem)?.Tag as Node)?.Path;
        Tree.Items.Clear();
        foreach (var p in Workspace.Profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var live = Workspace.Find(p);
            var item = Make(new Node("connection", IdOf(p), p), p.Name, "database", live is null ? "Fg.Muted" : "Icon.Db", p.Kind == DbKind.Sqlite ? "SQLite" : "MariaDB", p.Describe());
            if (live is null) item.Items.Add(Placeholder("Connecting…"));
            else if (p.Kind == DbKind.Sqlite) FillDatabase(item, live, "main");
            else
                foreach (var db in live.Databases)
                {
                    var d = Make(new Node("database", $"{IdOf(p)}/{db}", p, db), db, "database", "Icon.Db");
                    FillDatabase(d, live, db);
                    item.Items.Add(d);
                }
            Tree.Items.Add(item);
        }
        Empty.Visibility = Tree.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (selected != null && FindItem(Tree.Items, selected) is { } s) s.IsSelected = true;
        _rebuilding = false;
    }

    static TreeViewItem? FindItem(ItemCollection items, string path)
    {
        foreach (var i in items.OfType<TreeViewItem>())
        {
            if (i.Tag is not Node n) continue;
            if (n.Path == path) return i;
            if (path.StartsWith(n.Path + "/") && FindItem(i.Items, path) is { } f) return f;
        }
        return null;
    }

    static TreeViewItem Placeholder(string text)
    {
        var t = new TextBlock { Text = text };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Fg.Muted");
        return new TreeViewItem { Header = t };
    }

    TreeViewItem Make(Node node, string text, string icon, string brush, string? hint = null, string? tip = null)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new Icon(icon, brush) { Width = 14, Height = 14, Margin = new Thickness(1, 0, 6, 0) });
        head.Children.Add(new TextBlock { Text = text });
        if (!string.IsNullOrEmpty(hint))
        {
            var h = new TextBlock { Text = hint, Margin = new Thickness(7, 1, 8, 0), FontSize = 11.5 };
            h.SetResourceReference(TextBlock.ForegroundProperty, "Fg.Muted");
            head.Children.Add(h);
        }
        var item = new TreeViewItem { Header = head, Tag = node, ToolTip = tip, IsExpanded = _expanded.Contains(node.Path) };
        ToolTipService.SetInitialShowDelay(item, 700);
        item.Expanded += OnExpanded;
        item.Collapsed += (_, e) => { if (e.OriginalSource == item) _expanded.Remove(node.Path); };
        item.ContextMenuOpening += (_, e) => { if (Tree.SelectedItem == item) item.ContextMenu = BuildMenu(node); };
        item.ContextMenu = new ContextMenu();
        return item;
    }

    async void OnExpanded(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource != sender || sender is not TreeViewItem { Tag: Node node } item) return;
        _expanded.Add(node.Path);
        if (node.Type == "connection" && Workspace.Find(node.Profile) is null)
        {
            if (await Workspace.ConnectAsync(node.Profile) is null) { item.IsExpanded = false; return; }
            Reveal(node.Profile);
        }
        else if (node.Type is "connection" or "database" && Workspace.Find(node.Profile) is { } live && (node.Type == "database" || node.Profile.Kind == DbKind.Sqlite))
        {
            var db = node.Type == "database" ? node.Database : "main";
            if (live.Cached(db) is null) await LoadAsync(live, db);
        }
        else if (node.Type == "table" && item.Items.Count == 1 && item.Items[0] is TreeViewItem { Tag: null }) FillTable(item, node);
    }

    async Task LoadAsync(LiveConnection live, string db)
    {
        try { await live.SchemaAsync(db); }
        catch (Exception ex) { Msg.Error(ex, $"Could not read {db}"); return; }
        Rebuild();
    }

    void FillDatabase(TreeViewItem parent, LiveConnection live, string db)
    {
        var p = live.Profile;
        if (live.Cached(db) is not { } schema)
        {
            parent.Items.Add(Placeholder("Loading…"));
            if (parent.IsExpanded) Dispatcher.BeginInvoke(async () => { if (live.Cached(db) is null) await LoadAsync(live, db); });
            return;
        }
        var filter = Filter.Text.Trim();
        var root = $"{IdOf(p)}/{db}";
        void Group(string title, IEnumerable<TableInfo> tables, string icon, string brush)
        {
            var list = tables.Where(t => t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            if (list.Count == 0 && (title != "Tables" || filter.Length > 0)) return;
            var g = Make(new Node("group", $"{root}/{title}", p, db, title), title, "folder", "Fg.Muted", list.Count.ToString());
            if (filter.Length > 0) g.IsExpanded = true;
            foreach (var t in list)
            {
                var node = new Node("table", $"{root}/{title}/{t.Name}", p, db, t.Name, t);
                var item = Make(node, t.Name, icon, brush);
                if (item.IsExpanded) FillTable(item, node); else item.Items.Add(Placeholder(""));
                g.Items.Add(item);
            }
            parent.Items.Add(g);
        }
        Group("Tables", schema.Tables.Where(t => !t.IsView), "table", "Icon.Table");
        Group("Views", schema.Tables.Where(t => t.IsView), "view", "Icon.View");
        foreach (var (type, title, icon) in new[] { ("TRIGGER", "Triggers", "trigger"), ("PROCEDURE", "Procedures", "routine"), ("FUNCTION", "Functions", "routine"), ("EVENT", "Events", "history") })
        {
            var list = schema.Objects.Where(o => o.Type == type && o.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();
            if (list.Count == 0) continue;
            var g = Make(new Node("group", $"{root}/{title}", p, db, title), title, "folder", "Fg.Muted", list.Count.ToString());
            foreach (var o in list) g.Items.Add(Make(new Node(type, $"{root}/{title}/{o.Name}", p, db, o.Name), o.Name, icon, "Icon.Key", o.Parent));
            parent.Items.Add(g);
        }
    }

    void FillTable(TreeViewItem item, Node node)
    {
        item.Items.Clear();
        foreach (var c in node.Table!.Columns)
        {
            bool fk = node.Table.ForeignKeys.Any(f => f.Columns.Contains(c.Name));
            item.Items.Add(Make(node with { Type = "column", Path = $"{node.Path}/{c.Name}", Name = c.Name }, c.Name, c.IsPrimaryKey ? "key" : fk ? "link" : "column", c.IsPrimaryKey ? "Icon.Key" : fk ? "Icon.Db" : "Icon.Column", c.Type.ToLowerInvariant() + (c.NotNull || c.IsPrimaryKey ? "" : ", null")));
        }
        foreach (var i in node.Table.Indexes)
            item.Items.Add(Make(node with { Type = "index", Path = $"{node.Path}/ix/{i.Name}", Name = i.Name }, i.Name, "index", "Fg.Muted", $"{(i.Unique ? "unique, " : "")}{string.Join(", ", i.Columns)}"));
        if (item.Items.Count == 0) item.Items.Add(Placeholder("No columns could be read"));
    }

    // ---- actions

    ContextMenu BuildMenu(Node n)
    {
        var menu = new ContextMenu();
        var w = MainWindow.Current;
        var live = Workspace.Find(n.Profile);
        void Add(string text, string? icon, Action run, bool on = true) { var m = new MenuItem { Header = text, Icon = icon is null ? null : new Icon(icon), IsEnabled = on }; m.Click += (_, _) => run(); menu.Items.Add(m); }
        void Sep() => menu.Items.Add(new Separator());
        string Q(string s) => SqlText.QuoteIfNeeded(n.Profile.Kind, s);
        var db = n.Database.Length > 0 ? n.Database : live?.DefaultDatabase ?? "";

        switch (n.Type)
        {
            case "connection" when live is null:
                Add("Connect", "database", async () => { if (await Workspace.ConnectAsync(n.Profile) != null) Reveal(n.Profile); });
                Add("Edit…", "edit", () => Edit(n.Profile));
                Add("Remove from list", "trash", () => Remove(n.Profile));
                break;
            case "connection" or "database" or "group" when live != null:
                Add("New query", "plus", () => w.NewQuery("", live, db));
                Add("New table…", "table", () => w.NewQuery(NewTable(n.Profile.Kind), live, db, title: "New table"));
                Add("Import CSV as new table…", "import", () => w.ImportCsv(null, live, db));
                Add("Refresh", "refresh", async () => await RefreshAsync(live, db));
                if (n.Type == "database") { Sep(); Add("Drop database…", "trash", () => DropObject(live, "DATABASE", n.Database, n.Database)); }
                if (n.Type == "connection")
                {
                    if (n.Profile.Kind == DbKind.MariaDb) Add("New database…", "database", () => NewDatabase(live));
                    Sep();
                    Add("Disconnect", "close", async () => await Workspace.DisconnectAsync(live));
                }
                break;
            case "table" when live != null:
            {
                var t = n.Table!;
                var cols = t.Columns.Count == 0 ? "*" : string.Join(", ", t.Columns.Select(c => Q(c.Name)));
                Add(t.IsView ? "Show data" : "Edit data", t.IsView ? "view" : "edit", () => w.OpenTable(live, db, t));
                Add("Structure", "column", () => w.OpenTable(live, db, t, true));
                Add("Select first 1,000 rows", "play", () => w.NewQuery($"SELECT {cols}\nFROM {Q(t.Name)}\nLIMIT 1000;", live, db, true, t.Name));
                Add("Query builder", "builder", () => { if (live.Cached(db) is { } s) w.OpenBuilder(live, db, s, t); });
                Sep();
                var script = new MenuItem { Header = "Script as", Icon = new Icon("file") };
                void Script(string name, Func<Task<string>> make) { var m = new MenuItem { Header = name }; m.Click += async (_, _) => { try { w.NewQuery(await make(), live, db, title: t.Name); } catch (Exception e) { Msg.Error(e, "Could not make the script"); } }; script.Items.Add(m); }
                var write = t.Columns.Where(c => !c.IsGenerated && !c.IsAutoIncrement).ToList();
                var key = t.Columns.Where(c => c.IsPrimaryKey).ToList();
                var where = key.Count == 0 ? "/* condition */" : string.Join(" AND ", key.Select(c => $"{Q(c.Name)} = ?"));
                Script("CREATE", async () => await (await live.SessionAsync()).GetDdlAsync(db, t.IsView ? "VIEW" : "TABLE", t.Name));
                Script("SELECT", () => Task.FromResult($"SELECT {cols}\nFROM {Q(t.Name)};"));
                if (!t.IsView)
                {
                    Script("INSERT", () => Task.FromResult($"INSERT INTO {Q(t.Name)} ({string.Join(", ", write.Select(c => Q(c.Name)))})\nVALUES ({string.Join(", ", write.Select(c => $"/* {c.Name} {c.Type} */ NULL"))});"));
                    Script("UPDATE", () => Task.FromResult($"UPDATE {Q(t.Name)}\nSET {string.Join(",\n    ", write.Select(c => $"{Q(c.Name)} = ?"))}\nWHERE {where};"));
                    Script("DELETE", () => Task.FromResult($"DELETE FROM {Q(t.Name)}\nWHERE {where};"));
                }
                menu.Items.Add(script);
                Add("Insert name in editor", "insert", () => w.InsertSql(Q(t.Name)));
                Sep();
                if (!t.IsView) Add("Delete all rows…", null, () => DeleteRows(live, db, t));
                Add(t.IsView ? "Drop view…" : "Drop table…", "trash", () => DropObject(live, t.IsView ? "VIEW" : "TABLE", db, t.Name));
                break;
            }
            case "column": Add("Insert name in editor", "insert", () => w.InsertSql(Q(n.Name))); Add("Copy name", "copy", () => ClipboardText.Set(n.Name)); break;
            case "index" when live != null: Add("Copy name", "copy", () => ClipboardText.Set(n.Name)); Add("Drop index…", "trash", () => DropObject(live, "INDEX", db, n.Name, n.Table!.Name)); break;
            case "TRIGGER" or "PROCEDURE" or "FUNCTION" or "EVENT" when live != null:
                Add("Script as CREATE", "file", () => OpenDdl(live, db, n));
                Sep();
                Add($"Drop {n.Type.ToLowerInvariant()}…", "trash", () => DropObject(live, n.Type, db, n.Name));
                break;
        }
        return menu;
    }

    static async void OpenDdl(LiveConnection live, string db, Node n)
    {
        try { MainWindow.Current.NewQuery(await (await live.SessionAsync()).GetDdlAsync(db, n.Type, n.Name), live, db, title: n.Name); }
        catch (Exception e) { Msg.Error(e, "Could not read the definition"); }
    }

    static string NewTable(DbKind k) => k == DbKind.Sqlite
        ? "CREATE TABLE new_table (\n    id          INTEGER PRIMARY KEY,\n    name        TEXT NOT NULL,\n    amount      REAL,\n    created_at  DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP\n);\n"
        : "CREATE TABLE new_table (\n    id          INT AUTO_INCREMENT PRIMARY KEY,\n    name        VARCHAR(100) NOT NULL,\n    amount      DECIMAL(10,2),\n    created_at  DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP\n) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;\n";

    static async Task<bool> RunAsync(LiveConnection live, string db, string sql, bool noDatabase = false)
    {
        try
        {
            await using var s = noDatabase ? await live.OpenSessionAsync("information_schema") : await live.OpenSessionAsync(db);
            var r = await s.ExecuteAsync(sql);
            if (r.FirstOrDefault(x => x.Error != null) is { } bad) { Msg.Info(bad.Error!, "It did not work"); return false; }
            return true;
        }
        catch (Exception e) { Msg.Error(e, "It did not work"); return false; }
    }

    static async void DropObject(LiveConnection live, string type, string db, string name, string? onTable = null)
    {
        var k = live.Profile.Kind;
        var sql = $"DROP {type} {SqlText.Quote(k, name)}" + (type == "INDEX" && k == DbKind.MariaDb ? $" ON {SqlText.Quote(k, onTable!)}" : "") + ";";
        var warning = type switch { "DATABASE" => $"This removes the database {name} with all its tables and data.", "TABLE" => $"This removes the table {name} and all its rows.", _ => $"This removes the {type.ToLowerInvariant()} {name}." };
        if (!Msg.Confirm($"Drop {type.ToLowerInvariant()}", warning + " It cannot be undone.", "Drop", sql)) return;
        if (!await RunAsync(live, db, sql, type == "DATABASE")) return;
        try { if (type == "DATABASE") { await live.LoadDatabasesAsync(); MainWindow.Current.Explorer.Rebuild(); } else await live.RefreshAsync(db); }
        catch (Exception e) { Msg.Error(e, "Could not refresh"); }
    }

    static async void DeleteRows(LiveConnection live, string db, TableInfo t)
    {
        var sql = $"DELETE FROM {SqlText.Quote(live.Profile.Kind, t.Name)};";
        if (Msg.Confirm("Delete all rows", $"This deletes every row in {t.Name}. It cannot be undone.", "Delete all rows", sql)) await RunAsync(live, db, sql);
    }

    async void NewDatabase(LiveConnection live)
    {
        if (Msg.Prompt("New database", "Name:") is not { Length: > 0 } name) return;
        if (!await RunAsync(live, "", $"CREATE DATABASE {SqlText.Quote(DbKind.MariaDb, name)} DEFAULT CHARACTER SET utf8mb4;", true)) return;
        await live.LoadDatabasesAsync();
        Rebuild();
    }

    void Edit(ConnectionProfile p)
    {
        var d = new ConnectionDialog(p);
        if (d.ShowDialog() != true) return;
        Workspace.Profiles[Workspace.Profiles.IndexOf(p)] = d.Profile;
        Workspace.SaveProfiles();
    }

    static void Remove(ConnectionProfile p)
    {
        if (!Msg.Confirm("Remove connection", $"Remove {p.Name} from the list? The database itself is not touched.", "Remove")) return;
        Workspace.Profiles.Remove(p);
        Workspace.SaveProfiles();
    }

    static async Task RefreshAsync(LiveConnection c, string db)
    {
        try { await c.LoadDatabasesAsync(); if (db.Length > 0) await c.RefreshAsync(db); else MainWindow.Current.Explorer.Rebuild(); }
        catch (Exception e) { Msg.Error(e, "Could not refresh"); }
    }

    // ---- events

    async void Refresh_Click(object s, RoutedEventArgs e)
    {
        var (c, db) = SelectedTarget;
        if (c is null) (c, db) = MainWindow.Current.CurrentTarget();
        if (c != null) await RefreshAsync(c, db);
    }
    async void Add_Click(object s, RoutedEventArgs e)
    {
        var d = new ConnectionDialog(null);
        if (d.ShowDialog() != true) return;
        Workspace.Profiles.Add(d.Profile);
        Workspace.SaveProfiles();
        if (await Workspace.ConnectAsync(d.Profile) != null) Reveal(d.Profile);
    }
    void Filter_Changed(object s, TextChangedEventArgs e) => Rebuild();

    void Tree_RightDown(object s, MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is TreeViewItem { Tag: Node n } i) { i.IsSelected = true; i.ContextMenu = BuildMenu(n); break; }
    }
    void Tree_LeftDown(object s, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        // Only on the row itself. The arrow and empty space keep their normal meaning.
        for (var d = e.OriginalSource as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is System.Windows.Controls.Primitives.ToggleButton) return;
            if (d is TreeViewItem i) { if (i.IsSelected && Activate()) e.Handled = true; return; }
        }
    }
    void Tree_Selected(object s, RoutedPropertyChangedEventArgs<object> e) { if (!_rebuilding && SelectedTarget is { Conn: { } c } t) MainWindow.Current?.Touch(c, t.Db); }
    void Tree_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter && Activate()) e.Handled = true; }

    bool Activate()
    {
        if ((Tree.SelectedItem as TreeViewItem)?.Tag is not Node n || Workspace.Find(n.Profile) is not { } live) return false;
        if (n.Type == "table") { MainWindow.Current.OpenTable(live, n.Database, n.Table!); return true; }
        if (n.Type is "TRIGGER" or "PROCEDURE" or "FUNCTION" or "EVENT") { OpenDdl(live, n.Database, n); return true; }
        return false;
    }
}
