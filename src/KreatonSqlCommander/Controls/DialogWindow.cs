using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Controls;

/// <summary>Base for dialogs: same look as the main window, with its own title bar.</summary>
public class DialogWindow : Window
{
    public DialogWindow()
    {
        SetResourceReference(StyleProperty, typeof(DialogWindow));
        WindowStyle = WindowStyle.None;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 36, GlassFrameThickness = new Thickness(0, 0, 0, 1), ResizeBorderThickness = new Thickness(5), CornerRadius = default, UseAeroCaptionButtons = false });
        var main = Application.Current.MainWindow;
        if (main is { IsLoaded: true } && main != this) { Owner = main; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_Close") is Button b) b.Click += (_, _) => Close();
    }

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; Close(); }
    }
}

public static class Msg
{
    public static void Info(string text, string title = "Kreaton SQL Commander") => Show(title, text, "OK", null, null);
    public static void Error(Exception ex, string title) => Show(title, DbSession.Describe(ex), "OK", null, null);
    public static bool Confirm(string title, string text, string action, string? detail = null) => Show(title, text, action, "Cancel", detail) == true;

    /// <summary>True for the action button, false for the third button, null for cancel.</summary>
    public static bool? Show(string title, string text, string action, string? cancel, string? detail, string? other = null)
    {
        bool? result = null;
        var w = new DialogWindow { Title = title, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, MaxWidth = 720, MinWidth = 380 };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 660, HorizontalAlignment = HorizontalAlignment.Left, LineHeight = 19 });
        if (detail != null)
        {
            var box = new TextBox { Text = detail, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 260, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(6), VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            box.SetResourceReference(Control.FontFamilyProperty, "CodeFont");
            panel.Children.Add(box);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        Button Add(string label, bool? value, bool primary)
        {
            var b = new Button { Content = label, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
            if (primary) b.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
            b.Click += (_, _) => { result = value; w.Close(); };
            buttons.Children.Add(b);
            return b;
        }
        // A plain "do it or not" question starts on Cancel, so that Enter never removes anything by accident
        var safe = cancel != null ? Add(cancel, null, false) : null;
        if (other != null) Add(other, false, false);
        var first = Add(action, true, true);
        panel.Children.Add(buttons);
        w.Content = panel;
        w.Loaded += (_, _) => (safe != null && other is null ? safe : first).Focus();
        w.ShowDialog();
        return result;
    }

    public static string? Prompt(string title, string label, string value = "", bool password = false)
    {
        string? result = null;
        var w = new DialogWindow { Title = title, Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap });
        var text = new TextBox { Text = value };
        var pass = new PasswordBox();
        Control box = password ? pass : text;
        panel.Children.Add(box);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 84 });
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0) };
        ok.SetResourceReference(FrameworkElement.StyleProperty, "Primary");
        ok.Click += (_, _) => { result = password ? pass.Password : text.Text; w.Close(); };
        buttons.Children.Add(ok);
        panel.Children.Add(buttons);
        w.Content = panel;
        w.Loaded += (_, _) => { box.Focus(); text.SelectAll(); };
        w.ShowDialog();
        return result;
    }
}
