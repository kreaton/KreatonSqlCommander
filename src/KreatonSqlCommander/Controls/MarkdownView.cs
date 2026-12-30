using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using KreatonSqlCommander.Core.Data;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Block = System.Windows.Documents.Block;
using MdBlock = Markdig.Syntax.Block;
using MdInline = Markdig.Syntax.Inlines.Inline;
using MdTable = Markdig.Extensions.Tables.Table;
using Table = System.Windows.Documents.Table;
using TableCell = System.Windows.Documents.TableCell;
using TableRow = System.Windows.Documents.TableRow;

namespace KreatonSqlCommander.Controls;

/// <summary>Shows Markdown with coloured SQL. SQL blocks get buttons to insert or copy them.</summary>
public sealed class MarkdownView : FlowDocumentScrollViewer
{
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().UseEmphasisExtras().UseAutoLinks().Build();
    public Action<string>? InsertSql { get; set; }
    public DbKind Kind { get; set; }

    public MarkdownView()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        IsToolBarVisible = false;
        Focusable = true;
        FocusVisualStyle = null;
        SetResourceReference(ForegroundProperty, "Fg");
    }

    public void Render(string markdown)
    {
        var doc = new FlowDocument { PagePadding = new Thickness(14, 4, 14, 20), FontSize = 13, TextAlignment = TextAlignment.Left, LineHeight = 19 };
        doc.SetResourceReference(FlowDocument.FontFamilyProperty, "UiFont");
        doc.SetResourceReference(FlowDocument.ForegroundProperty, "Fg");
        foreach (var b in Markdown.Parse(markdown, Pipeline)) if (Convert(b) is { } r) doc.Blocks.Add(r);
        Document = doc;
    }

    public void ScrollToText(string text)
    {
        if (text.Length == 0 || Document is null) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            foreach (var b in Document.Blocks)
                if (new TextRange(b.ContentStart, b.ContentEnd).Text.Contains(text, StringComparison.OrdinalIgnoreCase)) { b.BringIntoView(); return; }
        });
    }

    Block? Convert(MdBlock block)
    {
        switch (block)
        {
            case HeadingBlock h:
            {
                var p = new Paragraph { FontWeight = FontWeights.SemiBold, FontSize = h.Level switch { 1 => 20, 2 => 15.5, _ => 13.5 }, Margin = new Thickness(0, h.Level == 1 ? 8 : 18, 0, 6), LineHeight = double.NaN };
                AddInlines(p.Inlines, h.Inline);
                return p;
            }
            case ParagraphBlock pb:
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 9) };
                AddInlines(p.Inlines, pb.Inline);
                return p;
            }
            case FencedCodeBlock f: return Code(f.Lines.ToString(), f.Info ?? "");
            case CodeBlock c: return Code(c.Lines.ToString(), "");
            case ListBlock l:
            {
                var list = new List { MarkerStyle = l.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 9), Padding = new Thickness(20, 0, 0, 0) };
                if (l.IsOrdered && int.TryParse(l.OrderedStart, out int n) && n > 0) list.StartIndex = n;
                foreach (var item in l.OfType<ListItemBlock>())
                {
                    var li = new ListItem();
                    foreach (var b in item) if (Convert(b) is { } r) { r.Margin = new Thickness(0, 0, 0, 3); li.Blocks.Add(r); }
                    list.ListItems.Add(li);
                }
                return list;
            }
            case QuoteBlock q:
            {
                var s = new Section { BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(11, 4, 0, 1), Margin = new Thickness(0, 4, 0, 10) };
                s.SetResourceReference(Block.BorderBrushProperty, "Accent");
                foreach (var b in q) if (Convert(b) is { } r) { r.Margin = new Thickness(0, 0, 0, 4); s.Blocks.Add(r); }
                return s;
            }
            case MdTable t: return MakeTable(t);
            case ThematicBreakBlock:
                var rule = new Border { Height = 1 }; rule.SetResourceReference(Border.BackgroundProperty, "Border");
                return new BlockUIContainer(rule) { Margin = new Thickness(0, 8, 0, 8) };
            default: return null;
        }
    }

    Table MakeTable(MdTable source)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 12) };
        // Widths follow the longest text in each column
        int n = source.OfType<Markdig.Extensions.Tables.TableRow>().Max(r => r.Count);
        for (int i = 0; i < n; i++)
        {
            int longest = source.OfType<Markdig.Extensions.Tables.TableRow>().Where(r => i < r.Count).Max(r => r[i].Span.Length);
            table.Columns.Add(new TableColumn { Width = new GridLength(Math.Clamp(longest, 7, 46), GridUnitType.Star) });
        }
        var group = new TableRowGroup();
        foreach (var row in source.OfType<Markdig.Extensions.Tables.TableRow>())
        {
            var tr = new TableRow();
            if (row.IsHeader) { tr.FontWeight = FontWeights.SemiBold; tr.SetResourceReference(TextElement.BackgroundProperty, "Bg.Hover"); }
            foreach (var cell in row.OfType<Markdig.Extensions.Tables.TableCell>())
            {
                var tc = new TableCell { Padding = new Thickness(7, 4, 7, 4), BorderThickness = new Thickness(0, 0, 0, 1) };
                tc.SetResourceReference(TableCell.BorderBrushProperty, "Border");
                foreach (var b in cell) if (Convert(b) is { } r) { r.Margin = default; tc.Blocks.Add(r); }
                tr.Cells.Add(tc);
            }
            group.Rows.Add(tr);
        }
        table.RowGroups.Add(group);
        return table;
    }

    Block Code(string code, string info)
    {
        code = code.TrimEnd();
        bool sql = info.StartsWith("sql", StringComparison.OrdinalIgnoreCase) || info.StartsWith("mysql", StringComparison.OrdinalIgnoreCase) || info.StartsWith("mariadb", StringComparison.OrdinalIgnoreCase);
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, LineHeight = 18, Margin = new Thickness(11, 9, 11, 9) };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "CodeFont");
        if (sql)
        {
            var d = new TextDocument(code);
            var hl = new DocumentHighlighter(d, SqlHighlighting.Get(Kind));
            for (int i = 1; i <= d.LineCount; i++)
            {
                if (i > 1) text.Inlines.Add(new LineBreak());
                text.Inlines.AddRange(hl.HighlightLine(i).ToRichText().CreateRuns());
            }
        }
        else text.Text = code;
        var panel = new StackPanel();
        panel.Children.Add(text);
        if (sql)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(4, 0, 4, 4) };
            void Add(string label, string icon, Action run)
            {
                var content = new StackPanel { Orientation = Orientation.Horizontal };
                content.Children.Add(new Icon(icon) { Width = 13, Height = 13, Margin = new Thickness(0, 0, 5, 0) });
                content.Children.Add(new TextBlock { Text = label, FontSize = 12 });
                var b = new Button { Content = content };
                b.SetResourceReference(StyleProperty, "Tool");
                b.Click += (_, _) => run();
                buttons.Children.Add(b);
            }
            if (InsertSql != null) Add("Insert in editor", "insert", () => InsertSql(code + "\n"));
            Add("Copy", "copy", () => ClipboardText.Set(code));
            panel.Children.Add(buttons);
        }
        var border = new Border { Child = panel, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BackgroundProperty, "Bg.Code");
        border.SetResourceReference(Border.BorderBrushProperty, "Border");
        return new BlockUIContainer(border) { Margin = new Thickness(0, 2, 0, 12) };
    }

    void AddInlines(InlineCollection target, ContainerInline? source)
    {
        if (source is null) return;
        foreach (var i in source)
        {
            switch (i)
            {
                case LiteralInline l: target.Add(new Run(l.Content.ToString())); break;
                case LineBreakInline b: if (b.IsHard) target.Add(new LineBreak()); else target.Add(new Run(" ")); break;
                case CodeInline c:
                {
                    var r = new Run(c.Content) { FontSize = 12.5 };
                    r.SetResourceReference(TextElement.FontFamilyProperty, "CodeFont");
                    r.SetResourceReference(TextElement.ForegroundProperty, "Syn.Name");
                    target.Add(r);
                    break;
                }
                case EmphasisInline e:
                {
                    Span s = e.DelimiterCount >= 2 ? new Bold() : new Italic();
                    AddInlines(s.Inlines, e);
                    target.Add(s);
                    break;
                }
                case LinkInline { IsImage: false } link: target.Add(Link(link.Url, s => AddInlines(s, link))); break;
                case AutolinkInline a: target.Add(Link(a.Url, s => s.Add(new Run(a.Url)))); break;
                case HtmlEntityInline h: target.Add(new Run(h.Transcoded.ToString())); break;
                case ContainerInline c: AddInlines(target, c); break;
            }
        }
    }

    static Hyperlink Link(string? url, Action<InlineCollection> fill)
    {
        var h = new Hyperlink { ToolTip = url };
        h.SetResourceReference(TextElement.ForegroundProperty, "Link");
        fill(h.Inlines);
        // Only web links are opened. Text from Claude must not be able to start programs.
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https") { h.NavigateUri = u; h.RequestNavigate += (_, e) => Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        return h;
    }
}
