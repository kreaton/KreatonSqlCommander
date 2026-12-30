using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using KreatonSqlCommander.Controls;
using KreatonSqlCommander.Core.Ai;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Sql;
using KreatonSqlCommander.Services;
using Microsoft.Win32;

namespace KreatonSqlCommander.Views;

public partial class QueryView : DocumentView
{
    static int _counter;
    static readonly HashSet<string> SchemaWords = ["CREATE", "DROP", "ALTER", "RENAME", "TRUNCATE", "ATTACH", "DETACH"];

    DbSession? _session;
    CancellationTokenSource? _running;
    string? _file;
    string _saved = "";
    bool _filling, _inTransaction, _aiBusy;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly Stopwatch _watch = new();
    /// <summary>The last failed statement, for the Fix action.</summary>
    (string Sql, string Error)? _lastError;

    public QueryView(string sql, LiveConnection? conn, string db, string? title = null)
    {
        InitializeComponent();
        IconKind = "file";
        Title = title ?? $"Query {++_counter}";
        Editor.Text = sql;
        _saved = sql;
        Editor.Schema = () => Connection?.Cached(Database);
        Editor.TextChanged += (_, _) => { bool d = Editor.Text != _saved && (_file != null || Editor.Text.Trim().Length > 0); if (d != IsDirty) { IsDirty = d; OnChanged(); } };
        _timer.Tick += (_, _) => { Status = $"Running  {_watch.Elapsed:mm\\:ss}"; OnChanged(); };
        Workspace.Profiles.CollectionChanged += Profiles_Changed;
        Workspace.Disconnected += OnDisconnected;
        Connection = conn;
        Database = db;
        if (conn != null) LastKind = conn.Profile.Kind;
        ShowConnection();
        LoadSchema();
    }

    public static QueryView FromFile(string path, LiveConnection? conn, string db)
    {
        // Older scripts are often saved in Windows-1252
        var text = File.ReadAllText(path, Core.Csv.CsvImporter.DetectEncoding(path));
        return new QueryView(text, conn, db, Path.GetFileName(path)) { _file = path };
    }

    public override void FocusContent() => Editor.Focus();

    // ---- connection

    void Profiles_Changed(object? s, EventArgs e) => ShowConnection();
    void OnDisconnected(LiveConnection c)
    {
        if (Connection != c) return;
        Connection = null;
        _ = CloseSessionAsync();
        ShowConnection();
        OnChanged();
    }

    void ShowConnection()
    {
        _filling = true;
        ConnectionBox.ItemsSource = Workspace.Profiles.ToList();
        ConnectionBox.DisplayMemberPath = nameof(ConnectionProfile.Name);
        ConnectionBox.SelectedItem = Connection?.Profile;
        bool maria = Connection?.Profile.Kind == DbKind.MariaDb;
        DatabaseBox.Visibility = maria ? Visibility.Visible : Visibility.Collapsed;
        if (maria)
        {
            DatabaseBox.ItemsSource = Connection!.Databases.Contains(Database) || Database.Length == 0 ? Connection.Databases : Connection.Databases.Append(Database).ToList();
            DatabaseBox.SelectedItem = Database;
        }
        Editor.Kind = Kind;
        _filling = false;
    }

    async void LoadSchema()
    {
        if (Connection is null || Database.Length == 0) return;
        try { await Connection.SchemaAsync(Database); } catch { /* suggestions then only offer keywords */ }
    }

    public async Task UseConnectionAsync(LiveConnection c, string db)
    {
        if (c == Connection && db == Database) return;
        if (_running != null || !await EndTransactionAsync()) { ShowConnection(); return; }
        bool same = c == Connection;
        Connection = c; Database = db; LastKind = c.Profile.Kind;
        if (same && _session is { IsOpen: true } && db.Length > 0)
        {
            try { await _session.ChangeDatabaseAsync(db); }
            catch (Exception e) { Msg.Error(e, "Could not change database"); Database = _session.Database; }
        }
        else await CloseSessionAsync();
        ShowConnection();
        LoadSchema();
        OnChanged();
    }

    async void Connection_Changed(object s, SelectionChangedEventArgs e)
    {
        if (_filling || ConnectionBox.SelectedItem is not ConnectionProfile p) return;
        if (await Workspace.ConnectAsync(p) is { } c) await UseConnectionAsync(c, c.DefaultDatabase); else ShowConnection();
    }
    async void Database_Changed(object s, SelectionChangedEventArgs e)
    {
        if (!_filling && Connection != null && DatabaseBox.SelectedItem is string db) await UseConnectionAsync(Connection, db);
    }

    async Task CloseSessionAsync()
    {
        var s = _session;
        _session = null;
        SetTransaction(false);
        if (s != null) await s.DisposeAsync();
    }

    void SetTransaction(bool open)
    {
        _inTransaction = open;
        TransactionBar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Asks what to do with an open transaction. False when the user cancels.</summary>
    async Task<bool> EndTransactionAsync()
    {
        if (!_inTransaction || _session is null) return true;
        var answer = Msg.Show("Open transaction", $"{Title} has changes that are not committed.", "Commit", "Cancel", null, "Roll back");
        if (answer is null) return false;
        var r = await _session.ExecuteAsync(answer == true ? "COMMIT" : "ROLLBACK");
        if (r.FirstOrDefault(x => x.Error != null) is { } bad) { Msg.Info(bad.Error!, "The transaction could not be ended"); return false; }
        SetTransaction(false);
        return true;
    }

    // ---- commands

    SqlGrid? ActiveGrid => (Results.SelectedItem as TabItem)?.Content as SqlGrid;

    public override bool CanRun(ICommand c)
    {
        bool idle = _running is null;
        if (c == Cmd.Stop) return !idle;
        if (c == Cmd.Run || c == Cmd.RunCurrent || c == Cmd.Explain) return idle && Editor.Document.TextLength > 0;
        if (c == Cmd.Export) return ActiveGrid != null;
        if (c == Cmd.SaveData) return false;
        if (c == Cmd.Commit || c == Cmd.Rollback) return idle && _inTransaction;
        if (c == Cmd.AskFix) return _lastError != null;
        if (c == Cmd.ClaudeComplete) return !_aiBusy;
        if (c == Cmd.AskExplain || c == Cmd.AskOptimize) return Editor.Document.TextLength > 0;
        return true;
    }

    public override async void RunCommand(ICommand c)
    {
        if (c == Cmd.Run) await RunAsync(Selected(false));
        else if (c == Cmd.RunCurrent) await RunAsync(Selected(true));
        else if (c == Cmd.Stop) _running?.Cancel();
        else if (c == Cmd.Explain) await RunAsync(Selected(true).Select(s => s with { Text = (Kind == DbKind.Sqlite ? "EXPLAIN QUERY PLAN " : "EXPLAIN ") + s.Text }).ToList(), true);
        else if (c == Cmd.Commit) await RunAsync(ScriptSplitter.Split("COMMIT", Kind), true);
        else if (c == Cmd.Rollback) await RunAsync(ScriptSplitter.Split("ROLLBACK", Kind), true);
        else if (c == Cmd.Suggest) { Editor.Focus(); Editor.ShowCompletion(true); }
        else if (c == Cmd.Comment) Editor.ToggleComment();
        else if (c == Cmd.Upper) Editor.UppercaseKeywords();
        else if (c == Cmd.Export) ActiveGrid?.Export();
        else if (c == Cmd.Save) Save(false);
        else if (c == Cmd.SaveAs) Save(true);
        else if (c == Cmd.ClaudeComplete) await ClaudeCompleteAsync();
        else if (c == Cmd.AskExplain) Ask("Explain what this SQL does, step by step, in plain words.");
        else if (c == Cmd.AskOptimize) Ask("How can this SQL be made faster? Give the improved SQL and any index that would help.");
        else if (c == Cmd.AskFix && _lastError is { } e) AskFix(e.Sql, e.Error);
    }

    List<ScriptStatement> Selected(bool current)
    {
        if (Editor.SelectionLength > 0)
        {
            int offset = Editor.SelectionStart, line = Editor.Document.GetLineByOffset(offset).LineNumber - 1;
            return ScriptSplitter.Split(Editor.SelectedText, Kind).Select(s => s with { Start = s.Start + offset, End = s.End + offset, Line = s.Line + line }).ToList();
        }
        if (!current) return ScriptSplitter.Split(Editor.Text, Kind);
        return ScriptSplitter.AtOffset(Editor.Text, Editor.CaretOffset, Kind) is { } one ? [one] : [];
    }

    void Ask(string question)
    {
        var sql = string.Join("\n", Selected(true).Select(s => s.Text + ";"));
        if (sql.Length > 0) MainWindow.Current.Claude.Ask($"{question}\n\n```sql\n{sql}\n```");
    }
    static void AskFix(string sql, string error) => MainWindow.Current.Claude.Ask($"This SQL fails. Explain why in one or two sentences and give the corrected SQL.\n\n```sql\n{sql}\n```\n\nError: {error}");

    // ---- running

    async Task RunAsync(List<ScriptStatement> statements, bool quiet = false)
    {
        if (_running != null || statements.Count == 0) return;
        if (Connection is null)
        {
            if (await MainWindow.Current.ChooseConnectionAsync() is not { } c) return;
            Connection = c; Database = c.DefaultDatabase; LastKind = c.Profile.Kind;
            ShowConnection(); LoadSchema(); OnChanged();
        }
        if (Workspace.Settings.ConfirmDangerous && !quiet)
        {
            var warnings = statements.Select(s => StatementGuard.Check(s, Kind)).OfType<string>().ToList();
            if (warnings.Count > 0 && !Msg.Confirm("Check before running", "This script changes or removes a lot at once:", "Run", string.Join("\n", warnings))) return;
        }

        var conn = Connection!;
        var cts = _running = new CancellationTokenSource();
        Busy.Visibility = Visibility.Visible;
        _watch.Restart();
        _timer.Start();
        CommandManager.InvalidateRequerySuggested();
        var log = new List<(string Text, string? Brush, int Line, string? FixSql, string? FixError)>();
        List<StatementResult> results = [];
        try
        {
            if (_session is { IsOpen: false }) { await CloseSessionAsync(); log.Add(("The connection was lost and has been opened again. Temporary tables, variables and any open transaction are gone.", "Warn", 0, null, null)); }
            _session ??= await conn.OpenSessionAsync(Database, cts.Token);
            results = await _session.ExecuteAsync(statements, Workspace.Settings.RowLimit, ct: cts.Token);
        }
        catch (OperationCanceledException) { log.Add(("Cancelled.", "Warn", 0, null, null)); }
        catch (Exception e) { log.Add((DbSession.Describe(e), "Danger", 0, null, null)); }
        finally
        {
            _running = null;
            _timer.Stop();
            _watch.Stop();
            Busy.Visibility = Visibility.Collapsed;
        }

        foreach (var r in results)
        {
            var where = statements.Count > 1 ? $"Line {r.Line}: " : "";
            if (r.Error != null) log.Add((where + r.Error, r.Cancelled ? "Warn" : "Danger", r.Line, r.Cancelled ? null : r.Sql, r.Error));
            else if (r.HasGrid) log.Add(($"{where}{Words.Rows(r.Rows.Count)}{(r.Truncated ? $" (stopped at the limit of {Workspace.Settings.RowLimit:N0})" : "")}, {Time(r.Elapsed)}", null, r.Line, null, null));
            else log.Add(($"{where}{(r.RecordsAffected >= 0 ? $"{Words.Rows(r.RecordsAffected)} changed" : "Done")}, {Time(r.Elapsed)}", null, r.Line, null, null));
        }
        var failed = results.FirstOrDefault(r => r.Error != null && !r.Cancelled);
        _lastError = failed is null ? null : (failed.Sql, failed.Error!);
        if (results.Count < statements.Count && failed != null) log.Add(($"Stopped. The {(statements.Count - results.Count == 1 ? "next statement was" : $"next {statements.Count - results.Count} statements were")} not run.", "Warn", 0, null, null));
        ShowResults(results, log, failed);
        if (failed != null) Editor.MarkError(ErrorLine(failed));

        Status = $"{(failed != null ? "Failed" : results.LastOrDefault(r => r.HasGrid) is { } g ? Words.Rows(g.Rows.Count) : "Done")}   {Time(_watch.Elapsed)}";
        if (!quiet) Workspace.AddHistory(new HistoryEntry(DateTime.Now, conn.Profile.Name, Kind, string.Join(";\n", statements.Select(s => s.Text)), failed != null));

        if (_session is { IsOpen: true } session)
        {
            try { SetTransaction(await session.InTransactionAsync()); } catch { SetTransaction(false); }
            if (Connection == conn && session.Database != Database) { Database = session.Database; ShowConnection(); LoadSchema(); }
        }
        else SetTransaction(false);
        OnChanged();
        CommandManager.InvalidateRequerySuggested();

        if (results.Any(r => r.Error is null) && statements.Any(s => SchemaWords.Contains(s.FirstWord)))
        {
            try
            {
                if (statements.Any(s => Regex.IsMatch(s.Text, @"\b(CREATE|DROP)\b.{0,40}\b(DATABASE|SCHEMA)\b", RegexOptions.IgnoreCase | RegexOptions.Singleline))) await conn.LoadDatabasesAsync();
                if (Database.Length > 0) await conn.RefreshAsync(Database); else MainWindow.Current.Explorer.Rebuild();
                ShowConnection();
            }
            catch (Exception) { /* the explorer can be refreshed by hand */ }
        }
    }

    static string Time(TimeSpan t) => t.TotalSeconds < 1 ? $"{t.TotalMilliseconds:0} ms" : t.TotalMinutes < 1 ? $"{t.TotalSeconds:0.00} s" : $"{t:hh\\:mm\\:ss}";

    /// <summary>The line of the error in the editor. Both engines point at it in different ways.</summary>
    int ErrorLine(StatementResult r)
    {
        if (Kind == DbKind.MariaDb && Regex.Match(r.Error!, @"at line (\d+)") is { Success: true } m) return r.Line + int.Parse(m.Groups[1].Value) - 1;
        var near = Regex.Match(r.Error!, @"near ""([^""]+)""|(?:no such \w+: |Unknown column ')([\w.]+)");
        if (near.Success)
        {
            var word = near.Groups[1].Success ? near.Groups[1].Value : near.Groups[2].Value;
            int at = r.Sql.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) return r.Line + r.Sql.AsSpan(0, at).Count('\n');
        }
        return r.Line;
    }

    void ShowResults(List<StatementResult> results, List<(string Text, string? Brush, int Line, string? FixSql, string? FixError)> log, StatementResult? failed)
    {
        if (ResultRow.Height.Value == 0)
        {
            EditorRow.Height = new GridLength(1, GridUnitType.Star);
            ResultRow.Height = new GridLength(1.1, GridUnitType.Star);
            ResultRow.MinHeight = 80;
            Split.Visibility = Visibility.Visible;
        }
        Results.Items.Clear();
        int n = 0;
        var grids = results.Where(r => r.HasGrid).ToList();
        foreach (var r in grids.Take(50))
        {
            var grid = new SqlGrid { Kind = Kind, Truncated = r.Truncated, TableName = SourceTable(r.Sql) };
            grid.Load(r.Columns, r.Rows.Select(v => new GridRow(v)));
            grid.SelectionInfoChanged += () => ShowSelection(grid);
            n++;
            Results.Items.Add(new TabItem { Header = $"{(grids.Count == 1 ? "Result" : $"Result {n}")}  ({r.Rows.Count:N0}{(r.Truncated ? "+" : "")})", Content = grid });
        }
        var messages = new TabItem { Header = "Messages", Content = Messages(log) };
        Results.Items.Add(messages);
        Results.SelectedItem = failed != null || n == 0 ? messages : Results.Items[0];
    }

    /// <summary>The table name for INSERT exports, when the query reads from a single table.</summary>
    string? SourceTable(string sql)
    {
        var refs = CompletionEngine.FindTables(SqlLexer.Tokenize(sql, Kind).Where(t => t.Kind != TokenKind.Comment).ToList(), SqlLanguage.For(Kind), DatabaseSchema.Empty);
        return refs.Count == 1 ? refs[0].Name : null;
    }

    ScrollViewer Messages(List<(string Text, string? Brush, int Line, string? FixSql, string? FixError)> log)
    {
        var panel = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
        foreach (var m in log)
        {
            var text = new TextBox { Text = m.Text, IsReadOnly = true, BorderThickness = default, Background = null, TextWrapping = TextWrapping.Wrap, MinHeight = 22, Padding = default };
            if (m.Brush != null) text.SetResourceReference(ForegroundProperty, m.Brush);
            panel.Children.Add(text);
            if (m.FixSql is null) continue;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 8) };
            var go = new Button { Content = "Go to line", Margin = new Thickness(0, 0, 8, 0) };
            go.Click += (_, _) => { int line = Math.Clamp(m.Line, 1, Editor.Document.LineCount); Editor.ScrollToLine(line); Editor.CaretOffset = Editor.Document.GetLineByNumber(line).Offset; Editor.Focus(); };
            var fix = new Button { Content = "Ask Claude to fix it" };
            fix.Click += (_, _) => AskFix(m.FixSql, m.FixError!);
            buttons.Children.Add(go);
            buttons.Children.Add(fix);
            panel.Children.Add(buttons);
        }
        return new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    void ShowSelection(SqlGrid grid)
    {
        int n = grid.SelectedCells.Count;
        if (n < 2 || n > 20000) { if (Status.StartsWith("Selected")) { Status = ""; OnChanged(); } return; }
        decimal sum = 0; int numbers = 0;
        foreach (var c in grid.SelectedCells)
            if (c.Item is GridRow r && r[c.Column is ValueColumn v ? v.Index : 0] is { } o && o is int or long or uint or ulong or short or sbyte or byte or decimal or double or float)
            {
                try { sum += Convert.ToDecimal(o); numbers++; } catch (OverflowException) { }
            }
        Status = $"Selected {n:N0} cells" + (numbers > 1 ? $"   Sum {sum:#,0.####}   Average {sum / numbers:#,0.####}" : "");
        OnChanged();
    }

    void Results_Changed(object s, SelectionChangedEventArgs e) => CommandManager.InvalidateRequerySuggested();

    // ---- Claude

    async Task ClaudeCompleteAsync()
    {
        if (Workspace.Claude() is not { } client) { MainWindow.Current.ShowRight("claude"); return; }
        _aiBusy = true;
        Busy.Visibility = Visibility.Visible;
        Status = "Claude is writing…"; OnChanged();
        int at = Editor.CaretOffset;
        var text = Editor.Text;
        try
        {
            var schema = Connection?.Cached(Database) ?? DatabaseSchema.Empty;
            var sb = new StringBuilder();
            // Enough context for the task, without sending a very large script
            var before = text[Math.Max(0, at - 6000)..at];
            var after = text[at..Math.Min(text.Length, at + 2000)];
            await foreach (var piece in client.StreamAsync(ClaudePrompts.System(Kind, Connection?.Version ?? "", schema), [new("user", ClaudePrompts.Complete(before, after))], 4000)) sb.Append(piece);
            if (Editor.Text != text) { Status = "The text changed while Claude was writing, so nothing was inserted"; return; }
            var insert = ClaudePrompts.StripFence(sb.ToString());
            Editor.Document.Insert(at, insert);
            Editor.Select(at, insert.Length); // selected, so one key removes it
            Editor.Focus();
            Status = "Claude's text is selected. Read it before you run it";
        }
        catch (Exception e) when (e is ClaudeException or System.Net.Http.HttpRequestException or OperationCanceledException or IOException) { Status = ""; Msg.Info(e.Message, "Claude could not answer"); }
        finally { _aiBusy = false; if (_running is null) Busy.Visibility = Visibility.Collapsed; OnChanged(); CommandManager.InvalidateRequerySuggested(); }
    }

    // ---- files

    bool Save(bool ask)
    {
        var path = _file;
        if (path is null || ask)
        {
            var name = string.Concat(Title.Split(Path.GetInvalidFileNameChars()));
            var d = new SaveFileDialog { Filter = "SQL file|*.sql|All files|*.*", FileName = name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase) ? name : name + ".sql" };
            if (d.ShowDialog() != true) return false;
            path = d.FileName;
        }
        try { File.WriteAllText(path, Editor.Text, new UTF8Encoding(false)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Msg.Error(e, "Could not save"); return false; }
        _file = path;
        _saved = Editor.Text;
        IsDirty = false;
        Title = Path.GetFileName(path);
        OnChanged();
        return true;
    }

    public override async Task<bool> CanCloseAsync()
    {
        if (_running != null)
        {
            if (!Msg.Confirm("Statement running", $"{Title} is still running. Stop it and close?", "Stop and close")) return false;
            _running?.Cancel();
            for (int i = 0; i < 50 && _running != null; i++) await Task.Delay(100);
        }
        if (IsDirty)
        {
            var a = Msg.Show("Unsaved changes", $"Save the changes in {Title}?", "Save", "Cancel", null, "Don't save");
            if (a is null || (a == true && !Save(false))) return false;
        }
        return await EndTransactionAsync();
    }

    public override async Task CloseAsync()
    {
        Workspace.Profiles.CollectionChanged -= Profiles_Changed;
        Workspace.Disconnected -= OnDisconnected;
        await CloseSessionAsync();
    }
}
