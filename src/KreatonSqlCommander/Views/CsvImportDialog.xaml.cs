using System.Text;
using System.Windows;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Csv;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class CsvImportDialog : DialogWindow
{
    static readonly (string Label, char Value)[] Delimiters = [("Comma  ,", ','), ("Semicolon  ;", ';'), ("Tab", '\t'), ("Pipe  |", '|')];
    static readonly (string Label, Func<Encoding> Make)[] Encodings = [("UTF-8", () => new UTF8Encoding(false)), ("Windows-1252", () => Encoding.GetEncoding(1252)), ("UTF-16", () => Encoding.Unicode), ("ISO 8859-1", () => Encoding.Latin1)];

    readonly LiveConnection _conn;
    readonly string _database, _path;
    CsvAnalysis? _analysis;
    CancellationTokenSource? _work;
    bool _ready, _importing;

    public CsvType[] Types { get; } = Enum.GetValues<CsvType>();
    public string[] DateFormats { get; } = ["yyyy-MM-dd", "d-M-yyyy", "d/M/yyyy", "d.M.yyyy", "M/d/yyyy", "yyyyMMdd", "yyyy-MM-dd H:mm:ss", "d-M-yyyy H:mm", "d/M/yyyy H:mm", "M/d/yyyy H:mm"];

    public CsvImportDialog(LiveConnection conn, string database, string path)
    {
        _conn = conn; _database = database; _path = path;
        InitializeComponent();
        ColumnList.DataContext = this;
        Title = $"Import {Path.GetFileName(path)} to {conn.Profile.Name}{(conn.Profile.Kind == DbKind.MariaDb ? $", {database}" : "")}";
        TableBox.Text = CsvImporter.CleanName(Path.GetFileNameWithoutExtension(path), "imported");
        DelimiterBox.ItemsSource = Delimiters.Select(d => d.Label).ToList();
        EncodingBox.ItemsSource = Encodings.Select(d => d.Label).ToList();
        DecimalBox.ItemsSource = new[] { "Point  1,234.56", "Comma  1.234,56" };
        Loaded += async (_, _) =>
        {
            try
            {
                var o = await Task.Run(() => CsvImporter.DetectOptions(path));
                DelimiterBox.SelectedIndex = Math.Max(0, Array.FindIndex(Delimiters, d => d.Value == o.Delimiter));
                EncodingBox.SelectedIndex = o.Encoding.CodePage switch { 1252 => 1, 1200 or 1201 => 2, _ => 0 };
                DecimalBox.SelectedIndex = o.DecimalComma ? 1 : 0;
                HeaderBox.IsChecked = o.HasHeader;
                EmptyBox.IsChecked = true;
                _ready = true;
                await AnalyzeAsync();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Msg.Error(e, "Could not read the file"); Close(); }
        };
        Closing += (_, e) => { if (_importing) { e.Cancel = true; _work?.Cancel(); } else _work?.Cancel(); };
    }

    async void Option_Changed(object s, RoutedEventArgs e) { if (_ready) await AnalyzeAsync(); }

    async Task AnalyzeAsync()
    {
        _work?.Cancel();
        var cts = _work = new CancellationTokenSource();
        var o = new CsvOptions { Delimiter = Delimiters[DelimiterBox.SelectedIndex].Value, Encoding = Encodings[EncodingBox.SelectedIndex].Make(), DecimalComma = DecimalBox.SelectedIndex == 1, HasHeader = HeaderBox.IsChecked == true, EmptyAsNull = EmptyBox.IsChecked == true };
        Busy.Visibility = Visibility.Visible;
        ImportButton.IsEnabled = false;
        Show("Reading the file…");
        try
        {
            var a = await Task.Run(() => CsvImporter.Analyze(_path, o, cts.Token), cts.Token);
            _analysis = a;
            ColumnList.ItemsSource = a.Columns;
            IdBox.IsChecked = !a.Columns.Any(c => c.Name.Equals("id", StringComparison.OrdinalIgnoreCase));
            IdBox.IsEnabled = IdBox.IsChecked == true;
            Preview.Load(a.Columns.Select(c => new ResultColumn(c.SourceName, "")).ToList(), a.Preview.Select(r => new GridRow(a.Columns.Select((_, i) => i < r.Length ? (object?)r[i] : null).ToArray())));
            Show(a.RowCount == 0 ? "The file has no rows." : $"{Words.Rows(a.RowCount)}, {a.Columns.Count} columns." + (a.RaggedRows > 0 ? $" {a.RaggedRows:N0} rows have another number of columns. Missing values become NULL." : ""), a.RaggedRows > 0 ? "Warn" : "Fg.Muted");
            ImportButton.IsEnabled = a.Columns.Count > 0;
            Busy.Visibility = Visibility.Hidden;
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Busy.Visibility = Visibility.Hidden; Show(e.Message, "Danger"); }
    }

    void Show(string text, string brush = "Fg.Muted") { Info.Text = text; Info.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush); }

    async void Import_Click(object s, RoutedEventArgs e)
    {
        if (_analysis is not { } a) return;
        var table = TableBox.Text.Trim();
        var used = a.Columns.Where(c => c.Include).ToList();
        foreach (var c in used) c.Name = c.Name.Trim();
        var id = IdBox.IsChecked == true ? "id" : null;
        if (table.Length == 0) { Show("Give the new table a name.", "Danger"); return; }
        if (used.Any(c => c.Name.Length == 0)) { Show("Every column needs a name.", "Danger"); return; }
        if (used.Select(c => c.Name).Concat(id is null ? [] : [id]).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) { Show($"The name {twice.Key} is used twice.", "Danger"); return; }

        _importing = true;
        var cts = _work = new CancellationTokenSource();
        ImportButton.IsEnabled = ColumnList.IsEnabled = false;
        Busy.Visibility = Visibility.Visible;
        try
        {
            if ((await _conn.SchemaAsync(_database)).Find(table) != null) { Show($"There is already a table called {table}.", "Danger"); return; }
            var progress = new Progress<long>(n => { if (_importing) Show($"{n:N0} of {a.RowCount:N0} rows"); });
            long count;
            await using (var session = await _conn.OpenSessionAsync(_database, cts.Token))
                count = await CsvImporter.ImportAsync(session, _path, a, table, id, progress, cts.Token);
            _importing = false;
            await _conn.RefreshAsync(_database);
            Close();
            if (_conn.Cached(_database)?.Find(table) is { } t) MainWindow.Current.OpenTable(_conn, _database, t);
        }
        catch (OperationCanceledException) { Show("Stopped. The new table was removed.", "Warn"); }
        catch (Exception ex) { Show(DbSession.Describe(ex), "Danger"); }
        finally { _importing = false; ImportButton.IsEnabled = ColumnList.IsEnabled = true; Busy.Visibility = Visibility.Hidden; }
    }

    void Cancel_Click(object s, RoutedEventArgs e) { if (_importing) _work?.Cancel(); else Close(); }
}
