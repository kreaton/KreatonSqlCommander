using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Sql;
using KreatonSqlCommander.Services;

namespace KreatonSqlCommander.Controls;

public static class SqlHighlighting
{
    static readonly Dictionary<(DbKind, bool), IHighlightingDefinition> Cache = [];

    public static IHighlightingDefinition Get(DbKind kind)
    {
        var key = (kind, Workspace.Settings.DarkTheme);
        if (Cache.TryGetValue(key, out var d)) return d;
        var lang = SqlLanguage.For(kind);
        static string C(string k) => ((SolidColorBrush)Application.Current.Resources["Syn." + k]).Color.ToString().Remove(1, 2);
        static string Words(IEnumerable<string> w) => string.Concat(w.Distinct().Select(x => $"<Word>{x}</Word>"));
        var keywords = lang.Keywords.ToHashSet();
        bool maria = kind == DbKind.MariaDb;
        var xshd = $"""
            <SyntaxDefinition name="SQL-{kind}" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="Comment" foreground="{C("Comment")}" fontStyle="italic"/><Color name="String" foreground="{C("String")}"/><Color name="Name" foreground="{C("Name")}"/>
              <Color name="Keyword" foreground="{C("Keyword")}"/><Color name="Function" foreground="{C("Function")}"/><Color name="Type" foreground="{C("Type")}"/><Color name="Number" foreground="{C("Number")}"/>
              <RuleSet ignoreCase="true">
                <Span color="Comment" begin="{(maria ? "--(?=\\s|$)|\\#" : "--")}"/>
                <Span color="Comment" multiline="true" begin="/\*" end="\*/"/>
                <Span color="String" multiline="true"><Begin>'</Begin><End>'</End>{(maria ? "<RuleSet><Span begin=\"\\\\\" end=\".\"/></RuleSet>" : "")}</Span>
                <Span color="{(maria ? "String" : "Name")}" multiline="true"><Begin>"</Begin><End>"</End>{(maria ? "<RuleSet><Span begin=\"\\\\\" end=\".\"/></RuleSet>" : "")}</Span>
                <Span color="Name"><Begin>`</Begin><End>`</End></Span>
                <Rule color="Function">\b({string.Join("|", lang.Functions.Select(f => f.Name).OrderByDescending(n => n.Length))})(?=\s*\()</Rule>
                <Keywords color="Keyword">{Words(keywords)}</Keywords>
                <Keywords color="Type">{Words(lang.Types.Where(t => !keywords.Contains(t)))}</Keywords>
                <Rule color="Number">\b0[xX][0-9a-fA-F]+|(\b\d+(\.[0-9]+)?|\.[0-9]+)([eE][+-]?[0-9]+)?</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;
        using var r = XmlReader.Create(new StringReader(xshd));
        return Cache[key] = HighlightingLoader.Load(r, HighlightingManager.Instance);
    }
}

/// <summary>SQL editor with colouring, suggestions, comment toggle and an error marker.</summary>
public sealed class SqlEditor : TextEditor
{
    CompletionWindow? _window;
    readonly ErrorLine _error;
    DbKind _kind;

    /// <summary>Schema for suggestions. Reads a cache and never blocks typing.</summary>
    public Func<DatabaseSchema?>? Schema { get; set; }
    public DbKind Kind { get => _kind; set { _kind = value; ApplyTheme(); } }

    public SqlEditor()
    {
        ShowLineNumbers = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Padding = new Thickness(4, 6, 0, 0);
        Options.ConvertTabsToSpaces = true;
        Options.HighlightCurrentLine = true;
        Options.EnableHyperlinks = Options.EnableEmailHyperlinks = false;
        SetResourceReference(BackgroundProperty, "Bg.Editor");
        SetResourceReference(ForegroundProperty, "Fg");
        SetResourceReference(LineNumbersForegroundProperty, "Fg.Disabled");
        SetResourceReference(FontFamilyProperty, "CodeFont");
        TextArea.SelectionCornerRadius = 2;
        TextArea.SelectionBorder = null;
        TextArea.SelectionForeground = null;
        TextArea.TextEntered += OnEntered;
        TextArea.TextEntering += OnEntering;
        _error = new ErrorLine(this);
        TextArea.TextView.BackgroundRenderers.Add(_error);
        TextChanged += (_, _) => MarkError(null);
        SearchPanel.Install(this);
        PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            Workspace.Settings.EditorFontSize = Math.Clamp(Workspace.Settings.EditorFontSize + Math.Sign(e.Delta), 9, 32);
            Workspace.SaveSettings();
            e.Handled = true;
        };
        Loaded += (_, _) => { Workspace.SettingsChanged -= ApplyTheme; Workspace.SettingsChanged += ApplyTheme; ApplyTheme(); };
        Unloaded += (_, _) => Workspace.SettingsChanged -= ApplyTheme;
        ApplyTheme();
    }

    void ApplyTheme()
    {
        SyntaxHighlighting = SqlHighlighting.Get(_kind);
        FontSize = Workspace.Settings.EditorFontSize;
        TextArea.TextView.CurrentLineBackground = (Brush)Application.Current.Resources["Bg.Line"];
        TextArea.TextView.CurrentLineBorder = new Pen(Brushes.Transparent, 0);
        TextArea.SelectionBrush = (Brush)Application.Current.Resources["Bg.Selected"];
        TextArea.Caret.CaretBrush = (Brush)Application.Current.Resources["Fg"];
    }

    public void MarkError(int? line) { _error.Line = line; TextArea.TextView.InvalidateLayer(KnownLayer.Background); }

    public void InsertAtCaret(string text)
    {
        Document.Replace(SelectionStart, SelectionLength, text);
        Focus();
    }

    public string WordAtCaret()
    {
        int o = Math.Min(CaretOffset, Document.TextLength), a = o, b = o;
        while (a > 0 && IsPart(Document.GetCharAt(a - 1))) a--;
        while (b < Document.TextLength && IsPart(Document.GetCharAt(b))) b++;
        return Document.GetText(a, b - a);
    }
    static bool IsPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    // ---- suggestions

    void OnEntering(object sender, TextCompositionEventArgs e)
    {
        // Space, comma and so on close the list without choosing anything
        if (_window != null && e.Text.Length > 0 && !IsPart(e.Text[0])) _window.Close();
    }

    void OnEntered(object sender, TextCompositionEventArgs e)
    {
        if (!Workspace.Settings.AutoComplete || _window != null || e.Text.Length == 0) return;
        char c = e.Text[0];
        if (c == '.' || char.IsLetter(c) || c == '_') ShowCompletion(false);
        else if (c == ' ')
        {
            int end = CaretOffset - 1, start = end;
            while (start > 0 && char.IsLetter(Document.GetCharAt(start - 1))) start--;
            if (Document.GetText(start, end - start).ToUpperInvariant() is "FROM" or "JOIN" or "ON" or "INTO" or "UPDATE") ShowCompletion(false);
        }
    }

    public void ShowCompletion(bool asked)
    {
        _window?.Close();
        var result = CompletionEngine.Complete(Text, CaretOffset, _kind, Schema?.Invoke() ?? DatabaseSchema.Empty);
        if (result.Items.Count == 0) return;
        var prefix = Document.GetText(result.ReplaceStart, CaretOffset - result.ReplaceStart).TrimStart('"', '`', '[');
        if (!asked && prefix.Length > 0 && !result.Items.Any(i => i.Label.Contains(prefix, StringComparison.OrdinalIgnoreCase))) return;

        if (!asked && result.NewName && (prefix.Length < 2 || !result.Items.Any(i => i.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))) return;

        var w = new CompletionWindow(TextArea) { StartOffset = result.ReplaceStart, Width = 420, MaxHeight = 320, CloseAutomatically = true, SizeToContent = SizeToContent.Height };
        w.SetResourceReference(FontFamilyProperty, "UiFont");
        w.FontSize = 13;
        // The list brings its own item style with system colours. Use the theme instead.
        w.CompletionList.ApplyTemplate();
        if (w.CompletionList.ListBox is { } box) box.ItemContainerStyle = (Style)Application.Current.FindResource("CompletionItem");
        foreach (var i in result.Items.DistinctBy(i => (i.Label, i.Insert, i.Kind)).OrderByDescending(i => i.Priority).ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase))
            w.CompletionList.CompletionData.Add(new Suggestion(i));
        w.Closed += (_, _) => { if (_window == w) _window = null; };
        _window = w;
        w.Show();
        if (prefix.Length > 0) w.CompletionList.SelectItem(prefix);
        else if (w.CompletionList.ListBox is { } list) list.SelectedIndex = 0;
        if (prefix.Length > 0 && w.CompletionList.ListBox is { Items.Count: 0 }) w.Close();
    }

    sealed class Suggestion(CompletionItem item) : ICompletionData
    {
        public ImageSource? Image => null;
        public string Text => item.Label;
        public double Priority => item.Priority;
        public object Content
        {
            get
            {
                var (icon, brush) = item.Kind switch
                {
                    CompletionKind.Table => ("table", "Icon.Table"), CompletionKind.View => ("view", "Icon.View"), CompletionKind.Column => ("column", "Icon.Column"),
                    CompletionKind.Function => ("routine", "Syn.Function"), CompletionKind.Join => ("link", "Icon.Db"), CompletionKind.Snippet => ("insert", "Icon.Key"),
                    CompletionKind.Type => ("dot", "Syn.Type"), CompletionKind.Alias => ("table", "Icon.Db"), _ => ("dot", "Syn.Keyword"),
                };
                var p = new DockPanel { Margin = new Thickness(0, -1, 0, -1) };
                p.Children.Add(new Icon(icon, brush) { Width = 14, Height = 14, Margin = new Thickness(0, 0, 8, 0) });
                if (item.Kind is CompletionKind.Column or CompletionKind.Table)
                {
                    var hint = item.Kind == CompletionKind.Column ? item.Detail.Split('\n')[0] : "";
                    var t = new TextBlock { Text = hint.Length > 34 ? hint[..34] + "…" : hint, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
                    t.SetResourceReference(TextBlock.ForegroundProperty, "Fg.Muted");
                    DockPanel.SetDock(t, Dock.Right);
                    p.Children.Add(t);
                }
                p.Children.Add(new TextBlock { Text = item.Label, TextTrimming = TextTrimming.CharacterEllipsis });
                return p;
            }
        }
        public object? Description => item.Detail.Length == 0 ? null : new TextBlock { Text = item.Detail, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };

        public void Complete(TextArea area, ISegment segment, EventArgs e)
        {
            area.Document.Replace(segment, item.Insert);
            area.Caret.Offset -= item.CaretBack;
        }
    }

    // ---- editing

    public void ToggleComment()
    {
        var first = Document.GetLineByOffset(SelectionStart);
        var last = Document.GetLineByOffset(SelectionStart + SelectionLength);
        if (last.Offset == SelectionStart + SelectionLength && last != first) last = last.PreviousLine;
        var lines = new List<DocumentLine>();
        for (var l = first; l != null; l = l.NextLine) { lines.Add(l); if (l == last) break; }
        var used = lines.Where(l => !string.IsNullOrWhiteSpace(Document.GetText(l))).ToList();
        if (used.Count == 0) return;
        bool remove = used.All(l => Document.GetText(l).TrimStart().StartsWith("--"));
        using (Document.RunUpdate())
            foreach (var l in used)
            {
                var text = Document.GetText(l);
                int at = l.Offset + text.Length - text.TrimStart().Length;
                if (!remove) Document.Insert(l.Offset, "-- ");
                else Document.Remove(at, text.TrimStart().StartsWith("-- ") ? 3 : 2);
            }
    }

    public void UppercaseKeywords()
    {
        var words = SqlLanguage.For(_kind).Keywords.ToHashSet();
        using (Document.RunUpdate())
            foreach (var t in SqlLexer.Tokenize(Text, _kind))
                if (t.Kind == TokenKind.Word && words.Contains(t.Text.ToUpperInvariant()) && t.Text != t.Text.ToUpperInvariant())
                    Document.Replace(t.Start, t.Length, t.Text.ToUpperInvariant());
    }

    sealed class ErrorLine(SqlEditor editor) : IBackgroundRenderer
    {
        public int? Line;
        public KnownLayer Layer => KnownLayer.Background;
        public void Draw(TextView view, DrawingContext dc)
        {
            if (Line is not { } n || n > editor.Document.LineCount || n < 1) return;
            view.EnsureVisualLines();
            var brush = (Brush)Application.Current.Resources["Mark.Deleted"];
            foreach (var r in BackgroundGeometryBuilder.GetRectsForSegment(view, editor.Document.GetLineByNumber(n)))
                dc.DrawRectangle(brush, null, new Rect(0, r.Top, view.ActualWidth, r.Height));
        }
    }
}
