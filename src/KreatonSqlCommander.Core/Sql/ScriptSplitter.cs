using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Sql;

public sealed record ScriptStatement(string Text, int Start, int End, int Line)
{
    public string FirstWord { get; init; } = "";
}

/// <summary>
/// Splits a script into statements. Understands strings, comments, trigger and routine bodies
/// (BEGIN ... END) and the MariaDB client command DELIMITER.
/// </summary>
public static class ScriptSplitter
{
    static readonly HashSet<string> CompoundObjects = new(StringComparer.OrdinalIgnoreCase) { "TRIGGER", "PROCEDURE", "FUNCTION", "EVENT", "PACKAGE" };
    static readonly HashSet<string> BlockEnds = new(StringComparer.OrdinalIgnoreCase) { "IF", "LOOP", "WHILE", "REPEAT", "FOR" };

    public static List<ScriptStatement> Split(string sql, DbKind kind)
    {
        var result = new List<ScriptStatement>();
        string delimiter = ";";
        int pos = 0, start = -1, lastEnd = 0, depth = 0, words = 0, line = 1, lineOffset = 0;
        bool hasCode = false, isCreate = false, compound = false, headerOpen = true;
        string first = "";

        void Reset() { start = -1; depth = 0; words = 0; hasCode = isCreate = compound = false; headerOpen = true; first = ""; }
        void Emit()
        {
            if (hasCode)
            {
                for (; lineOffset < start; lineOffset++) if (sql[lineOffset] == '\n') line++;
                result.Add(new ScriptStatement(sql[start..lastEnd], start, lastEnd, line) { FirstWord = first.ToUpperInvariant() });
            }
            Reset();
        }

        while (true)
        {
            while (pos < sql.Length && char.IsWhiteSpace(sql[pos])) pos++;
            if (pos >= sql.Length) break;

            if (string.CompareOrdinal(sql, pos, delimiter, 0, delimiter.Length) == 0 && (delimiter != ";" || depth == 0))
            {
                pos += delimiter.Length;
                Emit();
                continue;
            }

            int before = pos;
            if (SqlLexer.Next(sql, ref pos, kind, delimiter) is not { } t) break;

            if (kind == DbKind.MariaDb && !hasCode && t.Is("DELIMITER"))
            {
                int eol = sql.IndexOf('\n', pos);
                if (eol < 0) eol = sql.Length;
                var d = sql[pos..eol].Trim();
                if (d.Length > 0) delimiter = d;
                pos = eol;
                Reset();
                continue;
            }

            if (start < 0) start = before;
            lastEnd = t.End;

            if (t.Kind == TokenKind.Comment)
            {
                // Dump files hide real statements in /*! ... */ comments
                if (kind == DbKind.MariaDb && (t.Text.StartsWith("/*!") || t.Text.StartsWith("/*M!"))) hasCode = true;
                continue;
            }
            hasCode = true;
            if (t.IsSymbol('(')) headerOpen = false;
            if (t.Kind != TokenKind.Word) continue;

            words++;
            if (words == 1) { first = t.Text; isCreate = t.Is("CREATE"); }
            if (words == 2 && first.Equals("BEGIN", StringComparison.OrdinalIgnoreCase) && t.Is("NOT")) { compound = true; depth = 1; }
            if (isCreate && headerOpen && words <= 12 && CompoundObjects.Contains(t.Text)) compound = true;
            if (isCreate && (t.Is("TABLE") || t.Is("VIEW") || t.Is("INDEX")) && !compound) headerOpen = false;

            if (!compound || (words == 1)) continue;
            if (t.Is("BEGIN") || t.Is("CASE"))
            {
                depth++;
            }
            else if (t.Is("END"))
            {
                int look = pos;
                var next = SqlLexer.Next(sql, ref look, kind, delimiter);
                if (next is { Kind: TokenKind.Word } w && BlockEnds.Contains(w.Text)) { pos = look; lastEnd = w.End; }
                else
                {
                    if (next is { } c && c.Is("CASE")) { pos = look; lastEnd = c.End; }
                    if (depth > 0) depth--;
                }
            }
        }
        Emit();
        return result;
    }

    /// <summary>The statement the caret is in, or the one just before it on the same line.</summary>
    public static ScriptStatement? AtOffset(string sql, int offset, DbKind kind)
    {
        ScriptStatement? previous = null;
        foreach (var s in Split(sql, kind))
        {
            if (offset < s.Start)
                return previous is not null && sql.IndexOf('\n', previous.End, offset - previous.End) < 0 ? previous : s;
            if (offset <= s.End) return s;
            previous = s;
        }
        return previous;
    }
}

public static class StatementGuard
{
    /// <summary>Returns a warning when a statement changes or removes a whole table.</summary>
    public static string? Check(ScriptStatement s, DbKind kind)
    {
        var tokens = SqlLexer.Tokenize(s.Text, kind).Where(t => t.Kind != TokenKind.Comment).ToList();
        if (tokens.Count == 0) return null;
        bool where = tokens.Any(t => t.Is("WHERE") || t.Is("LIMIT"));
        if (tokens[0].Is("DELETE") && !where) return $"Line {s.Line}: DELETE has no WHERE. It removes every row.";
        if (tokens[0].Is("UPDATE") && !where) return $"Line {s.Line}: UPDATE has no WHERE. It changes every row.";
        if (tokens[0].Is("DROP") && tokens.Count > 1 && !tokens[1].Is("TEMPORARY")) return $"Line {s.Line}: {Short(s.Text)}";
        if (tokens[0].Is("TRUNCATE")) return $"Line {s.Line}: {Short(s.Text)}";
        return null;
    }

    static string Short(string t)
    {
        t = string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length > 90 ? t[..90] + "…" : t;
    }
}
