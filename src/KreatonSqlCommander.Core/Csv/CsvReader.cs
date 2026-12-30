using System.Text;

namespace KreatonSqlCommander.Core.Csv;

/// <summary>Streaming RFC 4180 reader. Handles quoted fields, doubled quotes and line breaks inside quotes.</summary>
public sealed class CsvReader(TextReader reader, char delimiter, char quote = '"') : IDisposable
{
    readonly char[] _buffer = new char[32 * 1024];
    int _pos, _len;
    /// <summary>Line in the file where the last record started.</summary>
    public int Line { get; private set; }
    int _line = 1;

    int Peek()
    {
        if (_pos >= _len) { _len = reader.Read(_buffer, 0, _buffer.Length); _pos = 0; if (_len == 0) return -1; }
        return _buffer[_pos];
    }
    int Read() { int c = Peek(); if (c >= 0) _pos++; if (c == '\n') _line++; return c; }

    /// <summary>The next record. A field is null when it is empty and not quoted.</summary>
    public List<string?>? ReadRecord()
    {
        while (true)
        {
            if (Peek() < 0) return null;
            Line = _line;
            var fields = new List<string?>();
            var sb = new StringBuilder();
            bool quoted = false, inside = false;
            while (true)
            {
                int c = Read();
                if (inside)
                {
                    if (c < 0) { inside = false; }
                    else if (c == quote)
                    {
                        if (Peek() == quote) { sb.Append(quote); Read(); } else inside = false;
                        continue;
                    }
                    else { sb.Append((char)c); continue; }
                }
                if (c == quote && sb.Length == 0 && !quoted) { quoted = inside = true; continue; }
                if (c == delimiter || c < 0 || c is '\n' or '\r')
                {
                    fields.Add(sb.Length == 0 && !quoted ? null : sb.ToString());
                    sb.Clear();
                    quoted = false;
                    if (c == delimiter) continue;
                    if (c == '\r' && Peek() == '\n') Read();
                    break;
                }
                sb.Append((char)c);
            }
            if (fields.Count == 1 && fields[0] is null) continue; // blank line
            return fields;
        }
    }

    public void Dispose() => reader.Dispose();
}
