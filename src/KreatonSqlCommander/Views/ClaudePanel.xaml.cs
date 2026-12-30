using System.Net.Http;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Ai;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Views;

public partial class ClaudePanel : UserControl
{
    readonly List<ChatMessage> _messages = [];
    CancellationTokenSource? _running;

    public ClaudePanel() { InitializeComponent(); Refresh(); }

    public void Refresh()
    {
        bool ready = Workspace.Settings.ProtectedApiKey != null;
        Setup.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        ModelText.Text = ready ? Workspace.Settings.ClaudeModel : "";
    }

    void Setup_Click(object s, RoutedEventArgs e) { new SettingsDialog(true).ShowDialog(); Refresh(); }
    void Clear_Click(object s, RoutedEventArgs e) { _running?.Cancel(); _messages.Clear(); Log.Children.Clear(); Input.Focus(); }
    void Send_Click(object s, RoutedEventArgs e) { if (_running != null) _running.Cancel(); else Send(); }
    void Input_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; if (_running is null) Send(); } }
    void Send() { var t = Input.Text.Trim(); if (t.Length == 0) return; if (Workspace.Settings.ProtectedApiKey != null) Input.Clear(); Ask(t); }

    MarkdownView Add(string text, bool mine, DbKind kind)
    {
        var view = new MarkdownView { Kind = kind, InsertSql = sql => MainWindow.Current.InsertSql(sql), VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        // The panel scrolls, not each answer
        view.PreviewMouseWheel += (_, e) => { e.Handled = true; Scroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent }); };
        view.Render(text);
        var box = new Border { Child = view, Margin = mine ? new Thickness(28, 8, 8, 2) : new Thickness(0, 4, 0, 4), CornerRadius = new CornerRadius(7), Padding = new Thickness(0, mine ? 8 : 0, 0, 0) };
        if (mine) box.SetResourceReference(Border.BackgroundProperty, "Bg.Hover");
        Log.Children.Add(box);
        return view;
    }

    public async void Ask(string question)
    {
        MainWindow.Current.ShowRight("claude");
        Refresh();
        if (_running != null) { Msg.Info("Claude is still answering. Stop it first, or wait."); return; }
        if (Workspace.Settings.ProtectedApiKey is null) { Input.Text = question; return; }
        if (Workspace.Claude() is not { } client) { Msg.Info("The stored API key cannot be read on this PC or by this Windows user. Enter it again under Settings."); return; }

        var (conn, db) = MainWindow.Current.CurrentTarget();
        var kind = MainWindow.Current.Active?.Kind ?? conn?.Profile.Kind ?? DbKind.Sqlite;
        var cts = _running = new CancellationTokenSource();
        SendIcon.Kind = "stop";
        Add(question, true, kind);
        var view = Add("*Thinking…*", false, kind);
        Scroll.ScrollToEnd();
        var answer = new StringBuilder();
        try
        {
            var schema = DatabaseSchema.Empty;
            if (conn != null && db.Length > 0) try { schema = await conn.SchemaAsync(db); } catch (Exception) { /* answer without the schema */ }
            _messages.Add(new("user", question));
            // Only the last part of a long conversation is sent, and it always starts with a question
            var recent = _messages.TakeLast(15).SkipWhile(m => m.Role != "user").ToList();
            var last = DateTime.MinValue;
            await foreach (var piece in client.StreamAsync(ClaudePrompts.System(kind, conn?.Version ?? "", schema), recent, 16000, cts.Token))
            {
                answer.Append(piece);
                if ((DateTime.UtcNow - last).TotalMilliseconds < 120) continue;
                last = DateTime.UtcNow;
                bool follow = Scroll.VerticalOffset >= Scroll.ScrollableHeight - 40;
                view.Render(answer.ToString());
                if (follow) Scroll.ScrollToEnd();
            }
            view.Render(answer.Length > 0 ? answer.ToString() : "*(No answer.)*");
        }
        catch (OperationCanceledException) { view.Render(answer + "\n\n*Stopped.*"); }
        catch (Exception e) when (e is ClaudeException or HttpRequestException or IOException)
        {
            view.Render($"{answer}\n\n**{(e is HttpRequestException ? "Claude could not be reached. Check the internet connection." : e.Message)}**");
        }
        finally
        {
            // Roles must alternate, so an unanswered question is taken out again
            if (answer.Length > 0) _messages.Add(new("assistant", answer.ToString()));
            else if (_messages.Count > 0 && _messages[^1].Role == "user") _messages.RemoveAt(_messages.Count - 1);
            _running = null;
            SendIcon.Kind = "send";
        }
    }
}
