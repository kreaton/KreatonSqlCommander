using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Sql;

public enum CompletionKind { Keyword, Type, Function, Table, View, Column, Alias, Join, Snippet }

public sealed record CompletionItem(string Label, string Insert, CompletionKind Kind, string Detail, double Priority, int CaretBack = 0);

public sealed record CompletionResult(int ReplaceStart, IReadOnlyList<CompletionItem> Items)
{
    /// <summary>The user is probably making up a name here, so only offer items that start with the typed text.</summary>
    public bool NewName { get; init; }
}

/// <summary>Works out what fits at the caret, using the schema of the current database.</summary>
public static class CompletionEngine
{
    public sealed record TableRef(string Name, string? Alias, bool IsCte)
    {
        public string Handle => Alias ?? Name;
    }

    static readonly HashSet<string> ClauseWords = new(StringComparer.OrdinalIgnoreCase)
    { "SELECT", "FROM", "JOIN", "ON", "WHERE", "GROUP", "ORDER", "HAVING", "LIMIT", "SET", "VALUES", "INTO", "UPDATE", "TABLE", "USING", "RETURNING", "DESCRIBE", "TRUNCATE", "UNION", "WITH" };

    public static CompletionResult Complete(string text, int caret, DbKind kind, DatabaseSchema schema)
    {
        var lang = SqlLanguage.For(kind);
        var statement = ScriptSplitter.Split(text, kind).LastOrDefault(s => s.Start <= caret && caret <= s.End + 1);
        // After the closing semicolon a new statement starts
        if (statement is not null && caret > statement.End && text[statement.End..caret].Contains(';')) statement = null;
        int from = statement?.Start ?? caret, to = statement?.End ?? caret;
        if (caret > to) to = caret;

        var all = SqlLexer.Tokenize(text, kind, from, to);
        // Inside a string or comment nothing should pop up
        foreach (var t in all)
            if (t.Kind is TokenKind.String or TokenKind.Comment && caret > t.Start && (caret < t.End || (caret == t.End && (!t.Closed || (t.Kind == TokenKind.Comment && !t.Text.EndsWith("*/"))))))
                return new(caret, []);
        var tokens = all.Where(t => t.Kind != TokenKind.Comment).ToList();

        var before = tokens.Where(t => t.End <= caret || t.Start < caret).ToList();
        int replaceStart = caret;
        string prefix = "";
        if (before.Count > 0 && before[^1].End >= caret && before[^1].Kind is TokenKind.Word or TokenKind.QuotedIdentifier)
        {
            replaceStart = before[^1].Start;
            prefix = text[replaceStart..caret];
            before.RemoveAt(before.Count - 1);
        }
        else if (before.Count > 0 && before[^1].Kind == TokenKind.Number && before[^1].End == caret) return new(caret, []);
        bool open = prefix.Length > 0 && prefix[0] is '"' or '`' or '[';

        var refs = FindTables(tokens, lang, schema);
        var items = new List<CompletionItem>();
        string Q(string n) => open ? SqlText.Quote(kind, n) : SqlText.QuoteIfNeeded(kind, n);

        // alias.  -> columns of that table
        if (before.Count >= 2 && before[^1].IsSymbol('.') && before[^2].IsName)
        {
            var owner = before[^2].Name;
            var target = refs.FirstOrDefault(r => r.Handle.Equals(owner, StringComparison.OrdinalIgnoreCase))?.Name ?? owner;
            if (schema.Find(target) is { } table) AddColumns(table, null, 10);
            else if (owner.Equals(schema.Database, StringComparison.OrdinalIgnoreCase)) AddTables(10);
            return new(replaceStart, items);
        }

        var last = before.Count > 0 ? before[^1] : default;
        string clause = LastClause(before);

        bool wantsTable = last.Is("FROM") || last.Is("JOIN") || last.Is("INTO") || last.Is("UPDATE") || last.Is("TABLE") || last.Is("DESCRIBE") || last.Is("TRUNCATE")
            || (last.IsSymbol(',') && clause == "FROM");
        if (wantsTable)
        {
            if (last.Is("JOIN")) AddJoins();
            foreach (var cte in CteNames(tokens)) items.Add(new(cte, Q(cte), CompletionKind.Table, "Common table expression", 9));
            AddTables(8);
            if (last.Is("TABLE")) items.Add(new("IF EXISTS", "IF EXISTS ", CompletionKind.Keyword, "", 3));
            return new(replaceStart, items);
        }

        if (last.Is("AS"))
        {
            // CAST(x AS type) needs a type. Any other AS is followed by a name of the user's own.
            if (before.Any(t => t.Is("CAST"))) foreach (var t in lang.Types) items.Add(new(t, t, CompletionKind.Type, $"{lang.DisplayName} type", 9));
            return new(replaceStart, items);
        }
        bool newName = last.IsName && !(last.Kind == TokenKind.Word && lang.ReservedWords.Contains(last.Text)) && before.Count > 1
            && (before[^2].Is("FROM") || before[^2].Is("JOIN") || before[^2].Is("UPDATE") || (before[^2].IsSymbol(',') && clause == "FROM"));

        if (last.Is("ON")) AddOnConditions();

        bool wantsColumns = clause is "SELECT" or "ON" or "WHERE" or "GROUP" or "ORDER" or "HAVING" or "SET" or "USING" or "RETURNING"
            || (clause == "INTO" && ParenDepth(before) > 0);
        if (wantsColumns)
        {
            bool several = refs.Count > 1;
            foreach (var r in refs)
            {
                if (schema.Find(r.Name) is { } t) AddColumns(t, several && clause != "SET" && clause != "USING" && clause != "INTO" ? r.Handle : null, 7);
                if (several) items.Add(new(r.Handle, Q(r.Handle), CompletionKind.Alias, r.Alias is null ? "Table" : $"Alias for {r.Name}", 6));
            }
        }
        if (clause != "INTO")
        {
            foreach (var f in lang.Functions)
            {
                bool empty = f.Signature.EndsWith("()");
                items.Add(new(f.Name, empty ? f.Name + "()" : f.Name + "()", CompletionKind.Function, f.Signature + "\n" + f.Description, wantsColumns ? 4 : 1, empty ? 0 : 1));
            }
        }
        if (clause == "TABLE" || tokens.Any(t => t.Is("CAST")) || (tokens.Count > 0 && (tokens[0].Is("CREATE") || tokens[0].Is("ALTER"))))
            foreach (var t in lang.Types) items.Add(new(t, t, CompletionKind.Type, $"{lang.DisplayName} type", 5));
        foreach (var k in lang.Keywords) items.Add(new(k, k, CompletionKind.Keyword, "", statement is null || before.Count == 0 ? 8 : 3));
        if (before.Count == 0) AddSnippets();
        return new(replaceStart, items) { NewName = newName };

        void AddColumns(TableInfo t, string? qualifier, double priority)
        {
            foreach (var c in t.Columns)
            {
                var fk = t.ForeignKeys.FirstOrDefault(f => f.Columns.Contains(c.Name));
                var detail = $"{t.Name}.{c.Name}  {c.Type}{(c.IsPrimaryKey ? "  PRIMARY KEY" : "")}{(c.NotNull ? "  NOT NULL" : "")}{(fk is null ? "" : $"\nReferences {fk.RefTable}")}";
                items.Add(new(c.Name, (qualifier is null ? "" : Q(qualifier) + ".") + Q(c.Name), CompletionKind.Column, detail, priority));
            }
        }

        void AddTables(double priority)
        {
            foreach (var t in schema.Tables)
                items.Add(new(t.Name, Q(t.Name), t.IsView ? CompletionKind.View : CompletionKind.Table,
                    (t.IsView ? "View" : "Table") + "\n" + string.Join(", ", t.Columns.Take(12).Select(c => c.Name)) + (t.Columns.Count > 12 ? ", …" : ""), priority));
        }

        // JOIN  -> related tables with a ready ON condition, found through foreign keys
        void AddJoins()
        {
            var used = refs.Select(r => r.Handle).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var r in refs)
                foreach (var (other, pairs) in Relations(schema, r.Name))
                {
                    var alias = MakeAlias(other, used, lang);
                    var on = string.Join(" AND ", pairs.Select(p => $"{Q(alias)}.{Q(p.Theirs)} = {Q(r.Handle)}.{Q(p.Mine)}"));
                    var full = $"{Q(other)} {Q(alias)} ON {on}";
                    items.Add(new(full, full, CompletionKind.Join, "Join through foreign key", 10));
                }
        }

        void AddOnConditions()
        {
            if (refs.Count < 2) return;
            // The table being joined is the last one named before the caret
            var beforeRefs = FindTables(before, lang, schema);
            var current = beforeRefs.LastOrDefault();
            if (current is null) return;
            foreach (var r in beforeRefs.Where(r => r != current))
                foreach (var (other, pairs) in Relations(schema, r.Name))
                    if (other.Equals(current.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        var on = string.Join(" AND ", pairs.Select(p => $"{Q(current.Handle)}.{Q(p.Theirs)} = {Q(r.Handle)}.{Q(p.Mine)}"));
                        items.Add(new(on, on, CompletionKind.Join, "Foreign key", 10));
                    }
        }

        void AddSnippets()
        {
            void S(string label, string body, string detail) => items.Add(new(label, body, CompletionKind.Snippet, detail + "\n\n" + body, 9));
            S("sel", "SELECT *\nFROM ", "Select from a table");
            S("selw", "SELECT *\nFROM table_name\nWHERE column_name = ''\nLIMIT 100", "Select with a filter");
            S("selj", "SELECT a.*, b.*\nFROM table_a a\nINNER JOIN table_b b ON b.a_id = a.id", "Select with a join");
            S("cte", "WITH q AS (\n    SELECT *\n    FROM table_name\n)\nSELECT *\nFROM q", "Common table expression");
        }
    }

    /// <summary>Tables linked to this one by a foreign key, in either direction.</summary>
    public static IEnumerable<(string Other, List<(string Mine, string Theirs)> Pairs)> Relations(DatabaseSchema schema, string table)
    {
        if (schema.Find(table) is not { } me) yield break;
        foreach (var fk in me.ForeignKeys)
            if (fk.RefColumns.Count == fk.Columns.Count)
                yield return (fk.RefTable, fk.Columns.Zip(fk.RefColumns).Select(p => (p.First, p.Second)).ToList());
        foreach (var t in schema.Tables)
            foreach (var fk in t.ForeignKeys)
                if (fk.RefTable.Equals(me.Name, StringComparison.OrdinalIgnoreCase) && t != me && fk.RefColumns.Count == fk.Columns.Count)
                    yield return (t.Name, fk.RefColumns.Zip(fk.Columns).Select(p => (p.First, p.Second)).ToList());
    }

    public static string MakeAlias(string table, ICollection<string> used, SqlLanguage lang)
    {
        // order_items -> oi, OrderItems -> oi, orders -> o
        var letters = new List<char>();
        for (int i = 0; i < table.Length; i++)
            if (char.IsLetter(table[i]) && (i == 0 || !char.IsLetter(table[i - 1]) || (char.IsUpper(table[i]) && char.IsLower(table[i - 1]))))
                letters.Add(char.ToLowerInvariant(table[i]));
        var stem = letters.Count == 0 ? "t" : new string(letters.ToArray());
        var alias = stem;
        for (int i = 2; used.Contains(alias) || lang.ReservedWords.Contains(alias); i++) alias = stem + i;
        return alias;
    }

    static string LastClause(List<SqlToken> before)
    {
        int depth = 0;
        for (int i = before.Count - 1; i >= 0; i--)
        {
            if (before[i].IsSymbol(')')) depth++;
            else if (before[i].IsSymbol('(')) depth = Math.Max(0, depth - 1);
            else if (depth == 0 && before[i].Kind == TokenKind.Word && ClauseWords.Contains(before[i].Text)) return before[i].Text.ToUpperInvariant();
        }
        return "";
    }

    static int ParenDepth(List<SqlToken> t) => t.Count(x => x.IsSymbol('(')) - t.Count(x => x.IsSymbol(')'));

    static IEnumerable<string> CteNames(List<SqlToken> t)
    {
        if (t.Count == 0 || !t[0].Is("WITH")) yield break;
        for (int i = 1; i + 2 < t.Count; i++)
        {
            if (!t[i].IsName || !(t[i - 1].Is("WITH") || t[i - 1].Is("RECURSIVE") || t[i - 1].IsSymbol(','))) continue;
            if ((t[i + 1].Is("AS") && t[i + 2].IsSymbol('(')) || t[i + 1].IsSymbol('(')) yield return t[i].Name;
        }
    }

    public static List<TableRef> FindTables(List<SqlToken> t, SqlLanguage lang, DatabaseSchema schema)
    {
        var refs = new List<TableRef>();
        var ctes = CteNames(t).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < t.Count; i++)
        {
            if (!(t[i].Is("FROM") || t[i].Is("JOIN") || t[i].Is("UPDATE") || t[i].Is("INTO"))) continue;
            bool list = t[i].Is("FROM");
            int j = i + 1;
            while (j < t.Count)
            {
                if (!t[j].IsName || (t[j].Kind == TokenKind.Word && lang.ReservedWords.Contains(t[j].Text))) break;
                var name = t[j].Name;
                j++;
                if (j + 1 < t.Count && t[j].IsSymbol('.') && t[j + 1].IsName) { name = t[j + 1].Name; j += 2; }
                string? alias = null;
                if (j < t.Count && t[j].Is("AS")) j++;
                if (j < t.Count && t[j].IsName && !(t[j].Kind == TokenKind.Word && (lang.ReservedWords.Contains(t[j].Text) || ClauseWords.Contains(t[j].Text)))) alias = t[j++].Name;
                var r = new TableRef(name, alias, ctes.Contains(name));
                if (!refs.Contains(r)) refs.Add(r);
                if (list && j < t.Count && t[j].IsSymbol(',')) { j++; continue; }
                break;
            }
        }
        return refs;
    }
}
