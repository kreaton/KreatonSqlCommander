using System.Text;
using System.Text.RegularExpressions;
using KreatonSqlCommander.Core.Ai;
using KreatonSqlCommander.Core.Builder;
using KreatonSqlCommander.Core.Csv;
using KreatonSqlCommander.Core.Data;
using KreatonSqlCommander.Core.Export;
using KreatonSqlCommander.Core.Sql;
using Xunit;

namespace KreatonSqlCommander.Tests;

/// <summary>
/// SQLite tests always run. MariaDB tests run when KREATON_TEST_MARIADB is set to host;port;user;password.
/// The account must be allowed to create databases.
/// </summary>
public class CoreTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kreaton").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static string Content(string kind, DbKind db) => Path.Combine(AppContext.BaseDirectory, kind, db == DbKind.Sqlite ? "sqlite" : "mariadb");
    static string? Maria => Environment.GetEnvironmentVariable("KREATON_TEST_MARIADB");
    public static IEnumerable<object[]> Kinds() { yield return [DbKind.Sqlite]; if (Maria != null) yield return [DbKind.MariaDb]; }

    async Task<DbSession> SampleAsync(DbKind kind)
    {
        ConnectionProfile p;
        if (kind == DbKind.Sqlite)
        {
            p = new() { Kind = kind, FilePath = Path.Combine(_dir, Guid.NewGuid() + ".db") };
            DbSession.CreateSqliteFile(p.FilePath);
        }
        else
        {
            var a = Maria!.Split(';');
            p = new() { Kind = kind, Host = a[0], Port = uint.Parse(a[1]), User = a[2], Password = a[3], SslMode = "Preferred" };
        }
        var s = await DbSession.OpenAsync(p);
        if (kind == DbKind.MariaDb) await Ok(s, "DROP DATABASE IF EXISTS kreaton_sample");
        await Ok(s, File.ReadAllText(Path.Combine(Content("Samples", kind), "00 Create sample database.sql")));
        return s;
    }

    static async Task<List<StatementResult>> Ok(DbSession s, string sql, int max = 10000)
    {
        var r = await s.ExecuteAsync(sql, max);
        var bad = r.FirstOrDefault(x => x.Error != null);
        Assert.True(bad is null, $"{bad?.Error}\n{bad?.Sql}");
        return r;
    }

    // ---- scripts

    [Fact]
    public void Splitter_handles_strings_comments_triggers_and_delimiter()
    {
        var a = ScriptSplitter.Split("SELECT ';' ; -- x;y\nSELECT 2 /* ; */;;\n-- only a comment\n", DbKind.Sqlite);
        Assert.Equal(["SELECT ';'", "-- x;y\nSELECT 2 /* ; */"], a.Select(x => x.Text));
        Assert.Equal("SELECT", a[1].FirstWord);

        var trigger = "CREATE TRIGGER t AFTER INSERT ON a BEGIN UPDATE a SET x = CASE WHEN x THEN 1 ELSE 2 END; DELETE FROM b; END";
        Assert.Equal([trigger, "SELECT 1"], ScriptSplitter.Split(trigger + "; SELECT 1", DbKind.Sqlite).Select(x => x.Text));

        var proc = "CREATE OR REPLACE PROCEDURE p() BEGIN IF 1 THEN SELECT 1; END IF; WHILE 0 DO SELECT 2; END WHILE; CASE 1 WHEN 1 THEN SELECT 3; END CASE; END";
        Assert.Equal([proc, "SELECT 9"], ScriptSplitter.Split(proc + ";\nSELECT 9;", DbKind.MariaDb).Select(x => x.Text));
        Assert.Equal([proc, "SELECT 9"], ScriptSplitter.Split($"DELIMITER $$\n{proc}$$\ndelimiter ;\nSELECT 9;", DbKind.MariaDb).Select(x => x.Text));
        Assert.Equal([@"SELECT 'it\'s; ok'", "SELECT 5--1"], ScriptSplitter.Split(@"SELECT 'it\'s; ok'; SELECT 5--1", DbKind.MariaDb).Select(x => x.Text));
        Assert.Equal(["BEGIN", "UPDATE a SET x=1", "COMMIT"], ScriptSplitter.Split("BEGIN; UPDATE a SET x=1; COMMIT;", DbKind.Sqlite).Select(x => x.Text));
        Assert.Single(ScriptSplitter.Split("/*!40101 SET NAMES utf8 */;", DbKind.MariaDb));
        Assert.Equal(2, ScriptSplitter.Split("CREATE TABLE a (event int, [end] int); SELECT 1", DbKind.Sqlite).Count);
    }

    [Fact]
    public void Statement_at_caret()
    {
        var sql = "SELECT 1;\n\nSELECT 2;\nSELECT 3";
        Assert.Equal("SELECT 1", ScriptSplitter.AtOffset(sql, 9, DbKind.Sqlite)!.Text);
        Assert.Equal("SELECT 2", ScriptSplitter.AtOffset(sql, 12, DbKind.Sqlite)!.Text);
        Assert.Equal("SELECT 3", ScriptSplitter.AtOffset(sql, sql.Length, DbKind.Sqlite)!.Text);
    }

    [Theory]
    [InlineData("DELETE FROM a", true)]
    [InlineData("DELETE FROM a WHERE id = 1", false)]
    [InlineData("UPDATE a SET x = 'where'", true)]
    [InlineData("DROP TABLE a", true)]
    [InlineData("SELECT 1", false)]
    public void Guard_warns(string sql, bool warns) =>
        Assert.Equal(warns, StatementGuard.Check(ScriptSplitter.Split(sql, DbKind.Sqlite)[0], DbKind.Sqlite) != null);

    // ---- samples and help run for real

    [Theory, MemberData(nameof(Kinds))]
    public async Task Every_sample_runs(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        foreach (var f in Directory.GetFiles(Content("Samples", kind), "*.sql").Order())
        {
            var results = await Ok(s, File.ReadAllText(f));
            if (!Path.GetFileName(f).StartsWith("00") && !Path.GetFileName(f).StartsWith("07") && !Path.GetFileName(f).StartsWith("08"))
                foreach (var r in results) Assert.True(r.Rows.Count > 0, $"No rows in {Path.GetFileName(f)}:\n{r.Sql}");
        }
        Assert.Equal(4L, Convert.ToInt64((await Ok(s, "SELECT COUNT(*) FROM categories"))[0].Rows[0][0])); // 07 rolled back
    }

    [Theory, MemberData(nameof(Kinds))]
    public async Task Every_sql_block_in_help_runs(DbKind kind)
    {
        foreach (var f in Directory.GetFiles(Content("Help", kind), "*.md").Order())
        {
            await using var s = await SampleAsync(kind);
            foreach (Match m in Regex.Matches(File.ReadAllText(f), "```sql\n(.*?)```", RegexOptions.Singleline)) await Ok(s, m.Groups[1].Value);
        }
    }

    // ---- schema

    [Theory, MemberData(nameof(Kinds))]
    public async Task Schema_is_read(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var schema = await s.GetSchemaAsync();
        Assert.Equal(7, schema.Tables.Count);
        var items = schema.Find("order_items")!;
        Assert.Equal(["order_id", "product_id"], items.Columns.Where(c => c.IsPrimaryKey).Select(c => c.Name));
        Assert.Contains(items.ForeignKeys, f => f.RefTable == "products" && f.RefColumns[0] == "id");
        Assert.True(schema.Find("order_totals")!.IsView);
        Assert.True(schema.Find("customers")!.Columns[0].IsAutoIncrement);
        Assert.Contains(schema.Find("orders")!.Indexes, i => i.Name == "ix_orders_customer" && i.Columns.Count == 2);
        Assert.Contains("CREATE TABLE", await s.GetDdlAsync(schema.Database, "TABLE", "orders"));
        Assert.Contains("VIEW", await s.GetDdlAsync(schema.Database, "VIEW", "order_totals"));
    }

    [Fact]
    public async Task MariaDb_routine_ddl_round_trips_and_use_is_followed()
    {
        if (Maria is null) return;
        await using var s = await SampleAsync(DbKind.MariaDb);
        Assert.Equal("kreaton_sample", s.Database); // changed by USE in the script
        await Ok(s, "CREATE PROCEDURE p1() BEGIN SELECT 1 AS a; SELECT 2 AS b; END;");
        var ddl = await s.GetDdlAsync("kreaton_sample", "PROCEDURE", "p1");
        await Ok(s, "DROP PROCEDURE p1;\n" + ddl);
        var r = await Ok(s, "CALL p1()");
        Assert.Equal(2, r.Count(x => x.HasGrid));
        r = await Ok(s, "SELECT CAST('12345678901234567890123456789012345.5' AS DECIMAL(65,10)) d, CAST('0000-00-00' AS DATE) z, TIME('-100:00:01') t, CAST('2026-02-03' AS DATE) x");
        Assert.Equal(["12345678901234567890123456789012345.5000000000", "-100:00:01", "2026-02-03"], new[] { 0, 2, 3 }.Select(i => SqlText.Format(r[0].Rows[0][i], r[0].Columns[i].TypeName)));
    }

    [Theory, MemberData(nameof(Kinds))]
    public async Task Rows_are_limited_errors_have_lines_and_long_queries_stop(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var r = await Ok(s, "SELECT * FROM customers", 3);
        Assert.True(r[0].Truncated);
        Assert.Equal(3, r[0].Rows.Count);
        r = await s.ExecuteAsync("SELECT 1;\nSELECT nope FROM customers;\nSELECT 2");
        Assert.Equal(2, r.Count);
        Assert.Equal(2, r[1].Line);
        Assert.Contains("nope", r[1].Error);
        using var cts = new CancellationTokenSource(500);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var endless = kind == DbKind.Sqlite ? "WITH RECURSIVE n AS (SELECT 1 x UNION ALL SELECT x + 1 FROM n) SELECT MAX(x) FROM n" : "SELECT SLEEP(30)";
        r = await s.ExecuteAsync(endless, ct: cts.Token);
        Assert.True(watch.Elapsed.TotalSeconds < 10);
        Assert.True(r[^1].Cancelled);
        await Ok(s, "SELECT 1"); // still usable
    }

    // ---- data editing

    [Theory, MemberData(nameof(Kinds))]
    public async Task Edits_are_saved_by_key_and_rolled_back_on_error(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var schema = await s.GetSchemaAsync();
        var e = new TableEditor(s, schema.Database, schema.Find("customers")!);
        Assert.True(e.CanEdit);
        var page = await e.LoadAsync("country = 'DK'", null, false, 2, 0);
        Assert.True(page.HasMore);
        page.Rows[0].Set(3, "Ø'\\x");
        page.Rows[1].Set(2, null);
        var add = EditRow.New(page.Columns.Count);
        add.Set(1, "New one"); add.Set(5, "2026-07-01");
        Assert.Contains("'Ø''", e.BuildCommand(page.Rows[0])!.Preview);
        Assert.Equal(3, await e.SaveAsync([.. page.Rows, add]));
        page = await e.LoadAsync(null, "id", true, 100, 0);
        Assert.Equal(8, page.Rows.Count);
        Assert.Equal("New one", page.Rows[0].Values[1]);
        Assert.Equal("Ø'\\x", page.Rows[^1].Values[3]);
        Assert.Null(page.Rows[^2].Values[2]);

        // second change breaks NOT NULL: the first must not stay
        page.Rows[0].Set(1, "changed");
        page.Rows[1].Set(1, null);
        await Assert.ThrowsAnyAsync<Exception>(() => e.SaveAsync(page.Rows));
        Assert.Equal("New one", (await e.LoadAsync(null, "id", true, 1, 0)).Rows[0].Values[1]);

        page = await e.LoadAsync("name = 'New one'", null, false, 10, 0);
        page.Rows[0].IsDeleted = true;
        await e.SaveAsync(page.Rows);
        Assert.Equal(7, await e.CountAsync(null));
        Assert.False(new TableEditor(s, schema.Database, schema.Find("order_totals")!).CanEdit);
    }

    [Theory, MemberData(nameof(Kinds))]
    public async Task Saving_again_does_not_repeat_the_changes(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var schema = await s.GetSchemaAsync();
        var e = new TableEditor(s, schema.Database, schema.Find("customers")!);
        var page = await e.LoadAsync(null, "id", false, 100, 0);
        int before = page.Rows.Count;
        var changed = page.Rows[0];
        changed.Set(1, "First");
        var add = EditRow.New(page.Columns.Count);
        add.Set(1, "New one"); add.Set(5, "2026-07-01");
        Assert.Equal(2, await e.SaveAsync([changed, add]));

        // A mistake in the filter: the table cannot be read again, so the same rows stay on screen
        await Assert.ThrowsAnyAsync<Exception>(() => e.LoadAsync("nmae = 'x'", null, false, 100, 0));
        Assert.Equal(RowState.Unchanged, changed.State);
        Assert.Equal(RowState.Unchanged, add.State);
        Assert.Equal(0, await e.SaveAsync([changed, add]));
        Assert.Equal(before + 1, await e.CountAsync(null));

        // The saved value is the new original
        changed.Set(1, "Second");
        changed.Revert();
        Assert.Equal("First", changed.Values[1]);

        // The database chose the id of the new row, so it must be read before the row can be changed
        add.Set(1, "Changed");
        await Assert.ThrowsAsync<InvalidOperationException>(() => e.SaveAsync([add]));
    }

    [Theory, MemberData(nameof(Kinds))]
    public async Task Rows_stay_unsaved_when_saving_fails(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var schema = await s.GetSchemaAsync();
        var e = new TableEditor(s, schema.Database, schema.Find("customers")!);
        var page = await e.LoadAsync(null, "id", false, 2, 0);
        page.Rows[0].Set(1, "First");
        page.Rows[1].Set(1, null); // NOT NULL
        await Assert.ThrowsAnyAsync<Exception>(() => e.SaveAsync(page.Rows));
        Assert.All(page.Rows, r => Assert.Equal(RowState.Modified, r.State));
        page.Rows[1].Revert();
        Assert.Equal(1, await e.SaveAsync(page.Rows));
        Assert.Equal("First", (await e.LoadAsync(null, "id", false, 1, 0)).Rows[0].Values[1]);
    }

    [Fact]
    public async Task Sqlite_without_key_uses_rowid()
    {
        await using var s = await SampleAsync(DbKind.Sqlite);
        await Ok(s, "CREATE TABLE plain (a TEXT); INSERT INTO plain VALUES ('x'), ('x')");
        var e = new TableEditor(s, "main", (await s.GetSchemaAsync()).Find("plain")!);
        var page = await e.LoadAsync(null, null, false, 10, 0);
        Assert.Equal("a", Assert.Single(page.Columns).Name);
        page.Rows[1].Set(0, "y");
        await e.SaveAsync(page.Rows);
        Assert.Equal(["x", "y"], (await e.LoadAsync(null, null, false, 10, 0)).Rows.Select(r => r.Values[0]));

        var add = EditRow.New(1);
        add.Set(0, "z");
        await e.SaveAsync([add]);
        Assert.Equal(0, await e.SaveAsync([add]));
        add.Set(0, "zz");
        await Assert.ThrowsAsync<InvalidOperationException>(() => e.SaveAsync([add]));
        Assert.Equal(3, await e.CountAsync(null));
    }

    // ---- completion

    async Task<List<CompletionItem>> At(DbKind kind, string sql)
    {
        await using var s = await SampleAsync(kind);
        int caret = sql.IndexOf('|');
        return [.. CompletionEngine.Complete(sql.Remove(caret, 1), caret, kind, await s.GetSchemaAsync()).Items];
    }

    [Theory]
    [InlineData("SELECT c.| FROM customers c", "email", "price")]
    [InlineData("SELECT * FROM |", "orders", "SELECT")]
    [InlineData("SELECT * FROM orders o JOIN |", "customers c ON c.id = o.customer_id", "SELECT")]
    [InlineData("SELECT * FROM orders o JOIN customers c ON |", "c.id = o.customer_id", "x")]
    [InlineData("SELECT * FROM orders o WHERE |", "status", "price")]
    [InlineData("SELECT 1; SELECT p.| FROM products p; SELECT 2", "price", "email")]
    [InlineData("WITH q AS (SELECT 1 a) SELECT * FROM |", "q", "SELECT")]
    [InlineData("INSERT INTO categories (|", "name", "price")]
    [InlineData("SELECT CAST(price AS |", "INTEGER", "price")]
    [InlineData("|", "SELECT", "price")]
    [InlineData("SELECT * FROM orders; |", "SELECT", "status")]
    public async Task Completion_fits_the_place(string sql, string has, string lacks)
    {
        var items = await At(DbKind.Sqlite, sql);
        Assert.Contains(items, i => i.Label == has);
        Assert.DoesNotContain(items, i => i.Label == lacks);
    }

    [Fact]
    public async Task Completion_is_silent_in_text_and_qualifies_when_needed()
    {
        Assert.Empty(await At(DbKind.Sqlite, "SELECT 'ab|c'"));
        Assert.Empty(await At(DbKind.Sqlite, "SELECT 1 -- com|"));
        Assert.Empty(await At(DbKind.Sqlite, "SELECT price AS |"));
        Assert.True(CompletionEngine.Complete("SELECT * FROM orders o", 22, DbKind.Sqlite, DatabaseSchema.Empty).NewName);
        Assert.False(CompletionEngine.Complete("SELECT * FROM orders o W", 24, DbKind.Sqlite, DatabaseSchema.Empty).NewName);
        Assert.Contains(await At(DbKind.Sqlite, "SELECT | FROM orders o JOIN customers c ON c.id = o.customer_id"), i => i.Insert == "c.name");
    }

    // ---- query builder

    [Theory, MemberData(nameof(Kinds))]
    public async Task Builder_makes_working_sql(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var schema = await s.GetSchemaAsync();
        var q = new QueryModel(kind);
        var items = q.AddTable(schema.Find("order_items")!, schema);
        var o = q.AddTable(schema.Find("orders")!, schema);
        var c = q.AddTable(schema.Find("customers")!, schema);
        Assert.Equal(2, q.Joins.Count);
        Assert.NotEmpty((await Ok(s, q.ToSql()))[0].Rows);
        q.Fields.Add(new() { Table = c, Column = "name", Alias = "the customer", Filter = "LIKE %a%", OrFilter = "Bo Nielsen" });
        q.Fields.Add(new() { Table = c, Column = "country", Show = false, Filter = "IN ('DK','NO')" });
        q.Fields.Add(new() { Table = items, Column = "quantity", Aggregate = "SUM", Sort = "DESC", Filter = "> 1" });
        q.Fields.Add(new() { Table = o, Column = "order_date", Aggregate = "MAX" });
        q.Joins[1].Type = JoinType.Left;
        var sql = q.ToSql();
        Assert.Contains("LEFT JOIN customers c ON", sql);
        Assert.Contains("HAVING SUM(oi.quantity) > 1", sql);
        Assert.Contains("GROUP BY c.name", sql);
        Assert.True((await Ok(s, sql))[0].Rows.Count >= 2, sql);
        // unlinked table
        q.AddTable(schema.Find("employees")!, schema); q.RemoveTable(o);
        await Ok(s, q.ToSql());
        Assert.Contains("CROSS JOIN", q.ToSql());
    }

    [Fact]
    public async Task Builder_links_a_table_to_all_groups_it_connects()
    {
        await using var s = await SampleAsync(DbKind.Sqlite);
        var schema = await s.GetSchemaAsync();
        var q = new QueryModel(DbKind.Sqlite);
        foreach (var t in new[] { "employees", "order_items", "customers", "orders", "products" }) q.AddTable(schema.Find(t)!, schema);
        Assert.Equal(4, q.Joins.Count);
        Assert.DoesNotContain("CROSS JOIN", q.ToSql());
        Assert.NotEmpty((await Ok(s, q.ToSql()))[0].Rows);
    }

    // ---- CSV

    string Csv(string text, Encoding? e = null) { var p = Path.Combine(_dir, Guid.NewGuid() + ".csv"); File.WriteAllText(p, text, e ?? new UTF8Encoding(false)); return p; }

    [Theory, MemberData(nameof(Kinds))]
    public async Task Csv_types_are_detected_and_imported(DbKind kind)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var path = Csv(""""
            Navn;Beløb;Antal;Postnr;Dato;Aktiv;Tidspunkt;Stort;Note;Navn;Kl
            Søren;1.234,50;3;0800;17-05-2026;ja;2026-05-17T10:20:30;9999999999;"a;b
            ""c""";x;08:30
            Åse;-7,25;4;8000;01-02-2026;nej;2026-05-18T00:00:00;1;;y;23:59:59
            Tom;;;9000;;;;2;"";z;

            """".Replace("\r\n", "\n"), Encoding.GetEncoding(1252));
        var o = CsvImporter.DetectOptions(path);
        Assert.Equal(';', o.Delimiter);
        Assert.True(o.HasHeader); Assert.True(o.DecimalComma);
        var a = CsvImporter.Analyze(path, o);
        Assert.Equal(3, a.RowCount);
        Assert.Equal([CsvType.Text, CsvType.Decimal, CsvType.Integer, CsvType.Text, CsvType.Date, CsvType.Boolean, CsvType.DateTime, CsvType.BigInt, CsvType.Text, CsvType.Text, CsvType.Time], a.Columns.Select(c => c.Type));
        Assert.Equal("Navn_2", a.Columns[9].Name);
        Assert.False(a.Columns[4].AmbiguousDate);
        await using var s = await SampleAsync(kind);
        Assert.Equal(3, await CsvImporter.ImportAsync(s, path, a, "imp", "id"));
        var r = (await Ok(s, "SELECT * FROM imp ORDER BY id"))[0];
        string?[] Row(int i) => r.Rows[i].Select((v, c) => SqlText.Format(v, r.Columns[c].TypeName)).ToArray();
        Assert.Equal("Søren", Row(0)[1]);
        Assert.StartsWith("1234.5", Row(0)[2]);
        Assert.Equal("0800 2026-05-17 1", string.Join(' ', Row(0)[4..7]));
        Assert.Equal("2026-05-17 10:20:30", Row(0)[7]);
        Assert.Equal("a;b\n\"c\"", Row(0)[9]!.Replace("\r", ""));
        Assert.Equal("2026-02-01", Row(1)[5]);
        Assert.Null(Row(2)[2]);
        Assert.Equal("08:30:00", Row(0)[11]);
        Assert.Contains("imp", (await s.GetSchemaAsync()).Tables.Select(t => t.Name));
    }

    [Theory, MemberData(nameof(Kinds))]
    public async Task Failed_import_leaves_no_table_and_big_files_work(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        var sb = new StringBuilder("id,value\n");
        for (int i = 0; i < 5000; i++) sb.Append(i).Append(',').Append(i / 4.0).Append('\n');
        var path = Csv(sb.ToString());
        var a = CsvImporter.Analyze(path, CsvImporter.DetectOptions(path));
        Assert.Equal(5000, await CsvImporter.ImportAsync(s, path, a, "big", null));
        Assert.Equal(5000L, Convert.ToInt64((await Ok(s, "SELECT COUNT(*) FROM big"))[0].Rows[0][0]));
        await Assert.ThrowsAnyAsync<Exception>(() => CsvImporter.ImportAsync(s, path, a, "big", null)); // exists already
        Assert.Equal(5000L, Convert.ToInt64((await Ok(s, "SELECT COUNT(*) FROM big"))[0].Rows[0][0])); // and is untouched

        path = Csv("n\n1\n2\nx\n");
        a = CsvImporter.Analyze(path, CsvImporter.DetectOptions(path));
        Assert.Equal(CsvType.Text, a.Columns[0].Type);
        a.Columns[0].Type = CsvType.Integer;
        var ex = await Assert.ThrowsAsync<FormatException>(() => CsvImporter.ImportAsync(s, path, a, "bad", null));
        Assert.Contains("Line 4", ex.Message);
        Assert.DoesNotContain("bad", (await s.GetSchemaAsync()).Tables.Select(t => t.Name));
    }

    [Theory]
    [InlineData("d\n03-04-2026\n05-06-2026\n", CsvType.Date, true)]
    [InlineData("d\n12/31/2026\n01/02/2026\n", CsvType.Date, false)]
    [InlineData("d\n20260517\n20260518\n", CsvType.Date, false)]
    [InlineData("d\n12345678\n20260518\n", CsvType.Integer, false)]
    [InlineData("d\n1\n2.5\n", CsvType.Decimal, false)]
    [InlineData("d\n1e5\n2.5\n", CsvType.Double, false)]
    [InlineData("d\n+4512345678\n", CsvType.Text, false)]
    [InlineData("d\n2026-01-01T10:00:00Z\n", CsvType.DateTime, false)]
    public void Csv_single_columns(string text, CsvType type, bool ambiguous)
    {
        var p = Csv(text);
        var o = CsvImporter.DetectOptions(p);
        o.HasHeader = true;
        var c = CsvImporter.Analyze(p, o).Columns[0];
        Assert.Equal(type, c.Type);
        Assert.Equal(ambiguous, c.AmbiguousDate);
    }

    // ---- export

    [Theory, MemberData(nameof(Kinds))]
    public async Task Exported_sql_and_csv_can_be_read_back(DbKind kind)
    {
        await using var s = await SampleAsync(kind);
        await Ok(s, "CREATE TABLE src (a INTEGER, b VARCHAR(50), c DECIMAL(10,2), d DATE, e BLOB); CREATE TABLE dst AS SELECT * FROM src");
        await Ok(s, $"INSERT INTO src VALUES (1, 'x,\"''y{(kind == DbKind.MariaDb ? "\\\\" : "\\")}n\nz', 1.50, '2026-01-02', x'00FF'), (NULL, '', NULL, NULL, NULL)");
        var r = (await Ok(s, "SELECT * FROM src"))[0];
        var data = new ExportData(r.Columns, r.Rows);
        await Ok(s, DataExporter.ToText(data, new() { Format = ExportFormat.SqlInsert, TableName = "dst", Dialect = kind }));
        Assert.Equal(0L, Convert.ToInt64((await Ok(s, "SELECT COUNT(*) FROM (SELECT * FROM src EXCEPT SELECT * FROM dst) q"))[0].Rows[0][0]));

        using var csv = new CsvReader(new StringReader(DataExporter.ToText(data, new() { Format = ExportFormat.Csv, Delimiter = ';', DecimalComma = true })), ';');
        csv.ReadRecord();
        var rec = csv.ReadRecord()!;
        Assert.Equal("x,\"'y\\n\nz", rec[1]);
        Assert.StartsWith("1,5", rec[2]);
        rec = csv.ReadRecord()!;
        Assert.Null(rec[0]); Assert.Equal("", rec[1]); // NULL and empty text stay different

        using var json = System.Text.Json.JsonDocument.Parse(DataExporter.ToText(data, new() { Format = ExportFormat.Json }));
        Assert.Equal(2, json.RootElement.GetArrayLength());
        foreach (var f in Enum.GetValues<ExportFormat>()) DataExporter.ToFile(Path.Combine(_dir, "x." + DataExporter.Extension(f)), data, new() { Format = f });
        if (Environment.GetEnvironmentVariable("KREATON_KEEP_XLSX") is { } keep) File.Copy(Path.Combine(_dir, "x.xlsx"), keep, true);
    }

    // ---- Claude

    [Fact]
    public void Claude_stream_is_parsed()
    {
        Assert.Equal("Hi", ClaudeClient.ParseEvent("""data: {"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hi"}}""", out _));
        Assert.Null(ClaudeClient.ParseEvent("""data: {"type":"content_block_delta","index":0,"delta":{"type":"thinking_delta","thinking":"x"}}""", out _));
        Assert.Null(ClaudeClient.ParseEvent("event: ping", out _));
        ClaudeClient.ParseEvent("""data: {"type":"message_stop"}""", out var done);
        Assert.True(done);
        Assert.Throws<ClaudeException>(() => ClaudeClient.ParseEvent("""data: {"type":"error","error":{"type":"overloaded_error","message":"Overloaded"}}""", out _));
        Assert.Equal("SELECT 1", ClaudePrompts.StripFence("```sql\nSELECT 1\n```"));
    }

    sealed class FakeServer(System.Net.HttpStatusCode code, string reply) : HttpMessageHandler
    {
        public string Body = "", Key = "", Version = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Body = await r.Content!.ReadAsStringAsync(ct);
            Key = r.Headers.GetValues("x-api-key").Single();
            Version = r.Headers.GetValues("anthropic-version").Single();
            return new(code) { Content = new StringContent(reply) };
        }
    }

    [Fact]
    public async Task Claude_client_streams_and_explains_errors()
    {
        var server = new FakeServer(System.Net.HttpStatusCode.OK, "event: message_start\ndata: {\"type\":\"message_start\",\"message\":{}}\n\nevent: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"SELECT \"}}\n\nevent: ping\ndata: {\"type\":\"ping\"}\n\nevent: content_block_delta\ndata: {\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"text_delta\",\"text\":\"1\"}}\n\nevent: message_delta\ndata: {\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"end_turn\"}}\n\nevent: message_stop\ndata: {\"type\":\"message_stop\"}\n\n");
        var text = "";
        await foreach (var p in new ClaudeClient(new HttpClient(server), "k", "m").StreamAsync("sys", [new("user", "hi")], 10)) text += p;
        Assert.Equal("SELECT 1", text);
        Assert.Equal(("k", "2023-06-01"), (server.Key, server.Version));
        using var body = System.Text.Json.JsonDocument.Parse(server.Body);
        Assert.Equal("hi", body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.True(body.RootElement.GetProperty("stream").GetBoolean());

        var denied = new ClaudeClient(new HttpClient(new FakeServer(System.Net.HttpStatusCode.Unauthorized, "{}")), "k", "m");
        await Assert.ThrowsAsync<ClaudeException>(async () => { await foreach (var _ in denied.StreamAsync("", [new("user", "x")], 10)) { } });
    }

    [Fact]
    public async Task Claude_gets_the_schema_but_no_rows()
    {
        await using var s = await SampleAsync(DbKind.Sqlite);
        var p = ClaudePrompts.System(DbKind.Sqlite, "3", await s.GetSchemaAsync());
        Assert.Contains("FK(customer_id)->customers(id)", p);
        Assert.DoesNotContain("anna@example.com", p);
    }
}
