using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class TableView : DocumentView
{
    const int PageSize = 500;
    TableInfo _table;
    DbSession? _session;
    TableEditor? _editor;
    int _offset;
    string? _sort;
    bool _descending, _busy, _saving;
    string _where = "";

    public string TableName => _table.Name;

    public TableView(LiveConnection conn, string db, TableInfo table, bool structure)
    {
        InitializeComponent();
        Connection = conn; Database = db; _table = table; LastKind = conn.Profile.Kind;
        Title = table.Name;
        IconKind = table.IsView ? "view" : "table";
        Ddl.Kind = Kind;
        Grid.Kind = Kind;
        Grid.TableName = table.Name;
        Grid.ServerSort = async (c, d) => { if (await SettleAsync()) { _sort = c; _descending = d; _offset = 0; await LoadAsync(false); } };
        Grid.ExtendMenu = items =>
        {
            if (Grid.IsReadOnly) return;
            void Add(string text, string icon, RoutedEventHandler run) { var m = new MenuItem { Header = text, Icon = new Icon(icon) }; m.Click += run; items.Add(m); }
            Add("Set to NULL", "minus", Null_Click);
            Add("Add row", "plus", Add_Click);
            Add("Copy to new row", "copy", Duplicate_Click);
            Add("Delete rows", "trash", Delete_Click);
            items.Add(new Separator());
        };
        var row = new Style(typeof(DataGridRow), (Style)Application.Current.FindResource(typeof(DataGridRow)));
        foreach (var (state, brush) in new[] { (RowState.Added, "Mark.Added"), (RowState.Deleted, "Mark.Deleted") })
        {
            var t = new DataTrigger { Binding = new Binding(nameof(GridRow.State)), Value = state };
            t.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension(brush)));
            row.Triggers.Add(t);
        }
        Grid.RowStyle = row;
        Grid.CellEditEnding += (_, _) => Dispatcher.BeginInvoke(UpdateState);
        Grid.PreviewKeyDown += (_, e) =>
        {
            if (Grid.IsReadOnly || e.OriginalSource is TextBox) return;
            if (e.Key == Key.Insert) { Add_Click(this, new()); e.Handled = true; }
            else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.Control) { Delete_Click(this, new()); e.Handled = true; }
            else if (e.Key == Key.F4) Dispatcher.BeginInvoke(UpdateState);
        };
        Workspace.Disconnected += OnDisconnected;
        ShowStructure(structure);
        ShowColumns();
        Loaded += Start;
    }

    async void Start(object s, RoutedEventArgs e) { Loaded -= Start; await LoadAsync(true); }

    async void OnDisconnected(LiveConnection c)
    {
        if (c != Connection) return;
        if (_session != null) await _session.DisposeAsync();
        Grid.IsReadOnly = true;
        EditBar.IsEnabled = Where.IsEnabled = false;
        ShowNote("The connection is closed. Open the table again from the explorer.");
    }

    public void ShowStructure(bool on) => Pages.SelectedIndex = on ? 1 : 0;
    public override void FocusContent() => Grid.Focus();
    void ShowNote(string? text) { NoteText.Text = text; Note.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible; }

    // ---- reading

    async Task LoadAsync(bool columns)
    {
        if (_busy || Connection is null) return;
        _busy = true;
        Busy.Visibility = Visibility.Visible;
        try
        {
            if (_session is not { IsOpen: true }) { if (_session != null) await _session.DisposeAsync(); _session = await Connection.OpenSessionAsync(Database); _editor = null; }
            _editor ??= new TableEditor(_session, Database, _table);
            var page = await _editor.LoadAsync(_where, _sort, _descending, PageSize, _offset);
            Grid.RowOffset = _offset;
            var rows = page.Rows.Select(r => new GridRow(r.Values, r));
            if (columns) Grid.Load(page.Columns, rows, page.Columns.Select((c, i) => i < _table.Columns.Count ? Hint(_table.Columns[i]) : c.Name).ToList()); else Grid.SetRows(rows);
            bool edit = _editor.CanEdit;
            Grid.IsReadOnly = !edit;
            ShowNote(edit || _table.IsView ? null : Connection.Profile.ReadOnly ? "This connection is read-only." : "This table has no primary key or unique key, so rows cannot be edited here. Add a key, or use an UPDATE statement.");
            foreach (var b in new[] { AddButton, CopyRowButton, DeleteButton, NullButton }) b.IsEnabled = edit;
            PageText.Text = page.Rows.Count == 0 ? "No rows" : $"Rows {_offset + 1:N0} to {_offset + page.Rows.Count:N0}";
            Previous.IsEnabled = _offset > 0;
            Next.IsEnabled = page.HasMore;
            if (columns && Ddl.Text.Length == 0) Ddl.Text = await _session.GetDdlAsync(Database, _table.IsView ? "VIEW" : "TABLE", _table.Name);
            UpdateState();
            _ = CountAsync(_editor, _where);
        }
        catch (Exception e) { Msg.Error(e, $"Could not read {_table.Name}"); }
        finally { _busy = false; Busy.Visibility = Visibility.Collapsed; }
    }

    async Task CountAsync(TableEditor editor, string where)
    {
        try { var n = await editor.CountAsync(where); if (where == _where) { _count = Words.Rows(n) + (where.Length > 0 ? " with this filter" : ""); UpdateState(); } }
        catch (Exception) { /* the count is only information */ }
    }
    string _count = "";

    static string Hint(ColumnInfo c) => $"{c.Name}\n{c.Type}{(c.IsPrimaryKey ? "\nPrimary key" : "")}{(c.NotNull ? "\nNOT NULL" : "")}{(c.Default is null ? "" : $"\nDefault {c.Default}")}{(c.IsGenerated ? "\nCalculated by the database" : "")}{(c.IsAutoIncrement ? "\nNumbered automatically" : "")}";

    void ShowColumns()
    {
        Structure.Children.Clear();
        void Section(string title, string[] heads, IEnumerable<object?[]> rows)
        {
            var list = rows.ToList();
            Structure.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("Heading"), Margin = new Thickness(0, 6, 0, 6) });
            if (list.Count == 0) { Structure.Children.Add(new TextBlock { Text = "None", Style = (Style)FindResource("Muted"), Margin = new Thickness(0, 0, 0, 14) }); return; }
            var g = new SqlGrid { Margin = new Thickness(0, 0, 0, 16), HorizontalAlignment = HorizontalAlignment.Left, HeadersVisibility = DataGridHeadersVisibility.Column };
            g.Load(heads.Select(h => new ResultColumn(h, "")).ToList(), list.Select(r => new GridRow(r)));
            g.PreviewMouseWheel += (_, e) => { e.Handled = true; ((UIElement)Structure.Parent).RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent }); };
            Structure.Children.Add(g);
        }
        Section("Columns", ["Name", "Type", "Key", "Required", "Default", "Extra"], _table.Columns.Select(c => new object?[] { c.Name, c.Type, c.IsPrimaryKey ? "Primary" : "", c.NotNull ? "Yes" : "", c.Default ?? "", c.IsAutoIncrement ? "Automatic number" : c.IsGenerated ? "Calculated" : "" }));
        if (_table.IsView) return;
        Section("Indexes", ["Name", "Columns", "Unique"], _table.Indexes.Select(i => new object?[] { i.Name, string.Join(", ", i.Columns), i.Unique ? "Yes" : "" }));
        Section("Foreign keys", ["Columns", "References", "Name"], _table.ForeignKeys.Select(f => new object?[] { string.Join(", ", f.Columns), $"{f.RefTable} ({string.Join(", ", f.RefColumns)})", f.Name }));
    }

    // ---- editing

    IEnumerable<GridRow> Dirty => Grid.Rows.Where(r => r.State != RowState.Unchanged);

    void UpdateState()
    {
        int n = Dirty.Count();
        UndoButton.IsEnabled = PreviewButton.IsEnabled = n > 0;
        SaveButton.Content = n > 0 ? $"Save {n}" : "Save";
        IsDirty = n > 0;
        Status = (n > 0 ? $"{n} unsaved {(n == 1 ? "change" : "changes")}   " : "") + _count;
        OnChanged();
        CommandManager.InvalidateRequerySuggested();
    }

    bool Commit() => Grid.CommitEdit(DataGridEditingUnit.Row, true);

    /// <summary>Asks about unsaved changes before the rows are replaced.</summary>
    async Task<bool> SettleAsync()
    {
        Commit();
        if (!Dirty.Any()) return true;
        var a = Msg.Show("Unsaved changes", $"Save the changes in {_table.Name}?", "Save", "Cancel", null, "Don't save");
        if (a is null) return false;
        return a == false || await SaveAsync(false);
    }

    async Task<bool> SaveAsync(bool reload)
    {
        if (_saving) return false; // a second Ctrl+S would save the same rows twice
        Commit();
        var rows = Dirty.ToList();
        if (rows.Count == 0 || _editor is null) return true;
        _saving = true;
        Busy.Visibility = Visibility.Visible;
        Grid.IsReadOnly = true;
        EditBar.IsEnabled = false;
        try { await _editor.SaveAsync(rows.Select(r => r.Edit!)); }
        catch (Exception e) { Msg.Error(e, "Nothing was saved"); return false; }
        finally
        {
            _saving = false;
            Busy.Visibility = Visibility.Collapsed;
            // The connection may have been closed in the meantime
            EditBar.IsEnabled = _session is { IsOpen: true };
            Grid.IsReadOnly = !(EditBar.IsEnabled && _editor.CanEdit);
        }
        // Show the rows as saved now, because reading the table again can fail
        foreach (var r in rows) if (r.State == RowState.Deleted) Grid.Rows.Remove(r); else r.Refresh();
        UpdateState();
        if (reload) await LoadAsync(false);
        return true;
    }

    void Add_Click(object s, RoutedEventArgs e) => AddRow(EditRow.New(Grid.ResultColumns.Count));
    void Duplicate_Click(object s, RoutedEventArgs e)
    {
        if (Grid.Current is not { } c) return;
        var copy = EditRow.New(Grid.ResultColumns.Count);
        for (int i = 0; i < _table.Columns.Count; i++) if (!_table.Columns[i].IsAutoIncrement && !_table.Columns[i].IsGenerated) copy.Set(i, c.Row[i]);
        AddRow(copy);
    }
    void AddRow(EditRow r)
    {
        if (Grid.IsReadOnly) return;
        Commit();
        var row = new GridRow(r.Values, r);
        Grid.Rows.Add(row);
        Grid.ScrollIntoView(row);
        int first = Math.Max(0, _table.Columns.FindIndex(c => !c.IsAutoIncrement && !c.IsGenerated));
        Grid.SelectedCells.Clear();
        Grid.CurrentCell = new DataGridCellInfo(row, Grid.Columns[first]);
        Grid.SelectedCells.Add(Grid.CurrentCell);
        UpdateState();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { Grid.Focus(); Grid.BeginEdit(); });
    }

    void Delete_Click(object s, RoutedEventArgs e)
    {
        Commit();
        var rows = Grid.SelectedCells.Select(c => c.Item).OfType<GridRow>().Distinct().ToList();
        bool restore = rows.All(r => r.State == RowState.Deleted);
        foreach (var r in rows)
        {
            if (r.Edit!.IsNew) { Grid.Rows.Remove(r); continue; }
            r.Edit.IsDeleted = !restore;
            r.Refresh();
        }
        UpdateState();
    }

    void Null_Click(object s, RoutedEventArgs e)
    {
        Commit();
        foreach (var c in Grid.SelectedCells.ToList()) if (c.Item is GridRow r && c.Column is ValueColumn v) r.Set(v.Index, null);
        UpdateState();
    }

    void Undo_Click(object s, RoutedEventArgs e)
    {
        Grid.CancelEdit(DataGridEditingUnit.Row);
        foreach (var r in Dirty.ToList()) if (r.Edit!.IsNew) Grid.Rows.Remove(r); else { r.Edit.Revert(); r.Refresh(); }
        UpdateState();
    }

    void Preview_Click(object s, RoutedEventArgs e)
    {
        Commit();
        try { Msg.Show("SQL for these changes", "These statements run in one transaction when you save.", "Close", null, string.Join("\n", Dirty.Select(r => _editor!.BuildCommand(r.Edit!)?.Preview).OfType<string>())); }
        catch (InvalidOperationException ex) { Msg.Info(ex.Message); }
    }

    // ---- navigation

    async void Refresh_Click(object s, RoutedEventArgs e)
    {
        if (!await SettleAsync()) return;
        try
        {
            await Connection!.RefreshAsync(Database);
            if (Connection.Cached(Database)?.Find(_table.Name) is not { } t) { ShowNote("The table does not exist any more."); return; }
            _table = t; _editor = null; Ddl.Text = "";
            ShowColumns();
        }
        catch (Exception ex) { Msg.Error(ex, "Could not refresh"); return; }
        await LoadAsync(true);
    }
    async void Previous_Click(object s, RoutedEventArgs e) { if (await SettleAsync()) { _offset = Math.Max(0, _offset - PageSize); await LoadAsync(false); } }
    async void Next_Click(object s, RoutedEventArgs e) { if (await SettleAsync()) { _offset += PageSize; await LoadAsync(false); } }
    async void Where_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var text = Where.Text.Trim();
        // Only one condition: a semicolon outside quotes would start another statement
        if (Core.Sql.SqlLexer.Tokenize(text, Kind).Any(t => t.IsSymbol(';'))) { Msg.Info("Write only a condition here, without a semicolon."); return; }
        if (!await SettleAsync()) return;
        _where = text; _offset = 0;
        await LoadAsync(false);
    }

    public override bool CanRun(ICommand c) => c == Cmd.SaveData || c == Cmd.Save ? IsDirty : c == Cmd.Export && Grid.ResultColumns.Count > 0;
    public override async void RunCommand(ICommand c)
    {
        if (c == Cmd.SaveData || c == Cmd.Save) await SaveAsync(true);
        else if (c == Cmd.Export) { Commit(); Grid.Export(); }
    }
    public override Task<bool> CanCloseAsync() => SettleAsync();
    public override async Task CloseAsync() { Workspace.Disconnected -= OnDisconnected; if (_session != null) await _session.DisposeAsync(); }
}
