using System.Text;
using System.Text.RegularExpressions;
using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Builder;

public enum JoinType { Inner, Left, Right, Full }

public sealed class BuilderTable
{
    public required TableInfo Table { get; init; }
    public required string Alias { get; set; }
}

public sealed class BuilderJoin
{
    public required BuilderTable Left { get; init; }
    public required string LeftColumn { get; init; }
    public required BuilderTable Right { get; init; }
    public required string RightColumn { get; init; }
    public JoinType Type { get; set; } = JoinType.Inner;
}

public sealed class BuilderField
{
    public required BuilderTable Table { get; init; }
    /// <summary>Column name, or * for all columns.</summary>
    public required string Column { get; init; }
    public bool Show { get; set; } = true;
    public string Alias { get; set; } = "";
    /// <summary>Empty, or COUNT, COUNT DISTINCT, SUM, AVG, MIN, MAX.</summary>
    public string Aggregate { get; set; } = "";
    /// <summary>Empty, ASC or DESC.</summary>
    public string Sort { get; set; } = "";
    public string Filter { get; set; } = "";
    /// <summary>Second filter, combined with OR.</summary>
    public string OrFilter { get; set; } = "";
}

public sealed class QueryModel(DbKind kind)
{
    public List<BuilderTable> Tables { get; } = [];
    public List<BuilderJoin> Joins { get; } = [];
    public List<BuilderField> Fields { get; } = [];
    public bool Distinct { get; set; }
    public int? Limit { get; set; } = 100;

    string Q(string n) => SqlText.QuoteIfNeeded(kind, n);

    public BuilderTable AddTable(TableInfo table, DatabaseSchema schema)
    {
        var used = Tables.Select(t => t.Alias).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var added = new BuilderTable { Table = table, Alias = Sql.CompletionEngine.MakeAlias(table.Name, used, Sql.SqlLanguage.For(kind)) };
        // Join every group of tables on the canvas that a foreign key links to. One join for each group,
        // because a second path between the same tables would remove rows without the user asking for it.
        var reached = new HashSet<BuilderTable>();
        foreach (var existing in Tables)
        {
            if (reached.Contains(existing)) continue;
            var link = Sql.CompletionEngine.Relations(schema, existing.Table.Name).FirstOrDefault(r => r.Other.Equals(table.Name, StringComparison.OrdinalIgnoreCase));
            if (link.Pairs is null) continue;
            reached.UnionWith(Connected(existing));
            foreach (var (mine, theirs) in link.Pairs)
                Joins.Add(new BuilderJoin { Left = existing, LeftColumn = mine, Right = added, RightColumn = theirs });
        }
        Tables.Add(added);
        return added;
    }

    HashSet<BuilderTable> Connected(BuilderTable start)
    {
        var found = new HashSet<BuilderTable> { start };
        var queue = new Queue<BuilderTable>(found);
        while (queue.TryDequeue(out var t))
            foreach (var j in Joins)
                if ((j.Left == t && found.Add(j.Right)) || (j.Right == t && found.Add(j.Left))) queue.Enqueue(j.Left == t ? j.Right : j.Left);
        return found;
    }

    public void RemoveTable(BuilderTable t)
    {
        Tables.Remove(t);
        Joins.RemoveAll(j => j.Left == t || j.Right == t);
        Fields.RemoveAll(f => f.Table == t);
    }

    public string ToSql()
    {
        if (Tables.Count == 0) return "";
        var sb = new StringBuilder("SELECT ");
        if (Distinct) sb.Append("DISTINCT ");
        var shown = Fields.Where(f => f.Show).ToList();
        sb.Append(shown.Count == 0 ? "*" : string.Join(",\n       ", shown.Select(f => Expr(f) + (f.Alias.Trim().Length > 0 && f.Column != "*" ? " AS " + Q(f.Alias.Trim()) : ""))));

        AppendFrom(sb);

        bool grouped = Fields.Any(f => f.Aggregate.Length > 0);
        AppendConditions(sb, "WHERE", Fields.Where(f => f.Aggregate.Length == 0).ToList());
        if (grouped)
        {
            var keys = Fields.Where(f => f.Aggregate.Length == 0 && f.Column != "*" && (f.Show || f.Sort.Length > 0)).Select(Expr).Distinct().ToList();
            if (keys.Count > 0) sb.Append("\nGROUP BY ").Append(string.Join(", ", keys));
            AppendConditions(sb, "HAVING", Fields.Where(f => f.Aggregate.Length > 0).ToList());
        }
        var sort = Fields.Where(f => f.Sort.Length > 0 && f.Column != "*").ToList();
        if (sort.Count > 0) sb.Append("\nORDER BY ").Append(string.Join(", ", sort.Select(f => Expr(f) + (f.Sort == "DESC" ? " DESC" : ""))));
        if (Limit is > 0) sb.Append("\nLIMIT ").Append(Limit);
        return sb.Append(';').ToString();
    }

    string Expr(BuilderField f)
    {
        var col = f.Column == "*" ? $"{Q(f.Table.Alias)}.*" : $"{Q(f.Table.Alias)}.{Q(f.Column)}";
        return f.Aggregate switch
        {
            "" => col,
            "COUNT DISTINCT" => $"COUNT(DISTINCT {col})",
            "COUNT" when f.Column == "*" => "COUNT(*)",
            var a => $"{a}({col})",
        };
    }

    void AppendFrom(StringBuilder sb)
    {
        string Name(BuilderTable t) => $"{Q(t.Table.Name)} {Q(t.Alias)}";
        sb.Append("\nFROM ").Append(Name(Tables[0]));
        var placed = new List<BuilderTable> { Tables[0] };
        var open = Joins.ToList();
        while (placed.Count < Tables.Count)
        {
            // Take the next table that a join connects to those already in the FROM clause
            var next = Tables.FirstOrDefault(t => !placed.Contains(t) && open.Any(j => (j.Left == t && placed.Contains(j.Right)) || (j.Right == t && placed.Contains(j.Left))));
            if (next is null)
            {
                next = Tables.First(t => !placed.Contains(t));
                sb.Append("\nCROSS JOIN ").Append(Name(next));
                placed.Add(next);
                continue;
            }
            var joins = open.Where(j => (j.Left == next && placed.Contains(j.Right)) || (j.Right == next && placed.Contains(j.Left))).ToList();
            open.RemoveAll(joins.Contains);
            var type = joins[0].Type;
            if (joins[0].Left == next) type = type switch { JoinType.Left => JoinType.Right, JoinType.Right => JoinType.Left, _ => type };
            sb.Append('\n').Append(type switch { JoinType.Left => "LEFT JOIN ", JoinType.Right => "RIGHT JOIN ", JoinType.Full => "FULL JOIN ", _ => "INNER JOIN " })
              .Append(Name(next)).Append(" ON ")
              .Append(string.Join(" AND ", joins.Select(j => $"{Q(j.Left.Alias)}.{Q(j.LeftColumn)} = {Q(j.Right.Alias)}.{Q(j.RightColumn)}")));
            placed.Add(next);
        }
    }

    void AppendConditions(StringBuilder sb, string word, List<BuilderField> fields)
    {
        string? Row(Func<BuilderField, string> pick)
        {
            var parts = fields.Where(f => f.Column != "*" || f.Aggregate == "COUNT").Where(f => pick(f).Trim().Length > 0).Select(f => $"{Expr(f)} {Condition(pick(f))}").ToList();
            return parts.Count == 0 ? null : string.Join("\n  AND ", parts);
        }
        string? a = Row(f => f.Filter), b = Row(f => f.OrFilter);
        if (a is null && b is null) return;
        sb.Append('\n').Append(word).Append(' ').Append(a != null && b != null ? $"({a})\n   OR ({b})" : a ?? b);
    }

    static readonly Regex Operator = new(@"^(=|<>|!=|<=|>=|<|>|(NOT\s+)?(LIKE|IN|BETWEEN|REGEXP|GLOB)\b|IS\b)", RegexOptions.IgnoreCase);

    /// <summary>Turns a typed filter into SQL. "&gt; 5" is used as written, "Oslo" becomes = 'Oslo'.</summary>
    public string Condition(string input)
    {
        input = input.Trim();
        if (input.Equals("NULL", StringComparison.OrdinalIgnoreCase)) return "IS NULL";
        if (input.Equals("NOT NULL", StringComparison.OrdinalIgnoreCase)) return "IS NOT NULL";
        var m = Operator.Match(input);
        if (!m.Success) return "= " + Value(input);
        // "LIKE A%" and "> 2026-01-01" also get their quotes
        var op = m.Value;
        var rest = input[op.Length..].Trim();
        bool simple = Regex.IsMatch(op, @"^(=|<>|!=|<=|>=|<|>|(NOT\s+)?(LIKE|REGEXP|GLOB))$", RegexOptions.IgnoreCase);
        return op.ToUpperInvariant() + (rest.Length == 0 ? "" : " " + (simple ? Value(rest) : rest));
    }

    string Value(string v)
    {
        if (v[0] is '\'' or '"' or '`' or '(' or ':' or '@') return v;
        if (Regex.IsMatch(v, @"^-?\d+(\.\d+)?$")) return v;
        // alias.column or function()
        if (Regex.IsMatch(v, @"^\w+\(.*\)$", RegexOptions.Singleline)) return v;
        var dot = v.Split('.');
        if (dot.Length == 2 && Tables.Any(t => t.Alias.Equals(dot[0], StringComparison.OrdinalIgnoreCase) && t.Table.Columns.Any(c => c.Name.Equals(dot[1], StringComparison.OrdinalIgnoreCase)))) return v;
        return SqlText.Literal(kind, v);
    }
}
