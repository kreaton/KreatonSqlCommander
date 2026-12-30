using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class HistoryPanel : UserControl
{
    public HistoryPanel()
    {
        InitializeComponent();
        List.ItemsSource = Workspace.History;
        CollectionViewSource.GetDefaultView(Workspace.History).Filter = o => Filter.Text.Length == 0 || ((HistoryEntry)o).Sql.Contains(Filter.Text, StringComparison.OrdinalIgnoreCase);
    }
    void Filter_Changed(object s, TextChangedEventArgs e) => CollectionViewSource.GetDefaultView(Workspace.History).Refresh();
    void List_DoubleClick(object s, MouseButtonEventArgs e)
    {
        if (List.SelectedItem is not HistoryEntry h) return;
        var profile = Workspace.Profiles.FirstOrDefault(p => p.Name == h.Connection);
        MainWindow.Current.NewQuery(h.Sql, profile is null ? null : Workspace.Find(profile), title: "From history");
    }
    void Clear_Click(object s, RoutedEventArgs e) { if (Workspace.History.Count > 0 && Msg.Confirm("Clear history", "Delete the list of earlier queries?", "Clear")) Workspace.ClearHistory(); }
}
