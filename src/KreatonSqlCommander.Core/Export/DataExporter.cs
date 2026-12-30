using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using KreatonSqlCommander.Core.Data;

namespace KreatonSqlCommander.Core.Export;

public enum ExportFormat { Csv, Tsv, Xlsx, Json, SqlInsert, Markdown, Html, Xml }

public sealed class ExportOptions
{
    public ExportFormat Format { get; set; }
    public char Delimiter { get; set; } = ',';
    public bool Header { get; set; } = true;
    public bool DecimalComma { get; set; }
    public bool Bom { get; set; } = true;
    public string NullText { get; set; } = "";
    public string TableName { get; set; } = "table_name";
    public DbKind Dialect { get; set; }
}

/// <summary>Columns and rows picked in a grid.</summary>
public sealed record ExportData(IReadOnlyList<ResultColumn> Columns, IReadOnlyList<object?[]> Rows);

public static class DataExporter
{
    public static string Extension(ExportFormat f) => f switch
    { ExportFormat.Csv => "csv", ExportFormat.Tsv => "tsv", ExportFormat.Xlsx => "xlsx", ExportFormat.Json => "json", ExportFormat.SqlInsert => "sql", ExportFormat.Markdown => "md", ExportFormat.Html => "html", _ => "xml" };

    public static void ToFile(string path, ExportData data, ExportOptions o)
    {
        // Write beside the target and then move, so a failed export does not destroy an existing file.
        var temp = path + ".tmp";
        try
        {
            if (o.Format == ExportFormat.Xlsx) { using var fs = File.Create(temp); WriteXlsx(fs, data, o); }
            else
            {
                bool bom = o.Bom && o.Format is ExportFormat.Csv or ExportFormat.Tsv;
                using var w = new StreamWriter(temp, false, new UTF8Encoding(bom));
                Write(w, data, o);
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static string ToText(ExportData data, ExportOptions o)
    {
        if (o.Format == ExportFormat.Xlsx) throw new InvalidOperationException("Excel files can only be saved to disk.");
        var w = new StringWriter(CultureInfo.InvariantCulture);
        Write(w, data, o);
        return w.ToString();
    }

    static bool IsNumber(object? v) => v is sbyte or byte or short or ushort or int or uint or long or ulong or decimal or float or double;

    static void Write(TextWriter w, ExportData d, ExportOptions o)
    {
        w.NewLine = o.Format is ExportFormat.Csv or ExportFormat.Tsv ? "\r\n" : "\n";
        string? Text(int c, object? v) => SqlText.Format(v, d.Columns[c].TypeName);
        switch (o.Format)
        {
            case ExportFormat.Csv or ExportFormat.Tsv:
            {
                char sep = o.Format == ExportFormat.Tsv ? '\t' : o.Delimiter;
                // An empty text is quoted, so it can be told apart from NULL
                string Field(string? s, bool isNull) => isNull ? o.NullText : s!.Length == 0 || s.AsSpan().IndexOfAny(sep, '"', '\n') >= 0 || s.Contains('\r') || s[0] == ' ' || s[^1] == ' ' ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
                if (o.Header) w.WriteLine(string.Join(sep, d.Columns.Select(c => Field(c.Name, false))));
                foreach (var row in d.Rows)
                    w.WriteLine(string.Join(sep, row.Select((v, c) =>
                    {
                        var s = Text(c, v);
                        if (o.DecimalComma && v is decimal or double or float) s = s!.Replace('.', ',');
                        return Field(s, v is null);
                    })));
                break;
            }
            case ExportFormat.Json:
            {
                var names = Unique(d.Columns.Select(c => c.Name));
                using var ms = new MemoryStream();
                using (var j = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                {
                    j.WriteStartArray();
                    foreach (var row in d.Rows)
                    {
                        j.WriteStartObject();
                        for (int c = 0; c < row.Length; c++)
                        {
                            j.WritePropertyName(names[c]);
                            switch (row[c])
                            {
                                case null: j.WriteNullValue(); break;
                                case bool b: j.WriteBooleanValue(b); break;
                                case double x when !double.IsFinite(x): j.WriteNullValue(); break;
                                case float x when !float.IsFinite(x): j.WriteNullValue(); break;
                                case byte[] b: j.WriteBase64StringValue(b); break;
                                case var v when IsNumber(v): j.WriteRawValue(JsonNumber(v!)); break;
                                default: j.WriteStringValue(Text(c, row[c])); break;
                            }
                        }
                        j.WriteEndObject();
                    }
                    j.WriteEndArray();
                }
                w.WriteLine(Encoding.UTF8.GetString(ms.ToArray()));
                break;
            }
            case ExportFormat.SqlInsert:
            {
                var head = $"INSERT INTO {SqlText.Quote(o.Dialect, o.TableName)} ({string.Join(", ", d.Columns.Select(c => SqlText.Quote(o.Dialect, c.Name)))}) VALUES";
                foreach (var chunk in d.Rows.Chunk(200))
                {
                    w.WriteLine(head);
                    for (int i = 0; i < chunk.Length; i++)
                        w.WriteLine("    (" + string.Join(", ", chunk[i].Select((v, c) => SqlText.Literal(o.Dialect, v, d.Columns[c].TypeName))) + (i == chunk.Length - 1 ? ");" : "),"));
                }
                break;
            }
            case ExportFormat.Markdown:
            {
                static string Md(string? s) => (s ?? "").Replace("\\", "\\\\").Replace("|", "\\|").Replace("\r\n", "<br>").Replace("\n", "<br>");
                w.WriteLine("| " + string.Join(" | ", d.Columns.Select(c => Md(c.Name))) + " |");
                w.WriteLine("|" + string.Concat(d.Columns.Select((_, c) => d.Rows.Any(r => r[c] != null) && d.Rows.All(r => r[c] is null || IsNumber(r[c])) ? " ---: |" : " --- |")));
                foreach (var row in d.Rows) w.WriteLine("| " + string.Join(" | ", row.Select((v, c) => v is null ? o.NullText : Md(Text(c, v)))) + " |");
                break;
            }
            case ExportFormat.Html:
                w.WriteLine("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>" + WebUtility.HtmlEncode(o.TableName) + "</title>\n<style>body{font:14px system-ui,sans-serif}table{border-collapse:collapse}th,td{border:1px solid #ccc;padding:4px 8px;text-align:left;vertical-align:top}th{background:#f2f2f2}.n{text-align:right}.null{color:#999}</style></head><body>\n<table>");
                w.WriteLine("<tr>" + string.Concat(d.Columns.Select(c => $"<th>{WebUtility.HtmlEncode(c.Name)}</th>")) + "</tr>");
                foreach (var row in d.Rows)
                    w.WriteLine("<tr>" + string.Concat(row.Select((v, c) => v is null ? $"<td class=\"null\">{WebUtility.HtmlEncode(o.NullText)}</td>" : $"<td{(IsNumber(v) ? " class=\"n\"" : "")}>{WebUtility.HtmlEncode(Text(c, v))}</td>")) + "</tr>");
                w.WriteLine("</table></body></html>");
                break;
            case ExportFormat.Xml:
            {
                using var x = XmlWriter.Create(w, new XmlWriterSettings { Indent = true, CheckCharacters = false, OmitXmlDeclaration = true });
                x.WriteStartElement("rows");
                foreach (var row in d.Rows)
                {
                    x.WriteStartElement("row");
                    for (int c = 0; c < row.Length; c++)
                    {
                        x.WriteStartElement("field");
                        x.WriteAttributeString("name", CleanXml(d.Columns[c].Name));
                        if (row[c] is null) x.WriteAttributeString("null", "true"); else x.WriteString(CleanXml(Text(c, row[c])!));
                        x.WriteEndElement();
                    }
                    x.WriteEndElement();
                }
                x.WriteEndElement();
                break;
            }
        }
    }

    static string JsonNumber(object v) => v is double d ? d.ToString("R", CultureInfo.InvariantCulture) : SqlText.Format(v)!;
    static string CleanXml(string s) => s.All(XmlConvert.IsXmlChar) ? s : new string(s.Where((c, i) => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)).ToArray());

    static List<string> Unique(IEnumerable<string> names)
    {
        var seen = new HashSet<string>();
        return names.Select(n => { var u = n; for (int i = 2; !seen.Add(u); i++) u = $"{n}_{i}"; return u; }).ToList();
    }

    /// <summary>A small but valid workbook: one sheet, bold header, frozen first row, real numbers.</summary>
    static void WriteXlsx(Stream stream, ExportData d, ExportOptions o)
    {
        if (d.Rows.Count >= 1048576) throw new InvalidOperationException("Excel holds at most 1,048,576 rows. Export to CSV instead.");
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        void Part(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml); }
        Part("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
        Part("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Part("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        Part("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
        Part("xl/styles.xml", "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><numFmts count=\"2\"><numFmt numFmtId=\"164\" formatCode=\"yyyy\\-mm\\-dd\"/><numFmt numFmtId=\"165\" formatCode=\"yyyy\\-mm\\-dd\\ hh:mm:ss\"/></numFmts><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border/></borders><cellStyleXfs count=\"1\"><xf/></cellStyleXfs><cellXfs count=\"4\"><xf/><xf fontId=\"1\" applyFont=\"1\"/><xf numFmtId=\"164\" applyNumberFormat=\"1\"/><xf numFmtId=\"165\" applyNumberFormat=\"1\"/></cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");
        using var s = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open(), new UTF8Encoding(false));
        s.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        if (o.Header) s.Write("<sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>");
        s.Write("<sheetData>");
        void Str(string text, int style)
        {
            text = CleanXml(text);
            if (text.Length > 32767) text = text[..32767];
            s.Write($"<c t=\"inlineStr\"{(style > 0 ? $" s=\"{style}\"" : "")}><is><t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(text)}</t></is></c>");
        }
        if (o.Header) { s.Write("<row>"); foreach (var c in d.Columns) Str(c.Name, 1); s.Write("</row>"); }
        foreach (var row in d.Rows)
        {
            s.Write("<row>");
            for (int c = 0; c < row.Length; c++)
            {
                var v = row[c];
                if (v is null) s.Write("<c/>");
                // Excel keeps 15 digits, so longer whole numbers are written as text
                else if (IsNumber(v) && !(v is long or ulong && Math.Abs(Convert.ToDouble(v)) >= 1e15) && !(v is double x && !double.IsFinite(x)) && !(v is float y && !float.IsFinite(y))) s.Write($"<c><v>{SqlText.Format(v)}</v></c>");
                else if (v is DateTime t && t.Year >= 1901) s.Write($"<c s=\"{(d.Columns[c].TypeName.Equals("DATE", StringComparison.OrdinalIgnoreCase) ? 2 : 3)}\"><v>{t.ToOADate().ToString("R", CultureInfo.InvariantCulture)}</v></c>");
                else Str(SqlText.Format(v, d.Columns[c].TypeName)!, 0);
            }
            s.Write("</row>");
        }
        s.Write("</sheetData></worksheet>");
    }
}
