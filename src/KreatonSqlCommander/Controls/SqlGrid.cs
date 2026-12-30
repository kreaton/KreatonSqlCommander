using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Export;
using KreatonSqlCommander.Views;

namespace KreatonSqlCommander.Controls;

/// <summary>A row in a grid. Wraps the raw values so 10,000 rows stay light.</summary>
public sealed class GridRow(object?[] values, EditRow? edit = null) : INotifyPropertyChanged
{
    public EditRow? Edit => edit;
    public object?[] Values => values;
    public object? this[int i] => values[i];
    public RowState State => edit?.State ?? RowState.Unchanged;
    public Marks Mark => new(edit);
    public Texts Shown => new(this);
    public event PropertyChangedEventHandler? PropertyChanged;
    public void Set(int column, object? value) { edit!.Set(column, value); Refresh(); }
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    /// <summary>In a new row, cells that are not filled in get the default value of the column.</summary>
    public static readonly object Default = new();
    public readonly struct Texts(GridRow row) { public object? this[int i] => row.Edit is { IsNew: true } e && !e.Touched[i] ? Default : row.Values[i]; }
    public readonly struct Marks(EditRow? row) { public bool this[int i] => row is { State: RowState.Modified } && row.Touched[i]; }
}

/// <summary>Shows a value on one line. Long texts are cut; the full value opens in the value window.</summary>
sealed class CellText(string type) : IValueConverter
{
    public object Convert(object? value, Type t, object p, CultureInfo c)
    {
        if (value is null) return "NULL";
        if (value == GridRow.Default) return "(default)";
        if (value is byte[] b) return $"BLOB, {b.Length:N0} bytes";
        var s = SqlText.Format(value, type)!;
        if (s.Length > 300) s = s[..300] + "…";
        return s.Replace("\r\n", " ⏎ ").Replace('\n', '⏎').Replace('\t', ' ');
    }
    public object ConvertBack(object? value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

sealed class ValueColumn : DataGridTextColumn
{
    public int Index { get; init; }
    public string TypeName { get; init; } = "";

    // The column has no Binding of its own: WPF makes a column with a one-way binding read-only.
    protected override FrameworkElement GenerateElement(DataGridCell cell, object item)
    {
        var text = new TextBlock { Style = ElementStyle };
        text.SetBinding(TextBlock.TextProperty, new Binding($"Shown[{Index}]") { Mode = BindingMode.OneWay, Converter = new CellText(TypeName) });
        return text;
    }

    protected override FrameworkElement GenerateEditingElement(DataGridCell cell, object item)
    {
        var box = new TextBox { Text = SqlText.Format(((GridRow)item)[Index], TypeName) ?? "", MinHeight = 0, BorderThickness = default, Padding = new Thickness(4, 0, 0, 0) };
        box.Loaded += (_, _) => { if (!box.IsKeyboardFocused) box.Focus(); };
        return box;
    }

    protected override object? PrepareCellForEdit(FrameworkElement element, RoutedEventArgs args)
    {
        var box = (TextBox)element;
        box.Focus();
        if (args is TextCompositionEventArgs t && t.Text.Length > 0 && !char.IsControl(t.Text[0])) { box.Text = t.Text; box.CaretIndex = box.Text.Length; }
        else box.SelectAll();
        return box.Text;
    }

    protected override bool CommitCellEdit(FrameworkElement element)
    {
        if (element.DataContext is not GridRow row) return true;
        var text = ((TextBox)element).Text;
        // Leaving a NULL cell without typing keeps it NULL
        if (text != (SqlText.Format(row[Index], TypeName) ?? "")) row.Set(Index, text);
        return true;
    }
    protected override void CancelCellEdit(FrameworkElement element, object uneditedValue) { }
}

/// <summary>Result grid. Shared by query results and the data editor.</summary>
public sealed class SqlGrid : DataGrid
{
    public ObservableCollection<GridRow> Rows { get; private set; } = [];
    public IReadOnlyList<ResultColumn> ResultColumns { get; private set; } = [];
    public string? TableName { get; set; }
    public DbKind Kind { get; set; }
    public bool Truncated { get; set; }
    /// <summary>Set when sorting has to run in the database.</summary>
    public Action<string, bool>? ServerSort { get; set; }
    public event Action? SelectionInfoChanged;

    public SqlGrid()
    {
        SetResourceReference(StyleProperty, typeof(DataGrid));
        IsReadOnly = true;
        SelectionUnit = DataGridSelectionUnit.CellOrRowHeader;
        SelectionMode = DataGridSelectionMode.Extended;
        HeadersVisibility = DataGridHeadersVisibility.All;
        ClipboardCopyMode = DataGridClipboardCopyMode.None;
        VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
        LoadingRow += (_, e) => e.Row.Header = (e.Row.GetIndex() + 1 + RowOffset).ToString();
        SelectedCellsChanged += (_, _) => SelectionInfoChanged?.Invoke();
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, _) => Copy(ExportFormat.Tsv, false), (_, e) => e.CanExecute = SelectedCells.Count > 0));
        MouseDoubleClick += (_, e) => { if (IsReadOnly && CurrentCell.Column is ValueColumn) { ShowValue(); e.Handled = true; } };
        ContextMenu = new ContextMenu();
        ContextMenuOpening += (_, _) => BuildMenu();
    }

    public int RowOffset { get; set; }
    /// <summary>Extra menu entries, placed at the top.</summary>
    public Action<ItemCollection>? ExtendMenu { get; set; }

    public void Load(IReadOnlyList<ResultColumn> columns, IEnumerable<GridRow> rows, IReadOnlyList<string>? headerHints = null)
    {
        ResultColumns = columns;
        Columns.Clear();
        for (int i = 0; i < columns.Count; i++)
        {
            var col = columns[i];
            var cell = new Style(typeof(DataGridCell), (Style)Application.Current.FindResource(typeof(DataGridCell)));
            var marked = new DataTrigger { Binding = new Binding($"Mark[{i}]"), Value = true };
            marked.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("Mark.Changed")));
            cell.Triggers.Add(marked);
            var text = new Style(typeof(TextBlock));
            text.Setters.Add(new Setter(TextBlock.PaddingProperty, new Thickness(6, 0, 6, 0)));
            text.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            if (IsNumeric(col.TypeName)) text.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            var empty = new DataTrigger { Binding = new Binding($"[{i}]"), Value = null };
            empty.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("Fg.Disabled")));
            empty.Setters.Add(new Setter(TextBlock.FontStyleProperty, FontStyles.Italic));
            text.Triggers.Add(empty);
            // The width is guessed from the first rows, because measuring every row would be slow
            Columns.Add(new ValueColumn
            {
                Index = i, TypeName = col.TypeName, CellStyle = cell, ElementStyle = text, SortMemberPath = i.ToString(),
                Header = new TextBlock { Text = col.Name, ToolTip = headerHints?[i] ?? $"{col.Name}\n{col.TypeName}", TextTrimming = TextTrimming.CharacterEllipsis },
            });
        }
        SetRows(rows);
        for (int i = 0; i < columns.Count; i++)
        {
            int longest = Rows.Take(60).Select(r => r[i] is byte[] ? 14 : Math.Min((SqlText.Format(r[i], columns[i].TypeName) ?? "NULL").Length, 60)).Append(columns[i].Name.Length + 2).Max();
            Columns[i].Width = Math.Clamp(longest * 7.4 + 22, 60, 380);
        }
    }

    public void SetRows(IEnumerable<GridRow> rows)
    {
        Rows = new ObservableCollection<GridRow>(rows);
        ItemsSource = Rows;
    }

    static bool IsNumeric(string t)
    {
        t = t.ToUpperInvariant();
        return t.Contains("INT") || t.StartsWith("DEC") || t.StartsWith("NUM") || t is "REAL" or "DOUBLE" or "FLOAT" || t.StartsWith("BIT") || t.StartsWith("YEAR");
    }

    protected override void OnSorting(DataGridSortingEventArgs e)
    {
        e.Handled = true;
        var col = (ValueColumn)e.Column;
        var next = col.SortDirection == ListSortDirection.Ascending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        foreach (var c in Columns) c.SortDirection = null;
        col.SortDirection = next;
        if (ServerSort != null) { ServerSort(ResultColumns[col.Index].Name, next == ListSortDirection.Descending); return; }
        ((ListCollectionView)CollectionViewSource.GetDefaultView(Rows)).CustomSort = new ValueSort(col.Index, next == ListSortDirection.Descending);
    }

    sealed class ValueSort(int i, bool descending) : IComparer
    {
        public int Compare(object? x, object? y)
        {
            int c = Values(((GridRow)x!)[i], ((GridRow)y!)[i]);
            return descending ? -c : c;
        }
        // NULL, then numbers, then the rest: the same order as SQLite uses
        static int Values(object? a, object? b)
        {
            if (a is null || b is null) return (a is null ? 0 : 1) - (b is null ? 0 : 1);
            bool na = IsNum(a), nb = IsNum(b);
            if (na && nb) return a.GetType() == b.GetType() ? ((IComparable)a).CompareTo(b) : Convert.ToDouble(a, CultureInfo.InvariantCulture).CompareTo(Convert.ToDouble(b, CultureInfo.InvariantCulture));
            if (na != nb) return na ? -1 : 1;
            if (a is DateTime d1 && b is DateTime d2) return d1.CompareTo(d2);
            if (a is TimeSpan t1 && b is TimeSpan t2) return t1.CompareTo(t2);
            return string.Compare(SqlText.Format(a), SqlText.Format(b), StringComparison.CurrentCultureIgnoreCase);
        }
        static bool IsNum(object v) => v is sbyte or byte or short or ushort or int or uint or long or ulong or decimal or double or float;
    }

    // ---- selection and export

    /// <summary>The rows and columns the selection covers, in the order they are shown.</summary>
    public ExportData Selection()
    {
        var cells = SelectedCells;
        var cols = cells.Select(c => c.Column).Distinct().OrderBy(c => c.DisplayIndex).Cast<ValueColumn>().Select(c => c.Index).ToList();
        var picked = cells.Select(c => c.Item).OfType<GridRow>().ToHashSet();
        return Pick(cols, Items.OfType<GridRow>().Where(picked.Contains));
    }

    public ExportData All() => Pick(Columns.OrderBy(c => c.DisplayIndex).Cast<ValueColumn>().Select(c => c.Index).ToList(), Items.OfType<GridRow>());

    ExportData Pick(List<int> cols, IEnumerable<GridRow> rows) =>
        new(cols.Select(i => ResultColumns[i]).ToList(), rows.Where(r => r.State != RowState.Deleted).Select(r => cols.Select(i => r[i]).ToArray()).ToList());

    public void Copy(ExportFormat format, bool header)
    {
        var text = DataExporter.ToText(Selection(), new ExportOptions { Format = format, Header = header, Dialect = Kind, TableName = TableName ?? "table_name" });
        // One cell is copied as it is, without quotes
        if (format == ExportFormat.Tsv && !header && SelectedCells.Count == 1 && SelectedCells[0].Item is GridRow r)
            text = SqlText.Format(r[((ValueColumn)SelectedCells[0].Column).Index], ((ValueColumn)SelectedCells[0].Column).TypeName) ?? "";
        ClipboardText.Set(text);
    }

    public void Export() => new ExportDialog(this).ShowDialog();

    public (GridRow Row, int Column)? Current => CurrentCell is { Column: ValueColumn c, Item: GridRow r } ? (r, c.Index) : null;

    public void ShowValue()
    {
        if (Current is not { } cell) return;
        var col = ResultColumns[cell.Column];
        var edited = ValueDialog.Show(col, cell.Row[cell.Column], !IsReadOnly && cell.Row[cell.Column] is not byte[]);
        if (edited != null) cell.Row.Set(cell.Column, edited);
    }

    void BuildMenu()
    {
        ContextMenu.Items.Clear();
        ExtendMenu?.Invoke(ContextMenu.Items);
        MenuItem Add(string text, string? icon, Action run, string gesture = "")
        {
            var m = new MenuItem { Header = text, Icon = icon is null ? null : new Icon(icon), InputGestureText = gesture };
            m.Click += (_, _) => run();
            return m;
        }
        bool any = SelectedCells.Count > 0;
        ContextMenu.Items.Add(Add("Copy", "copy", () => Copy(ExportFormat.Tsv, false), "Ctrl+C"));
        ContextMenu.Items.Add(Add("Copy with headings", null, () => Copy(ExportFormat.Tsv, true)));
        var special = new MenuItem { Header = "Copy as" };
        foreach (var (name, f) in new[] { ("CSV", ExportFormat.Csv), ("JSON", ExportFormat.Json), ("SQL INSERT", ExportFormat.SqlInsert), ("Markdown", ExportFormat.Markdown), ("HTML", ExportFormat.Html) })
            special.Items.Add(Add(name, null, () => Copy(f, true)));
        ContextMenu.Items.Add(special);
        foreach (var m in ContextMenu.Items.OfType<MenuItem>().TakeLast(3)) m.IsEnabled = any;
        ContextMenu.Items.Add(new Separator());
        ContextMenu.Items.Add(Add("View value…", "view", ShowValue, "F4"));
        ContextMenu.Items.Add(Add("Select all", null, SelectAllCells, "Ctrl+A"));
        ContextMenu.Items.Add(Add("Export…", "export", Export, "Ctrl+E"));
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F4) { ShowValue(); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }
}

public static class ClipboardText
{
    public static void Set(string text)
    {
        // Another program may hold the clipboard for a moment
        try { Clipboard.SetDataObject(text, true); }
        catch (System.Runtime.InteropServices.COMException) { Msg.Info("The clipboard is in use by another program. Try again."); }
    }
}
