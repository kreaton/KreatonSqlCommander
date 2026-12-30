using System.Windows;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Services;
using KreatonSqlCommander.Views;

namespace KreatonSqlCommander;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, a) =>
        {
            a.Handled = true;
            Msg.Show("Something went wrong", "The last action failed. Your work is still open.", "OK", null, a.Exception.ToString());
        };
        Workspace.Load();
        ApplyTheme();
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        // Database and SQL files can be opened from Windows Explorer or the command line
        foreach (var file in e.Args.Where(File.Exists)) main.OpenPath(file);
    }

    public static void ApplyTheme() =>
        Current.Resources.MergedDictionaries[0] = new ResourceDictionary { Source = new Uri($"Themes/{(Workspace.Settings.DarkTheme ? "Dark" : "Light")}.xaml", UriKind.Relative) };
}
