using System.Data.Common;

namespace KreatonSqlCommander.Core.Data;

static class SchemaReader
{
    static async Task<List<object?[]>> Query(DbConnection c, string sql, params (string, object?)[] args)
    {
        await using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = n; p.Value = v ?? DBNull.Value;
            cmd.Parameters.Add(p);
        }
        var rows = new List<object?[]>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) rows.Add(DbSession.ReadRow(r));
        return rows;
    }

    static string S(object? o) => SqlText.Format(o) ?? "";
    static bool B(object? o) => o is not null && Convert.ToInt64(o) != 0;

    public static Task<DatabaseSchema> ReadAsync(DbConnection c, DbKind kind, string database) =>
        kind == DbKind.Sqlite ? ReadSqlite(c) : ReadMariaDb(c, database);

    static async Task<DatabaseSchema> ReadSqlite(DbConnection c)
    {
        var schema = new DatabaseSchema { Database = "main" };
        var withoutRowId = new HashSet<string>();
        foreach (var r in await Query(c, "SELECT name FROM pragma_table_list WHERE wr = 1")) withoutRowId.Add(S(r[0]));

        foreach (var r in await Query(c, "SELECT name, type, sql FROM sqlite_master WHERE type IN ('table','view') AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name COLLATE NOCASE"))
        {
            var name = S(r[0]);
            bool view = S(r[1]) == "view";
            var t = new TableInfo { Name = name, IsView = view, HasRowId = !view && !withoutRowId.Contains(name) };
            try
            {
                foreach (var col in await Query(c, "SELECT name, type, \"notnull\", dflt_value, pk, hidden FROM pragma_table_xinfo($t)", ("$t", name)))
                {
                    long hidden = Convert.ToInt64(col[5]);
                    if (hidden == 1) continue;
                    bool pk = B(col[4]);
                    var type = S(col[1]);
                    t.Columns.Add(new(S(col[0]), type, B(col[2]), pk, SqlText.Format(col[3]), hidden is 2 or 3,
                        pk && type.Equals("INTEGER", StringComparison.OrdinalIgnoreCase) && t.HasRowId));
                }
                // Only a single INTEGER key is an alias for rowid
                if (t.Columns.Count(x => x.IsPrimaryKey) > 1)
                    for (int i = 0; i < t.Columns.Count; i++) t.Columns[i] = t.Columns[i] with { IsAutoIncrement = false };

                if (!view)
                {
                    foreach (var g in (await Query(c, "SELECT id, \"table\", \"from\", \"to\" FROM pragma_foreign_key_list($t) ORDER BY id, seq", ("$t", name))).GroupBy(x => Convert.ToInt64(x[0])))
                        t.ForeignKeys.Add(new($"fk_{name}_{g.Key}", g.Select(x => S(x[2])).ToList(), S(g.First()[1]), g.Select(x => S(x[3])).ToList()));
                    foreach (var ix in await Query(c, "SELECT name, \"unique\" FROM pragma_index_list($t)", ("$t", name)))
                    {
                        var cols = await Query(c, "SELECT name FROM pragma_index_info($i) ORDER BY seqno", ("$i", ix[0]));
                        t.Indexes.Add(new(S(ix[0]), B(ix[1]), cols.Select(x => x[0] is null ? "(expression)" : S(x[0])).ToList()));
                    }
                }
            }
            catch (DbException) { /* a view over a dropped table: list it without columns */ }
            schema.Tables.Add(t);
        }
        // "REFERENCES parent" without columns means the parent's primary key
        foreach (var t in schema.Tables)
            for (int i = 0; i < t.ForeignKeys.Count; i++)
                if (t.ForeignKeys[i].RefColumns.All(x => x == "") && schema.Find(t.ForeignKeys[i].RefTable) is { } parent)
                    t.ForeignKeys[i] = t.ForeignKeys[i] with { RefColumns = parent.Columns.Where(x => x.IsPrimaryKey).Select(x => x.Name).ToList() };

        foreach (var r in await Query(c, "SELECT name, tbl_name FROM sqlite_master WHERE type = 'trigger' ORDER BY name"))
            schema.Objects.Add(new(S(r[0]), "TRIGGER", S(r[1])));
        return schema;
    }

    static async Task<DatabaseSchema> ReadMariaDb(DbConnection c, string db)
    {
        var schema = new DatabaseSchema { Database = db };
        if (db.Length == 0) return schema;
        var arg = ("@db", (object?)db);
        foreach (var r in await Query(c, "SELECT TABLE_NAME, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA = @db AND TABLE_TYPE <> 'SEQUENCE' ORDER BY TABLE_NAME", arg))
            schema.Tables.Add(new TableInfo { Name = S(r[0]), IsView = S(r[1]).Contains("VIEW") });
        var map = schema.Tables.ToDictionary(t => t.Name);

        foreach (var r in await Query(c, "SELECT TABLE_NAME, COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_KEY, COLUMN_DEFAULT, EXTRA FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = @db ORDER BY TABLE_NAME, ORDINAL_POSITION", arg))
            if (map.TryGetValue(S(r[0]), out var t))
            {
                var extra = S(r[6]);
                t.Columns.Add(new(S(r[1]), S(r[2]), S(r[3]) == "NO", S(r[4]) == "PRI", SqlText.Format(r[5]),
                    extra.Contains("GENERATED", StringComparison.OrdinalIgnoreCase), extra.Contains("auto_increment", StringComparison.OrdinalIgnoreCase)));
            }

        foreach (var g in (await Query(c, "SELECT TABLE_NAME, CONSTRAINT_NAME, COLUMN_NAME, REFERENCED_TABLE_NAME, REFERENCED_COLUMN_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA = @db AND REFERENCED_TABLE_NAME IS NOT NULL ORDER BY TABLE_NAME, CONSTRAINT_NAME, ORDINAL_POSITION", arg)).GroupBy(r => (S(r[0]), S(r[1]))))
            if (map.TryGetValue(g.Key.Item1, out var t))
                t.ForeignKeys.Add(new(g.Key.Item2, g.Select(r => S(r[2])).ToList(), S(g.First()[3]), g.Select(r => S(r[4])).ToList()));

        foreach (var g in (await Query(c, "SELECT TABLE_NAME, INDEX_NAME, NON_UNIQUE, COLUMN_NAME FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = @db ORDER BY TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX", arg)).GroupBy(r => (S(r[0]), S(r[1]))))
            if (map.TryGetValue(g.Key.Item1, out var t))
                t.Indexes.Add(new(g.Key.Item2, !B(g.First()[2]), g.Select(r => S(r[3])).ToList()));

        foreach (var r in await Query(c, "SELECT TRIGGER_NAME, EVENT_OBJECT_TABLE FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = @db ORDER BY TRIGGER_NAME", arg))
            schema.Objects.Add(new(S(r[0]), "TRIGGER", S(r[1])));
        foreach (var r in await Query(c, "SELECT ROUTINE_NAME, ROUTINE_TYPE FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = @db AND ROUTINE_TYPE IN ('PROCEDURE','FUNCTION') ORDER BY ROUTINE_NAME", arg))
            schema.Objects.Add(new(S(r[0]), S(r[1])));
        foreach (var r in await Query(c, "SELECT EVENT_NAME FROM information_schema.EVENTS WHERE EVENT_SCHEMA = @db ORDER BY EVENT_NAME", arg))
            schema.Objects.Add(new(S(r[0]), "EVENT"));
        return schema;
    }

    public static async Task<string> ReadDdlAsync(DbConnection c, DbKind kind, string database, string type, string name)
    {
        type = type.ToUpperInvariant();
        if (kind == DbKind.Sqlite)
        {
            var rows = await Query(c, "SELECT sql FROM sqlite_master WHERE sql IS NOT NULL AND (name = $n OR (tbl_name = $n AND $t = 'TABLE')) ORDER BY CASE type WHEN 'table' THEN 0 WHEN 'view' THEN 0 WHEN 'index' THEN 1 ELSE 2 END, name", ("$n", name), ("$t", type));
            return string.Join("\n\n", rows.Select(r => S(r[0]) + ";"));
        }
        var row = (await Query(c, $"SHOW CREATE {type} {SqlText.Quote(kind, database)}.{SqlText.Quote(kind, name)}")).FirstOrDefault();
        if (row is null) return "";
        // The DDL sits in a different position for each object type
        int index = type switch { "TABLE" or "VIEW" => 1, "EVENT" => 3, _ => 2 };
        var ddl = S(row[index]);
        if (ddl.Length == 0) return $"-- Your account may not have the right to read the body of {type} {name}.";
        return type is "TABLE" or "VIEW" ? ddl + ";" : $"DELIMITER $$\n{ddl}$$\nDELIMITER ;";
    }
}
