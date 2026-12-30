using System.Windows;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Services;
using Microsoft.Win32;

namespace KreatonSqlCommander.Views;

public partial class ConnectionDialog : DialogWindow
{
    static readonly (string Label, string Value)[] Ssl = [("When available", "Preferred"), ("Required", "Required"), ("Required, check certificate", "VerifyCA"), ("Required, check certificate and name", "VerifyFull"), ("Off", "None")];
    readonly ConnectionProfile? _old;
    public ConnectionProfile Profile { get; private set; } = new();

    public ConnectionDialog(ConnectionProfile? old)
    {
        InitializeComponent();
        _old = old;
        Title = old is null ? "New connection" : "Edit connection";
        SslBox.ItemsSource = Ssl.Select(s => s.Label).ToList();
        var p = old ?? new ConnectionProfile();
        NameBox.Text = p.Name; FileBox.Text = p.FilePath; ReadOnlyBox.IsChecked = p.ReadOnly;
        HostBox.Text = p.Host; PortBox.Text = p.Port.ToString(); UserBox.Text = p.User; DatabaseBox.Text = p.Database;
        PasswordBox.Password = p.Password ?? Secret.Unprotect(p.ProtectedPassword) ?? "";
        SaveBox.IsChecked = p.SavePassword;
        SslBox.SelectedIndex = Math.Max(0, Array.FindIndex(Ssl, s => s.Value == p.SslMode));
        (p.Kind == DbKind.Sqlite ? SqliteKind : MariaKind).IsChecked = true;
        Loaded += (_, _) => NameBox.Focus();
    }

    void Kind_Changed(object s, RoutedEventArgs e)
    {
        if (MariaPanel is null) return;
        bool maria = MariaKind.IsChecked == true;
        MariaPanel.Visibility = maria ? Visibility.Visible : Visibility.Collapsed;
        SqlitePanel.Visibility = maria ? Visibility.Collapsed : Visibility.Visible;
        Result.Visibility = Visibility.Collapsed;
    }

    void Browse_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "SQLite database|*.db;*.sqlite;*.sqlite3;*.db3|All files|*.*" };
        if (d.ShowDialog(this) == true) FileBox.Text = d.FileName;
    }

    void Show(string text, bool good) { Result.Text = text; Result.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, good ? "Run" : "Danger"); Result.Visibility = Visibility.Visible; }

    ConnectionProfile? Read()
    {
        bool maria = MariaKind.IsChecked == true;
        var p = new ConnectionProfile { Id = _old?.Id ?? Guid.NewGuid(), Kind = maria ? DbKind.MariaDb : DbKind.Sqlite, Name = NameBox.Text.Trim() };
        if (!maria)
        {
            p.FilePath = FileBox.Text.Trim().Trim('"');
            p.ReadOnly = ReadOnlyBox.IsChecked == true;
            if (!File.Exists(p.FilePath)) { Show(p.FilePath.Length == 0 ? "Choose a database file." : "The file does not exist. Use File > New SQLite database to make one.", false); return null; }
            if (p.Name.Length == 0) p.Name = Path.GetFileNameWithoutExtension(p.FilePath);
            return p;
        }
        if (!uint.TryParse(PortBox.Text, out var port) || port is 0 or > 65535) { Show("The port must be a number from 1 to 65535.", false); return null; }
        if (HostBox.Text.Trim().Length == 0) { Show("Enter the name or address of the server.", false); return null; }
        p.Host = HostBox.Text.Trim(); p.Port = port; p.User = UserBox.Text.Trim(); p.Database = DatabaseBox.Text.Trim();
        p.SslMode = Ssl[SslBox.SelectedIndex].Value;
        p.SavePassword = SaveBox.IsChecked == true;
        p.Password = PasswordBox.Password;
        if (p.SavePassword) p.ProtectedPassword = Secret.Protect(p.Password);
        if (p.Name.Length == 0) p.Name = p.Host;
        return p;
    }

    async void Test_Click(object s, RoutedEventArgs e)
    {
        if (Read() is not { } p) return;
        TestButton.IsEnabled = false;
        try { await using var c = await DbSession.OpenAsync(p); var schema = await c.GetDatabasesAsync(); Show($"It works. {Core.Sql.SqlLanguage.For(p.Kind).DisplayName} {c.ServerVersion}", true); }
        catch (Exception ex) { Show(DbSession.Describe(ex), false); }
        finally { TestButton.IsEnabled = true; }
    }

    void Ok_Click(object s, RoutedEventArgs e) { if (Read() is { } p) { Profile = p; DialogResult = true; } }
}
