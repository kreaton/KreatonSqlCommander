using System.Windows;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Ai;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class SettingsDialog : DialogWindow
{
    bool _remove;

    public SettingsDialog(bool key = false)
    {
        InitializeComponent();
        var s = Workspace.Settings;
        ThemeBox.ItemsSource = new[] { "Dark", "Light" };
        ThemeBox.SelectedIndex = s.DarkTheme ? 0 : 1;
        FontBox.Text = s.EditorFontSize.ToString("0.#");
        RowsBox.Text = s.RowLimit.ToString();
        CompleteBox.IsChecked = s.AutoComplete; ConfirmBox.IsChecked = s.ConfirmDangerous; HistoryBox.IsChecked = s.KeepHistory;
        ModelBox.ItemsSource = ClaudeClient.Models;
        ModelBox.Text = s.ClaudeModel;
        ShowKey();
        if (key) Loaded += (_, _) => KeyBox.Focus();
    }

    void ShowKey()
    {
        bool has = Workspace.Settings.ProtectedApiKey != null && !_remove;
        RemoveKey.IsEnabled = has;
        KeyNote.Text = has ? "A key is stored, encrypted for this Windows user. Enter a new one to replace it." : "Make a key at platform.claude.com. It is stored encrypted for this Windows user.";
    }
    void RemoveKey_Click(object s, RoutedEventArgs e) { _remove = true; KeyBox.Clear(); ShowKey(); }

    void Ok_Click(object sender, RoutedEventArgs e)
    {
        void Fail(string t) { Problem.Text = t; Problem.Visibility = Visibility.Visible; }
        if (!double.TryParse(FontBox.Text, out var font) || font is < 8 or > 40) { Fail("The font size must be between 8 and 40."); return; }
        if (!int.TryParse(RowsBox.Text, out var rows) || rows < 1) { Fail("The number of rows must be a whole number above 0."); return; }
        var s = Workspace.Settings;
        s.DarkTheme = ThemeBox.SelectedIndex == 0;
        s.EditorFontSize = font; s.RowLimit = rows;
        s.AutoComplete = CompleteBox.IsChecked == true; s.ConfirmDangerous = ConfirmBox.IsChecked == true; s.KeepHistory = HistoryBox.IsChecked == true;
        if (KeyBox.Password.Trim().Length > 0) s.ProtectedApiKey = Secret.Protect(KeyBox.Password.Trim()); else if (_remove) s.ProtectedApiKey = null;
        s.ClaudeModel = ModelBox.Text.Trim() is { Length: > 0 } m ? m : ClaudeClient.DefaultModel;
        App.ApplyTheme();
        Workspace.SaveSettings();
        DialogResult = true;
    }
}
