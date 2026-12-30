using System.Globalization;

namespace KreatonSqlCommander.Core.Data;

/// <summary>Quoting, literals and display formatting. Everything is culture-invariant so output is valid SQL on any PC.</summary>
public static class SqlText
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Quote(DbKind kind, string identifier) => kind == DbKind.MariaDb
        ? "`" + identifier.Replace("`", "``") + "`"
        : "\"" + identifier.Replace("\"", "\"\"") + "\"";

    /// <summary>Quotes only when the name would not survive bare.</summary>
    public static string QuoteIfNeeded(DbKind kind, string identifier)
    {
        bool plain = identifier.Length > 0 && !char.IsAsciiDigit(identifier[0])
            && identifier.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            && !Sql.SqlLanguage.For(kind).ReservedWords.Contains(identifier);
        return plain ? identifier : Quote(kind, identifier);
    }

    /// <summary>Text shown in a grid or written to a file. Null stays null.</summary>
    public static string? Format(object? value, string typeName = "")
    {
        switch (value)
        {
            case null or DBNull: return null;
            case string s: return s;
            case byte[] b: return "0x" + Convert.ToHexString(b);
            case bool b: return b ? "1" : "0";
            case DateTime d:
                if (typeName.Equals("DATE", StringComparison.OrdinalIgnoreCase)) return d.ToString("yyyy-MM-dd", Inv);
                return d.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", Inv);
            case DateOnly d: return d.ToString("yyyy-MM-dd", Inv);
            case TimeSpan t:
            {
                // MariaDB TIME runs from -838:59:59 to 838:59:59
                var a = t.Duration();
                var text = $"{(t < TimeSpan.Zero ? "-" : "")}{(int)a.TotalHours:00}:{a.Minutes:00}:{a.Seconds:00}";
                long micro = a.Ticks % TimeSpan.TicksPerSecond / 10;
                return micro == 0 ? text : text + "." + micro.ToString("000000", Inv).TrimEnd('0');
            }
            case double d: return d.ToString("R", Inv);
            case float f: return f.ToString("R", Inv);
            case IFormattable f: return f.ToString(null, Inv);
            default: return value.ToString();
        }
    }

    public static string Literal(DbKind kind, object? value, string typeName = "")
    {
        switch (value)
        {
            case null or DBNull: return "NULL";
            case byte[] b: return "X'" + Convert.ToHexString(b) + "'";
            case bool b: return b ? "1" : "0";
            case double d when double.IsNaN(d): return "NULL";
            case double d when double.IsInfinity(d): return d > 0 ? "9e999" : "-9e999";
            case sbyte or byte or short or ushort or int or uint or long or ulong or decimal or double or float:
                return Format(value)!;
            default:
                var s = Format(value, typeName)!;
                if (kind == DbKind.MariaDb) s = s.Replace("\\", "\\\\");
                return "'" + s.Replace("'", "''") + "'";
        }
    }
}
