using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Sql;

namespace KreatonSqlCommander.Views;

/// <summary>Shows the Markdown files in the Help folder. Files added there appear automatically.</summary>
public partial class HelpPanel : UserControl
{
    sealed record Topic(string Title, string Text);
    readonly Dictionary<DbKind, List<Topic>> _topics = [];
    DbKind _kind;
    bool _loaded;

    public HelpPanel()
    {
        InitializeComponent();
        KindBox.ItemsSource = new[] { "SQLite", "MariaDB" };
        View.InsertSql = sql => MainWindow.Current.InsertSql(sql);
        IsVisibleChanged += (_, _) => { if (IsVisible && !_loaded) { _loaded = true; ShowKind(); } };
        KindBox.SelectedIndex = 0;
    }

    public void SetKind(DbKind kind) { if (kind != _kind) KindBox.SelectedIndex = (int)kind; }
    void Kind_Changed(object s, SelectionChangedEventArgs e) { _kind = (DbKind)KindBox.SelectedIndex; if (_loaded) ShowKind(); }

    List<Topic> All()
    {
        if (_topics.TryGetValue(_kind, out var list)) return list;
        list = [];
        var root = Path.Combine(AppContext.BaseDirectory, "Help");
        foreach (var dir in new[] { _kind == DbKind.Sqlite ? "sqlite" : "mariadb", "general" })
        {
            var path = Path.Combine(root, dir);
            if (Directory.Exists(path))
                foreach (var f in Directory.GetFiles(path, "*.md").Order())
                    list.Add(new(Regex.Replace(Path.GetFileNameWithoutExtension(f), @"^\d+\s+", ""), File.ReadAllText(f)));
            if (dir != "general") list.Add(new("Functions", Functions(SqlLanguage.For(_kind))));
        }
        return _topics[_kind] = list;
    }

    static string Functions(SqlLanguage lang)
    {
        var sb = new StringBuilder($"# Functions in {lang.DisplayName}\n\nPress `F1` with the caret on a function name to see it alone.\n");
        foreach (var g in lang.Functions.GroupBy(f => f.Group).OrderBy(g => g.Key))
        {
            sb.Append($"\n## {g.Key}\n\n| Function | Description |\n|---|---|\n");
            foreach (var f in g) sb.Append($"| `{Cell(f.Signature)}` | {Cell(f.Description).Replace("*", "\\*")} |\n");
        }
        return sb.ToString();
        static string Cell(string s) => s.Replace("|", "\\|");
    }

    void ShowKind() { View.Kind = _kind; FillList(); }

    void FillList()
    {
        var q = Search.Text.Trim();
        var hits = All().Select(t => (t, Score: Score(t, q))).Where(x => x.Score > 0).ToList();
        if (q.Length > 0) hits = hits.OrderByDescending(x => x.Score).ToList();
        Topics.ItemsSource = hits.Select(x => x.t).ToList();
        None.Visibility = hits.Count == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (hits.Count > 0) Topics.SelectedIndex = 0;
    }

    static int Score(Topic t, string q)
    {
        if (q.Length == 0) return 1;
        int score = t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ? 1000 : 0;
        foreach (Match m in Regex.Matches(t.Text, Regex.Escape(q), RegexOptions.IgnoreCase))
        {
            int bol = m.Index == 0 ? 0 : t.Text.LastIndexOf('\n', m.Index - 1) + 1;
            score += t.Text[bol] == '#' ? 100 : 1;
        }
        return score;
    }

    void Search_Changed(object s, TextChangedEventArgs e) { if (_loaded) FillList(); }

    void Topics_Changed(object s, SelectionChangedEventArgs e)
    {
        if (Topics.SelectedItem is not Topic t) return;
        View.Render(t.Text);
        View.ScrollToText(Search.Text.Trim());
    }

    public void OpenTopic(string title)
    {
        Search.Text = "";
        Topics.SelectedItem = All().FirstOrDefault(t => t.Title == title);
        Topics.ScrollIntoView(Topics.SelectedItem);
    }

    /// <summary>F1: a function gets its own page, other words are searched for.</summary>
    public void LookUp(string word)
    {
        var lang = SqlLanguage.For(_kind);
        if (lang.FindFunction(word) is { } f)
        {
            Search.Text = "";
            Topics.SelectedItem = null;
            View.Render($"# {f.Name}\n\n```sql\n{f.Signature}\n```\n\n{f.Description}\n\n{f.Group} function in {lang.DisplayName}.");
        }
        else Search.Text = word.ToUpperInvariant() is var w && lang.Keywords.Contains(w) ? w : word;
    }
}
