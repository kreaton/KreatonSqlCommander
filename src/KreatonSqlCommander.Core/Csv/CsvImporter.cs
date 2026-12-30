using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Csv;

public enum CsvType { Integer, BigInt, Decimal, Double, Boolean, Date, DateTime, Time, Text }

public sealed class CsvColumn
{
    public required string SourceName { get; init; }
    public string Name { get; set; } = "";
    public CsvType Type { get; set; } = CsvType.Text;
    public bool Include { get; set; } = true;
    public bool Nullable { get; set; } = true;
    public int MaxLength { get; set; }
    public int IntegerDigits { get; set; }
    public int DecimalDigits { get; set; }
    /// <summary>Date format that fits every value in the column.</summary>
    public string? Format { get; set; }
    /// <summary>True when 03-04-2026 style dates could be read both ways.</summary>
    public bool AmbiguousDate { get; set; }
    public string Sample { get; set; } = "";
}

public sealed class CsvOptions
{
    public char Delimiter { get; set; } = ',';
    public bool HasHeader { get; set; } = true;
    public Encoding Encoding { get; set; } = Encoding.UTF8;
    /// <summary>1.234,56 instead of 1,234.56.</summary>
    public bool DecimalComma { get; set; }
    public bool EmptyAsNull { get; set; } = true;
}

public sealed class CsvAnalysis
{
    public required CsvOptions Options { get; init; }
    public List<CsvColumn> Columns { get; } = [];
    public List<string?[]> Preview { get; } = [];
    public long RowCount { get; set; }
    public int RaggedRows { get; set; }
}

public static class CsvImporter
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static CsvImporter() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    static readonly string[] DateFormats =
        ["yyyy-MM-dd", "yyyy/MM/dd", "yyyy.MM.dd", "yyyyMMdd", "d-M-yyyy", "d/M/yyyy", "d.M.yyyy", "M/d/yyyy", "M-d-yyyy", "d MMM yyyy", "MMM d, yyyy"];
    static readonly string[] TimeParts = ["H:mm", "H:mm:ss", "H:mm:ss.FFFFFFF", "h:mm tt", "h:mm:ss tt"];
    static readonly string[] IsoFormats =
        ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "yyyy-MM-ddTHH:mm:ssK", "yyyy-MM-ddTHH:mm:ss.FFFFFFFK"];
    static readonly string[] DateTimeFormats = [.. DateFormats.Where(f => f != "yyyyMMdd").SelectMany(d => TimeParts.Select(t => d + " " + t)), .. IsoFormats];
    static readonly string[] TimeFormats = ["H:mm", "H:mm:ss", "H:mm:ss.FFFFFFF"];
    static readonly HashSet<string> TrueWords = new(StringComparer.OrdinalIgnoreCase) { "true", "yes", "ja", "sand" };
    static readonly HashSet<string> FalseWords = new(StringComparer.OrdinalIgnoreCase) { "false", "no", "nej", "falsk" };

    public static Encoding DetectEncoding(string path)
    {
        using var f = File.OpenRead(path);
        var buffer = new byte[Math.Min(f.Length, 1 << 20)];
        f.ReadExactly(buffer);
        if (buffer.AsSpan().StartsWith((byte[])[0xEF, 0xBB, 0xBF])) return Encoding.UTF8;
        if (buffer.AsSpan().StartsWith((byte[])[0xFF, 0xFE])) return Encoding.Unicode;
        if (buffer.AsSpan().StartsWith((byte[])[0xFE, 0xFF])) return Encoding.BigEndianUnicode;
        // Strict decode of the sample. The cut at 1 MB may split a character, so flush only at the real end.
        var strict = new UTF8Encoding(false, true).GetDecoder();
        try { strict.GetCharCount(buffer, 0, buffer.Length, flush: buffer.Length == f.Length); return new UTF8Encoding(false); }
        catch (DecoderFallbackException) { return Encoding.GetEncoding(1252); }
    }

    public static CsvOptions DetectOptions(string path)
    {
        var o = new CsvOptions { Encoding = DetectEncoding(path) };
        double best = -1;
        foreach (char d in new[] { ',', ';', '\t', '|' })
        {
            using var r = Open(path, o.Encoding, d);
            var counts = new List<int>();
            while (counts.Count < 50 && r.ReadRecord() is { } rec) counts.Add(rec.Count);
            if (counts.Count == 0) break;
            var mode = counts.GroupBy(c => c).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First();
            double score = mode.Key == 1 ? 0 : (double)mode.Count() / counts.Count * 100 + Math.Min(mode.Key, 50) / 10.0;
            if (score > best) { best = score; o.Delimiter = d; }
        }

        using var again = Open(path, o.Encoding, o.Delimiter);
        var rows = new List<List<string?>>();
        while (rows.Count < 200 && again.ReadRecord() is { } rec) rows.Add(rec);
        o.HasHeader = LooksLikeHeader(rows);
        int comma = 0, dot = 0;
        foreach (var v in rows.Skip(o.HasHeader ? 1 : 0).SelectMany(r => r).OfType<string>())
        {
            var t = v.Trim();
            // 1,234 alone says nothing: it may be a thousands separator or a decimal comma
            if (Regex.IsMatch(t, @"^-?(\d+|\d{1,3}(\.\d{3})+),(\d{1,2}|\d{4,})$") || Regex.IsMatch(t, @"^-?\d{1,3}(\.\d{3})+,\d+$")) comma++;
            else if (Regex.IsMatch(t, @"^-?(\d+|\d{1,3}(,\d{3})+)\.(\d{1,2}|\d{4,})$") || Regex.IsMatch(t, @"^-?\d{1,3}(,\d{3})+\.\d+$")) dot++;
        }
        o.DecimalComma = comma > dot || (comma == dot && comma == 0 && o.Delimiter == ';');
        return o;
    }

    static bool LooksLikeHeader(List<List<string?>> rows)
    {
        if (rows.Count == 0) return true;
        var first = rows[0];
        if (first.Any(string.IsNullOrWhiteSpace)) return rows.Count > 1 && first.Any(f => !string.IsNullOrWhiteSpace(f)) && !first.Any(f => f is not null && char.IsAsciiDigit(f.Trim().FirstOrDefault()));
        return !first.Any(f => Regex.IsMatch(f!.Trim(), @"^-?[\d.,:/\-\s]+$"));
    }

    static CsvReader Open(string path, Encoding e, char delimiter) =>
        new(new StreamReader(path, e, detectEncodingFromByteOrderMarks: true), delimiter);

    sealed class Probe
    {
        public bool Any, CanInt = true, CanNumber = true, CanBool = true, CanTime = true, Big, HasNull, TooPrecise;
        public List<string>? Dates = [.. DateFormats], DateTimes = [.. DateTimeFormats];
        public int MaxLength, IntDigits, DecDigits;
        public string Sample = "";
    }

    /// <summary>Reads the whole file, so a type is only chosen when every single value fits it.</summary>
    public static CsvAnalysis Analyze(string path, CsvOptions options, CancellationToken ct = default)
    {
        var a = new CsvAnalysis { Options = options };
        using var r = Open(path, options.Encoding, options.Delimiter);
        List<string?>? header = options.HasHeader ? r.ReadRecord() : null;
        var probes = new List<Probe>();
        for (int i = 0; i < (header?.Count ?? 0); i++) probes.Add(new());
        while (r.ReadRecord() is { } rec)
        {
            ct.ThrowIfCancellationRequested();
            if (probes.Count > 0 && rec.Count != probes.Count) a.RaggedRows++;
            while (probes.Count < rec.Count) probes.Add(new() { HasNull = a.RowCount > 0 });
            for (int i = 0; i < probes.Count; i++) Inspect(probes[i], i < rec.Count ? rec[i] : null, options);
            if (a.Preview.Count < 100) a.Preview.Add([.. rec]);
            a.RowCount++;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < probes.Count; i++)
        {
            var p = probes[i];
            var source = header is not null && i < header.Count && !string.IsNullOrWhiteSpace(header[i]) ? header[i]!.Trim() : $"column{i + 1}";
            var stem = CleanName(source, $"column{i + 1}");
            var name = stem;
            for (int n = 2; !names.Add(name); n++) name = $"{stem}_{n}";
            var c = new CsvColumn { SourceName = source, Name = name, MaxLength = p.MaxLength, IntegerDigits = p.IntDigits, DecimalDigits = p.DecDigits, Nullable = p.HasNull || !p.Any, Sample = p.Sample };
            (c.Type, c.Format) = Decide(p);
            if (c.Format is not null) c.AmbiguousDate = (p.Dates is { Count: > 1 } d && d.Contains("d/M/yyyy") && d.Contains("M/d/yyyy")) || (p.Dates is { Count: > 1 } e && e.Contains("d-M-yyyy") && e.Contains("M-d-yyyy"))
                || (c.Type == CsvType.DateTime && p.DateTimes!.Any(f => f.StartsWith("d")) && p.DateTimes!.Any(f => f.StartsWith("M/") || f.StartsWith("M-")));
            a.Columns.Add(c);
        }
        return a;
    }

    static void Inspect(Probe p, string? raw, CsvOptions o)
    {
        if (raw is null || (o.EmptyAsNull && raw.Length == 0)) { p.HasNull = true; return; }
        p.MaxLength = Math.Max(p.MaxLength, raw.Length);
        var v = raw.Trim();
        if (v.Length == 0) { p.CanInt = p.CanNumber = p.CanBool = p.CanTime = false; p.Dates = p.DateTimes = null; p.Any = true; return; }
        if (!p.Any) p.Sample = raw.Length > 60 ? raw[..60] + "…" : raw;
        p.Any = true;

        // 007 or +45... must stay text, or the zeros and the plus sign are lost
        bool keepsText = Regex.IsMatch(v, @"^-?0\d") || v[0] == '+';
        if (p.CanInt)
        {
            if (!keepsText && Regex.IsMatch(v, @"^-?\d+$") && long.TryParse(v, NumberStyles.AllowLeadingSign, Inv, out var l)) { if (l is > int.MaxValue or < int.MinValue) p.Big = true; }
            else p.CanInt = false;
        }
        if (p.CanNumber)
        {
            if (!keepsText && TryNumber(v, o.DecimalComma, out var text))
            {
                var parts = text.TrimStart('-').Split('.');
                if (text.Contains('e', StringComparison.OrdinalIgnoreCase)) p.TooPrecise = true;
                else
                {
                    p.IntDigits = Math.Max(p.IntDigits, parts[0].Length);
                    if (parts.Length > 1) p.DecDigits = Math.Max(p.DecDigits, parts[1].Length);
                }
            }
            else p.CanNumber = false;
        }
        if (p.CanBool && !TrueWords.Contains(v) && !FalseWords.Contains(v)) p.CanBool = false;
        if (p.CanTime && !TimeOnly.TryParseExact(v, TimeFormats, Inv, DateTimeStyles.None, out _)) p.CanTime = false;
        Narrow(ref p.Dates, v);
        Narrow(ref p.DateTimes, v);

        static void Narrow(ref List<string>? formats, string v)
        {
            if (formats is null) return;
            formats.RemoveAll(f => !ParseDate(v, f, out _));
            if (formats.Count == 0) formats = null;
        }
    }

    static bool ParseDate(string v, string format, out DateTime d)
    {
        // Cheap length test first: most formats fail here
        if (v.Length < 6 || v.Length > 40) { d = default; return false; }
        // Time zones are converted to UTC, everything else is kept as written
        return DateTime.TryParseExact(v, format, Inv, DateTimeStyles.AdjustToUniversal, out d) && d.Year is >= 1000 and <= 9999;
    }

    static (CsvType, string?) Decide(Probe p)
    {
        if (!p.Any) return (CsvType.Text, null);
        // yyyyMMdd looks like a number. Only take it as a date when every value is a likely date.
        if (p.Dates is { } dates && !(dates.Count == 1 && dates[0] == "yyyyMMdd" && p.CanInt && !SampleIsRecentDate(p.Sample))) return (CsvType.Date, dates[0]);
        if (p.CanInt) return (p.Big ? CsvType.BigInt : CsvType.Integer, null);
        if (p.CanNumber) return (p.TooPrecise || p.IntDigits + p.DecDigits > 30 || p.DecDigits > 10 ? CsvType.Double : CsvType.Decimal, null);
        if (p.CanBool) return (CsvType.Boolean, null);
        if (p.DateTimes is not null) return (CsvType.DateTime, p.DateTimes[0]);
        if (p.CanTime) return (CsvType.Time, null);
        return (CsvType.Text, null);
    }

    static bool SampleIsRecentDate(string s) => DateTime.TryParseExact(s.Trim(), "yyyyMMdd", Inv, DateTimeStyles.None, out var d) && d.Year is >= 1900 and <= 2100;

    /// <summary>Normalises a number to invariant form. Thousands separators must sit in the right place.</summary>
    public static bool TryNumber(string v, bool decimalComma, out string normal)
    {
        normal = v;
        char dec = decimalComma ? ',' : '.', group = decimalComma ? '.' : ',';
        int e = v.IndexOfAny(['e', 'E']);
        var mantissa = e > 0 ? v[..e] : v;
        if (!Regex.IsMatch(mantissa, $@"^-?(\d+|\d{{1,3}}(\{group}\d{{3}})+)?(\{dec}\d+)?$") || !mantissa.Any(char.IsAsciiDigit)) return false;
        if (e > 0 && !Regex.IsMatch(v[e..], @"^[eE][+-]?\d{1,3}$")) return false;
        normal = v.Replace(group.ToString(), "").Replace(dec, '.');
        if (normal.StartsWith("-.")) normal = "-0" + normal[1..]; else if (normal[0] == '.') normal = "0" + normal;
        return true;
    }

    public static string CleanName(string source, string fallback)
    {
        var s = Regex.Replace(source.Trim(), @"[^\p{L}\p{Nd}_]+", "_").Trim('_');
        if (s.Length == 0) return fallback;
        if (char.IsDigit(s[0])) s = "_" + s;
        return s.Length > 60 ? s[..60] : s;
    }

    public static string SqlType(CsvColumn c, DbKind kind) => kind == DbKind.Sqlite
        ? c.Type switch
        {
            CsvType.Integer or CsvType.BigInt => "INTEGER",
            CsvType.Decimal or CsvType.Double => "REAL",
            CsvType.Boolean => "BOOLEAN",
            CsvType.Date => "DATE",
            CsvType.DateTime => "DATETIME",
            CsvType.Time => "TIME",
            _ => "TEXT",
        }
        : c.Type switch
        {
            CsvType.Integer => "INT",
            CsvType.BigInt => "BIGINT",
            CsvType.Decimal => $"DECIMAL({Math.Clamp(c.IntegerDigits + c.DecimalDigits + 2, 10, 65)},{Math.Clamp(c.DecimalDigits, 0, 30)})",
            CsvType.Double => "DOUBLE",
            CsvType.Boolean => "BOOLEAN",
            CsvType.Date => "DATE",
            CsvType.DateTime => "DATETIME(6)",
            CsvType.Time => "TIME(6)",
            _ => c.MaxLength <= 255 ? $"VARCHAR({Math.Max(50, (c.MaxLength + 49) / 50 * 50)})" : c.MaxLength <= 16000 ? "TEXT" : "LONGTEXT",
        };

    public static string CreateTableSql(DbKind kind, string table, IEnumerable<CsvColumn> columns, string? idColumn)
    {
        var lines = new List<string>();
        if (idColumn != null) lines.Add(kind == DbKind.Sqlite ? $"{SqlText.Quote(kind, idColumn)} INTEGER PRIMARY KEY" : $"{SqlText.Quote(kind, idColumn)} BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY");
        lines.AddRange(columns.Where(c => c.Include).Select(c => $"{SqlText.Quote(kind, c.Name)} {SqlType(c, kind)}{(c.Nullable ? "" : " NOT NULL")}"));
        return $"CREATE TABLE {SqlText.Quote(kind, table)} (\n    {string.Join(",\n    ", lines)}\n){(kind == DbKind.MariaDb ? " DEFAULT CHARSET=utf8mb4" : "")}";
    }

    public static object ConvertValue(CsvColumn c, string? raw, CsvOptions o, DbKind kind)
    {
        if (raw is null || (raw.Length == 0 && (o.EmptyAsNull || c.Type != CsvType.Text))) return DBNull.Value;
        var v = raw.Trim();
        switch (c.Type)
        {
            case CsvType.Text: return raw;
            case CsvType.Integer or CsvType.BigInt: return long.Parse(v, NumberStyles.AllowLeadingSign, Inv);
            case CsvType.Decimal or CsvType.Double:
                if (!TryNumber(v, o.DecimalComma, out var n)) throw new FormatException($"'{raw}' is not a number.");
                return c.Type == CsvType.Double || kind == DbKind.Sqlite ? double.Parse(n, Inv) : decimal.Parse(n, NumberStyles.Float, Inv);
            case CsvType.Boolean:
                if (TrueWords.Contains(v) || v == "1") return 1L;
                if (FalseWords.Contains(v) || v == "0") return 0L;
                throw new FormatException($"'{raw}' is not true or false.");
            case CsvType.Date:
                if (c.Format is not null && ParseDate(v, c.Format, out var d) || AnyDate(v, DateFormats, out d)) return d.ToString("yyyy-MM-dd", Inv);
                throw new FormatException($"'{raw}' is not a date.");
            case CsvType.DateTime:
                if (c.Format is not null && ParseDate(v, c.Format, out d) || AnyDate(v, DateTimeFormats, out d) || AnyDate(v, DateFormats, out d)) return d.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", Inv);
                throw new FormatException($"'{raw}' is not a date and time.");
            case CsvType.Time:
                if (TimeOnly.TryParseExact(v, TimeFormats, Inv, DateTimeStyles.None, out var t)) return t.ToString("HH:mm:ss.FFFFFF", Inv);
                throw new FormatException($"'{raw}' is not a time.");
            default: return raw;
        }
        static bool AnyDate(string v, string[] formats, out DateTime d)
        {
            foreach (var f in formats) if (ParseDate(v, f, out d)) return true;
            d = default; return false;
        }
    }

    /// <summary>Creates the table and loads the file. If anything fails, the new table is removed again.</summary>
    public static Task<long> ImportAsync(DbSession session, string path, CsvAnalysis a, string table, string? idColumn, IProgress<long>? progress = null, CancellationToken ct = default) => session.UseAsync(async conn =>
    {
        var kind = session.Kind;
        var picked = a.Columns.Select((c, i) => (c, i)).Where(x => x.c.Include).ToList();
        if (picked.Count == 0) throw new InvalidOperationException("Select at least one column.");
        async Task Run(string sql, DbTransaction? t = null)
        {
            await using var cmd = conn.CreateCommand();
            cmd.Transaction = t; cmd.CommandText = sql; cmd.CommandTimeout = 0;
            await cmd.ExecuteNonQueryAsync(CancellationToken.None);
        }

        long count = 0;
        bool created = false;
        // CREATE TABLE ends a transaction in MariaDB, so it runs first and is undone by hand.
        if (kind == DbKind.MariaDb) { await Run(CreateTableSql(kind, table, a.Columns, idColumn)); created = true; }
        try
        {
            await using var tx = await conn.BeginTransactionAsync(ct);
            if (kind == DbKind.Sqlite) await Run(CreateTableSql(kind, table, a.Columns, idColumn), tx);

            int batchSize = Math.Clamp(900 / picked.Count, 1, 500);
            var head = $"INSERT INTO {SqlText.Quote(kind, table)} ({string.Join(", ", picked.Select(x => SqlText.Quote(kind, x.c.Name)))}) VALUES ";
            await using var full = conn.CreateCommand();
            full.Transaction = tx; full.CommandTimeout = 0;
            var batch = new List<object[]>(batchSize);

            async Task Flush(DbCommand cmd)
            {
                if (batch.Count == 0) return;
                if (cmd.Parameters.Count != batch.Count * picked.Count)
                {
                    cmd.Parameters.Clear();
                    var sb = new StringBuilder(head);
                    for (int i = 0, n = 0; i < batch.Count; i++)
                    {
                        sb.Append(i == 0 ? "(" : ",(");
                        for (int j = 0; j < picked.Count; j++, n++)
                        {
                            sb.Append(j == 0 ? "@p" : ",@p").Append(n);
                            var p = cmd.CreateParameter(); p.ParameterName = "@p" + n; cmd.Parameters.Add(p);
                        }
                        sb.Append(')');
                    }
                    cmd.CommandText = sb.ToString();
                }
                int k = 0;
                foreach (var row in batch) foreach (var v in row) cmd.Parameters[k++].Value = v;
                await cmd.ExecuteNonQueryAsync(ct);
                count += batch.Count;
                progress?.Report(count);
                batch.Clear();
            }

            using var r = Open(path, a.Options.Encoding, a.Options.Delimiter);
            if (a.Options.HasHeader) r.ReadRecord();
            while (r.ReadRecord() is { } rec)
            {
                ct.ThrowIfCancellationRequested();
                var row = new object[picked.Count];
                for (int j = 0; j < row.Length; j++)
                {
                    var (c, i) = picked[j];
                    try { row[j] = ConvertValue(c, i < rec.Count ? rec[i] : null, a.Options, kind); }
                    catch (Exception e) when (e is FormatException or OverflowException)
                    { throw new FormatException($"Line {r.Line}, column {c.Name}: {e.Message} Choose the type Text for this column to import it as written.", e); }
                }
                batch.Add(row);
                if (batch.Count == batchSize) await Flush(full);
            }
            await using var tail = conn.CreateCommand();
            tail.Transaction = tx; tail.CommandTimeout = 0;
            await Flush(tail);
            await tx.CommitAsync(CancellationToken.None);
            return count;
        }
        catch
        {
            if (created) await Run($"DROP TABLE IF EXISTS {SqlText.Quote(kind, table)}");
            throw;
        }
    }, ct);
}
