using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Builder;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Sql;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class BuilderView : DocumentView
{
    /// <summary>A table on the board, with the check box of each column.</summary>
    sealed record Card(BuilderTable Table, Border Box, ScrollViewer Scroll, Dictionary<string, (CheckBox Check, FrameworkElement Row)> Rows);

    readonly DatabaseSchema _schema;
    readonly QueryModel _model;
    readonly List<Card> _cards = [];
    readonly ObservableCollection<BuilderField> _fields = [];
    bool _updating, _ready;
    Point _dragStart;

    public string[] Aggregates { get; } = ["", "COUNT", "COUNT DISTINCT", "SUM", "AVG", "MIN", "MAX"];
    public string[] Sorts { get; } = ["", "ASC", "DESC"];

    public BuilderView(LiveConnection conn, string db, DatabaseSchema schema, TableInfo? first)
    {
        Connection = conn; Database = db; _schema = schema; LastKind = conn.Profile.Kind;
        _model = new QueryModel(Kind);
        InitializeComponent();
        Title = "Query builder";
        IconKind = "builder";
        Sql.Kind = Kind;
        Fields.DataContext = this;
        Fields.ItemsSource = _fields;
        _ready = true;
        Filter_Changed(this, null!);
        Board.LayoutUpdated += (_, _) => PlaceLines();
        if (first != null) AddTable(first);
    }

    void Filter_Changed(object s, TextChangedEventArgs e)
    {
        TableList.Items.Clear();
        foreach (var t in _schema.Tables.Where(t => t.Name.Contains(Filter.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(new Icon(t.IsView ? "view" : "table", t.IsView ? "Icon.View" : "Icon.Table") { Width = 14, Height = 14, Margin = new Thickness(0, 0, 7, 0) });
            p.Children.Add(new TextBlock { Text = t.Name });
            TableList.Items.Add(new ListBoxItem { Content = p, Tag = t });
        }
    }
    void Add_Click(object s, RoutedEventArgs e) { if (TableList.SelectedItem is ListBoxItem { Tag: TableInfo t }) AddTable(t); }
    void TableList_DoubleClick(object s, MouseButtonEventArgs e) => Add_Click(s, e);
    void TableList_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter) Add_Click(s, e); }

    // ---- the board

    void AddTable(TableInfo info)
    {
        var table = _model.AddTable(info, _schema);
        Hint.Visibility = Visibility.Collapsed;

        var head = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Height = 30 };
        head.SetResourceReference(DockPanel.BackgroundProperty, "Bg.Hover");
        var close = new Button { Content = new Icon("close") { Width = 10, Height = 10 }, MinHeight = 20, MinWidth = 20, Margin = new Thickness(4, 0, 4, 0), Cursor = Cursors.Arrow, ToolTip = "Remove table" };
        close.SetResourceReference(StyleProperty, "Tool");
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = $"{info.Name}  ({table.Alias})", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });

        var list = new StackPanel();
        var rows = new Dictionary<string, (CheckBox, FrameworkElement)>();
        foreach (var name in info.Columns.Select(c => c.Name).Prepend("*"))
        {
            var col = info.Columns.FirstOrDefault(c => c.Name == name);
            var row = new DockPanel { Height = 24, Background = Brushes.Transparent, AllowDrop = name != "*", Tag = (table, name) };
            var check = new CheckBox { Margin = new Thickness(8, 0, 0, 0) };
            check.Click += (_, _) => Toggle(table, name, check.IsChecked == true);
            row.Children.Add(check);
            if (col is { IsPrimaryKey: true }) { var k = new Icon("key", "Icon.Key") { Width = 12, Height = 12, Margin = new Thickness(4, 0, 0, 0) }; row.Children.Add(k); }
            var label = new TextBlock { Text = name == "*" ? "All columns" : name, Margin = new Thickness(5, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = col?.Type };
            row.Children.Add(label);
            if (name != "*")
            {
                row.PreviewMouseLeftButtonDown += (_, e) => _dragStart = e.GetPosition(this);
                row.MouseMove += (_, e) =>
                {
                    if (e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(this) - _dragStart).Length > 5) DragDrop.DoDragDrop(row, new DataObject("kreaton-column", row.Tag), DragDropEffects.Link);
                };
                row.DragEnter += (_, _) => row.SetResourceReference(Panel.BackgroundProperty, "Bg.Selected");
                row.DragLeave += (_, _) => row.Background = Brushes.Transparent;
                row.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent("kreaton-column") ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
                row.Drop += (_, e) =>
                {
                    row.Background = Brushes.Transparent;
                    e.Handled = true;
                    if (e.Data.GetData("kreaton-column") is not ValueTuple<BuilderTable, string> from || from.Item1 == table) return;
                    if (_model.Joins.Any(j => (j.Left == from.Item1 && j.LeftColumn == from.Item2 && j.Right == table && j.RightColumn == name) || (j.Right == from.Item1 && j.RightColumn == from.Item2 && j.Left == table && j.LeftColumn == name))) return;
                    _model.Joins.Add(new BuilderJoin { Left = from.Item1, LeftColumn = from.Item2, Right = table, RightColumn = name });
                    DrawLines();
                };
            }
            rows[name] = (check, row);
            list.Children.Add(row);
        }
        var scroll = new ScrollViewer { Content = list, MaxHeight = 222, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new StackPanel();
        panel.Children.Add(head);
        panel.Children.Add(scroll);
        var box = new Border { Child = panel, Width = 200, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5) };
        box.SetResourceReference(Border.BackgroundProperty, "Bg.Panel");
        box.SetResourceReference(Border.BorderBrushProperty, "Border.Strong");

        // Next free place, left to right
        int i = _cards.Count;
        while (_cards.Any(c => Math.Abs(Canvas.GetLeft(c.Box) - (24 + i % 5 * 270)) < 60 && Math.Abs(Canvas.GetTop(c.Box) - (20 + i / 5 * 280)) < 60)) i++;
        Canvas.SetLeft(box, 24 + i % 5 * 270);
        Canvas.SetTop(box, 20 + i / 5 * 280);
        Panel.SetZIndex(box, 10);

        Point grab = default;
        head.MouseLeftButtonDown += (_, e) => { grab = e.GetPosition(box); head.CaptureMouse(); foreach (var c in _cards) Panel.SetZIndex(c.Box, c.Box == box ? 11 : 10); e.Handled = true; };
        head.MouseMove += (_, e) =>
        {
            if (!head.IsMouseCaptured) return;
            var p = e.GetPosition(Board);
            Canvas.SetLeft(box, Math.Clamp(p.X - grab.X, 0, Board.Width - 200));
            Canvas.SetTop(box, Math.Clamp(p.Y - grab.Y, 0, Board.Height - 60));
        };
        head.MouseLeftButtonUp += (_, _) => head.ReleaseMouseCapture();

        var card = new Card(table, box, scroll, rows);
        close.Click += (_, _) =>
        {
            _model.RemoveTable(table);
            foreach (var f in _fields.Where(f => f.Table == table).ToList()) _fields.Remove(f);
            _cards.Remove(card);
            Board.Children.Remove(box);
            DrawLines();
            Hint.Visibility = _cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        _cards.Add(card);
        Board.Children.Add(box);
        DrawLines();
    }

    readonly List<(BuilderJoin Join, Path Line, Path Hit)> _lines = [];

    void DrawLines()
    {
        foreach (var (_, line, hit) in _lines) { Board.Children.Remove(line); Board.Children.Remove(hit); }
        _lines.Clear();
        foreach (var j in _model.Joins)
        {
            var line = new Path { StrokeThickness = 2, IsHitTestVisible = false };
            line.SetResourceReference(Shape.StrokeProperty, "Accent");
            if (j.Type != JoinType.Inner) line.StrokeDashArray = [4, 2];
            // A wide invisible line makes it easy to hit
            var hit = new Path { StrokeThickness = 14, Stroke = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = $"{TypeName(j)}\n{j.Left.Alias}.{j.LeftColumn} = {j.Right.Alias}.{j.RightColumn}\nClick to change" };
            hit.MouseLeftButtonUp += (_, e) => { JoinMenu(j, hit); e.Handled = true; };
            hit.MouseRightButtonUp += (_, e) => { JoinMenu(j, hit); e.Handled = true; };
            Panel.SetZIndex(line, 1); Panel.SetZIndex(hit, 2);
            Board.Children.Add(line);
            Board.Children.Add(hit);
            _lines.Add((j, line, hit));
        }
        PlaceLines();
        Refresh();
    }

    static string TypeName(BuilderJoin j) => j.Type switch
    {
        JoinType.Left => $"All rows from {j.Left.Table.Name}", JoinType.Right => $"All rows from {j.Right.Table.Name}", JoinType.Full => "All rows from both", _ => "Only rows that match",
    };

    void JoinMenu(BuilderJoin j, UIElement target)
    {
        var menu = new ContextMenu { PlacementTarget = target };
        foreach (var t in Enum.GetValues<JoinType>())
        {
            if (t == JoinType.Full && Kind == DbKind.MariaDb) continue; // MariaDB has no FULL JOIN
            var m = new MenuItem { Header = new TextBlock { Text = TypeName(new BuilderJoin { Left = j.Left, LeftColumn = "", Right = j.Right, RightColumn = "", Type = t }) }, IsChecked = j.Type == t, InputGestureText = t.ToString().ToUpperInvariant() };
            m.Click += (_, _) => { foreach (var same in _model.Joins.Where(x => x.Left == j.Left && x.Right == j.Right)) same.Type = t; DrawLines(); };
            menu.Items.Add(m);
        }
        menu.Items.Add(new Separator());
        var remove = new MenuItem { Header = "Remove join", Icon = new Icon("trash") };
        remove.Click += (_, _) => { _model.Joins.Remove(j); DrawLines(); };
        menu.Items.Add(remove);
        menu.IsOpen = true;
    }

    void PlaceLines()
    {
        foreach (var (j, line, hit) in _lines)
        {
            if (Anchor(j.Left, j.LeftColumn) is not { } a || Anchor(j.Right, j.RightColumn) is not { } b) continue;
            bool leftFirst = a.X <= b.X;
            var p = new Point(a.X + (leftFirst ? 200 : 0), a.Y);
            var q = new Point(b.X + (leftFirst ? 0 : 200), b.Y);
            double bend = Math.Max(24, Math.Abs(q.X - p.X) / 2) * (leftFirst ? 1 : -1);
            var g = new PathGeometry([new PathFigure(p, [new BezierSegment(new Point(p.X + bend, p.Y), new Point(q.X - bend, q.Y), q, true)], false)]);
            // Setting new data starts a new layout pass, so only do it when something moved
            if (line.Tag is ValueTuple<Point, Point> old && old == (p, q)) continue;
            line.Tag = (p, q);
            line.Data = hit.Data = g;
        }

        Point? Anchor(BuilderTable t, string column)
        {
            var card = _cards.FirstOrDefault(c => c.Table == t);
            if (card is null || !card.Box.IsArrangeValid || !card.Rows.TryGetValue(column, out var r) || !r.Row.IsDescendantOf(card.Box)) return null;
            double y = r.Row.TranslatePoint(new Point(0, 12), card.Box).Y;
            return new Point(Canvas.GetLeft(card.Box), Canvas.GetTop(card.Box) + Math.Clamp(y, 15, Math.Max(15, card.Box.ActualHeight - 6)));
        }
    }

    // ---- fields and SQL

    void Toggle(BuilderTable t, string column, bool on)
    {
        if (on) _fields.Add(new BuilderField { Table = t, Column = column });
        else foreach (var f in _fields.Where(f => f.Table == t && f.Column == column).ToList()) _fields.Remove(f);
        Refresh();
    }

    void Field_Click(object s, RoutedEventArgs e)
    {
        var b = (Button)s;
        var f = (BuilderField)b.DataContext;
        int i = _fields.IndexOf(f);
        switch ((string)b.Tag)
        {
            case "up" when i > 0: _fields.Move(i, i - 1); break;
            case "down" when i < _fields.Count - 1: _fields.Move(i, i + 1); break;
            case "remove":
                _fields.Remove(f);
                if (!_fields.Any(x => x.Table == f.Table && x.Column == f.Column) && _cards.FirstOrDefault(c => c.Table == f.Table) is { } card) card.Rows[f.Column].Check.IsChecked = false;
                break;
        }
        Refresh();
    }

    void Field_Edited(object s, RoutedEventArgs e) => Dispatcher.BeginInvoke(Refresh); // after the binding has written the value
    void Option_Changed(object s, RoutedEventArgs e) => Refresh();

    void Refresh()
    {
        if (!_ready || _updating) return;
        _updating = true;
        _model.Fields.Clear();
        _model.Fields.AddRange(_fields);
        _model.Distinct = DistinctBox.IsChecked == true;
        _model.Limit = int.TryParse(LimitBox.Text, out int n) && n > 0 ? n : null;
        var sql = _model.ToSql();
        if (Sql.Text != sql) Sql.Text = sql;
        _updating = false;
        CommandManager.InvalidateRequerySuggested();
    }

    void Open(bool run) { if (Sql.Text.Length > 0) MainWindow.Current.NewQuery(Sql.Text, Connection, Database, run, "Built query"); }
    void Open_Click(object s, RoutedEventArgs e) => Open(false);
    void Run_Click(object s, RoutedEventArgs e) => Open(true);
    public override bool CanRun(ICommand c) => c == Cmd.Run && _cards.Count > 0;
    public override void RunCommand(ICommand c) { if (c == Cmd.Run) Open(true); }
}
