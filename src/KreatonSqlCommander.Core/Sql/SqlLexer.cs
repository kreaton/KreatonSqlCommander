using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Sql;

public enum TokenKind { Word, QuotedIdentifier, String, Number, Comment, Symbol }

public readonly record struct SqlToken(TokenKind Kind, int Start, int Length, string Text, bool Closed = true)
{
    public int End => Start + Length;
    public bool Is(string word) => Kind == TokenKind.Word && string.Equals(Text, word, StringComparison.OrdinalIgnoreCase);
    public bool IsSymbol(char c) => Kind == TokenKind.Symbol && Text is { Length: 1 } && Text[0] == c;
    public bool IsName => Kind is TokenKind.Word or TokenKind.QuotedIdentifier;

    /// <summary>The identifier without its quotes.</summary>
    public string Name
    {
        get
        {
            if (Kind != TokenKind.QuotedIdentifier) return Text;
            var inner = Closed && Text.Length >= 2 ? Text[1..^1] : Text[1..];
            return Text[0] == '[' ? inner : inner.Replace(new string(Text[0], 2), Text[0].ToString());
        }
    }
}

public static class SqlLexer
{
    /// <summary>Reads the token at <paramref name="pos"/> after skipping white space. Returns null at the end of the text.</summary>
    public static SqlToken? Next(string s, ref int position, DbKind kind, string? delimiter = null)
    {
        var token = Read(s, position, kind, delimiter);
        position = token?.End ?? s.Length;
        return token;
    }

    /// <summary>All tokens between two offsets.</summary>
    public static List<SqlToken> Tokenize(string s, DbKind kind, int from = 0, int? to = null)
    {
        var list = new List<SqlToken>();
        if (to is { } limit && limit < s.Length) s = s[..limit];
        int pos = from;
        while (Next(s, ref pos, kind) is { } t) list.Add(t);
        return list;
    }

    static SqlToken? Read(string s, int pos, DbKind kind, string? delimiter)
    {
        while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
        if (pos >= s.Length) return null;
        int start = pos;
        char c = s[pos];
        char n = pos + 1 < s.Length ? s[pos + 1] : '\0';
        bool maria = kind == DbKind.MariaDb;

        bool dash = c == '-' && n == '-' && (!maria || pos + 2 >= s.Length || char.IsWhiteSpace(s[pos + 2]));
        if (dash || (maria && c == '#'))
        {
            while (pos < s.Length && s[pos] != '\n') pos++;
            return Make(TokenKind.Comment, false);
        }
        if (c == '/' && n == '*')
        {
            int end = s.IndexOf("*/", pos + 2, StringComparison.Ordinal);
            pos = end < 0 ? s.Length : end + 2;
            return Make(TokenKind.Comment, end >= 0);
        }
        if (c is '\'' or '"' or '`')
        {
            bool closed = false;
            pos++;
            while (pos < s.Length)
            {
                if (maria && s[pos] == '\\' && c != '`') { pos = Math.Min(pos + 2, s.Length); continue; }
                if (s[pos] == c)
                {
                    if (pos + 1 < s.Length && s[pos + 1] == c) { pos += 2; continue; }
                    pos++; closed = true; break;
                }
                pos++;
            }
            bool isString = c == '\'' || (maria && c == '"');
            return Make(isString ? TokenKind.String : TokenKind.QuotedIdentifier, closed);
        }
        if (c == '[' && !maria)
        {
            int end = s.IndexOf(']', pos);
            pos = end < 0 ? s.Length : end + 1;
            return Make(TokenKind.QuotedIdentifier, end >= 0);
        }
        if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(n)))
        {
            while (pos < s.Length && (char.IsLetterOrDigit(s[pos]) || s[pos] == '.'
                   || (s[pos] is '+' or '-' && s[pos - 1] is 'e' or 'E' && !s.AsSpan(start).StartsWith("0x")))
                   && !AtDelimiter()) pos++;
            if (pos == start) pos++;
            return Make(TokenKind.Number);
        }
        if (IsWordStart(c))
        {
            pos++;
            while (pos < s.Length && IsWordPart(s[pos]) && !AtDelimiter()) pos++;
            return Make(TokenKind.Word);
        }
        pos++;
        return Make(TokenKind.Symbol);

        bool AtDelimiter() => delimiter is { Length: > 0 } && string.CompareOrdinal(s, pos, delimiter, 0, delimiter.Length) == 0;

        SqlToken Make(TokenKind k, bool closed = true) => new(k, start, pos - start, s[start..pos], closed);
    }

    static bool IsWordStart(char c) => char.IsLetter(c) || c is '_' or '@' or '$' or ':';
    static bool IsWordPart(char c) => char.IsLetterOrDigit(c) || c is '_' or '$' or '@';
}
