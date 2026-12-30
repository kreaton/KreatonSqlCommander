using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Export;
using Microsoft.Win32;

namespace KreatonSqlCommander.Views;

public partial class ExportDialog : DialogWindow
{
    static readonly (string Label, ExportFormat Format)[] Formats = [("CSV", ExportFormat.Csv), ("Excel (.xlsx)", ExportFormat.Xlsx), ("JSON", ExportFormat.Json), ("SQL INSERT", ExportFormat.SqlInsert), ("Tab-separated", ExportFormat.Tsv), ("Markdown table", ExportFormat.Markdown), ("HTML table", ExportFormat.Html), ("XML", ExportFormat.Xml)];
    static readonly (string Label, char Value)[] Delimiters = [("Comma  ,", ','), ("Semicolon  ;", ';'), ("Pipe  |", '|')];
    static int _lastFormat;
    readonly SqlGrid _grid;

    public ExportDialog(SqlGrid grid)
    {
        InitializeComponent();
        _grid = grid;
        var part = grid.Selection();
        SelectionBox.Content = part.Rows.Count == 0 ? "Selection (nothing selected)" : $"Selection ({Words.Rows(part.Rows.Count)}, {part.Columns.Count} {(part.Columns.Count == 1 ? "column" : "columns")})";
        AllBox.Content = $"All rows shown ({Words.Rows(grid.Rows.Count)})";
        SelectionBox.IsEnabled = part.Rows.Count > 0;
        (part.Rows.Count > 1 || part.Columns.Count > 1 ? SelectionBox : AllBox).IsChecked = true;
        Cut.Visibility = grid.Truncated ? Visibility.Visible : Visibility.Collapsed;
        DelimiterBox.ItemsSource = Delimiters.Select(d => d.Label).ToList();
        // Excel with a decimal comma expects semicolons between the fields
        bool comma = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator == ",";
        DelimiterBox.SelectedIndex = comma ? 1 : 0;
        CommaBox.IsChecked = comma;
        TableBox.Text = grid.TableName ?? "table_name";
        FormatBox.ItemsSource = Formats.Select(f => f.Label).ToList();
        FormatBox.SelectedIndex = _lastFormat;
    }

    ExportFormat Format => Formats[Math.Max(0, FormatBox.SelectedIndex)].Format;

    void Format_Changed(object s, SelectionChangedEventArgs e)
    {
        static Visibility On(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
        var f = Format;
        CsvPanel.Visibility = On(f == ExportFormat.Csv);
        CommaBox.Visibility = On(f is ExportFormat.Csv or ExportFormat.Tsv);
        HeaderBox.Visibility = On(f is ExportFormat.Csv or ExportFormat.Tsv or ExportFormat.Xlsx);
        NullPanel.Visibility = On(f is ExportFormat.Csv or ExportFormat.Tsv or ExportFormat.Markdown or ExportFormat.Html);
        TablePanel.Visibility = On(f == ExportFormat.SqlInsert);
        CopyButton.IsEnabled = f != ExportFormat.Xlsx;
    }

    ExportOptions Options()
    {
        _lastFormat = FormatBox.SelectedIndex;
        return new() { Format = Format, Delimiter = Delimiters[DelimiterBox.SelectedIndex].Value, DecimalComma = CommaBox.IsChecked == true, Header = HeaderBox.IsChecked == true, NullText = NullBox.Text, TableName = TableBox.Text.Trim(), Dialect = _grid.Kind };
    }
    ExportData Data => SelectionBox.IsChecked == true ? _grid.Selection() : _grid.All();

    void Copy_Click(object s, RoutedEventArgs e) { ClipboardText.Set(DataExporter.ToText(Data, Options())); Close(); }

    async void Save_Click(object s, RoutedEventArgs e)
    {
        var o = Options();
        var ext = DataExporter.Extension(o.Format);
        var d = new SaveFileDialog { FileName = $"{_grid.TableName ?? "result"}.{ext}", Filter = $"{Formats[FormatBox.SelectedIndex].Label}|*.{ext}|All files|*.*" };
        if (d.ShowDialog(this) != true) return;
        var data = Data;
        IsEnabled = false;
        try { await Task.Run(() => DataExporter.ToFile(d.FileName, data, o)); Close(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { Msg.Error(ex, "Could not export"); }
        finally { IsEnabled = true; }
    }
}
