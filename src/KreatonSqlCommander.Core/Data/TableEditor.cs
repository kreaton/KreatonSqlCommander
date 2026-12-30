using System.Data.Common;

namespace KreatonSqlCommander.Core.Data;

public enum RowState { Unchanged, Modified, Added, Deleted }

/// <summary>One row in the data editor. Keeps the original values so changes can be found and undone.</summary>
public sealed class EditRow
{
    public required object?[] Values { get; init; }
    public required object?[] Original { get; init; }
    public required bool[] Touched { get; init; }
    /// <summary>rowid of the row when a SQLite table has no primary key.</summary>
    public object? RowId { get; init; }
    public bool IsNew { get; private set; }
    public bool IsDeleted { get; set; }

    public RowState State => IsDeleted ? RowState.Deleted : IsNew ? RowState.Added : Touched.Any(t => t) ? RowState.Modified : RowState.Unchanged;

    public static EditRow Existing(object?[] values, object? rowId) =>
        new() { Values = values, Original = (object?[])values.Clone(), Touched = new bool[values.Length], RowId = rowId };
    public static EditRow New(int columns) =>
        new() { Values = new object?[columns], Original = new object?[columns], Touched = new bool[columns], IsNew = true };

    public void Set(int column, object? value)
    {
        Values[column] = value;
        Touched[column] = IsNew || !Equals(value, Original[column]);
    }

    public void Revert()
    {
        Array.Copy(Original, Values, Values.Length);
        Array.Clear(Touched);
        IsDeleted = false;
    }

    /// <summary>Called when the row is saved, so that saving again does not repeat the change.</summary>
    internal void Accept()
    {
        Array.Copy(Values, Original, Values.Length);
        Array.Clear(Touched);
        IsNew = false;
    }
}

public sealed record EditCommand(string Sql, IReadOnlyList<object?> Parameters, string Preview);

public sealed class TablePage
{
    public required List<ResultColumn> Columns { get; init; }
    public required List<EditRow> Rows { get; init; }
    public bool HasMore { get; init; }
}

/// <summary>Reads a table page by page and writes changes back by key, in one transaction.</summary>
public sealed class TableEditor(DbSession session, string database, TableInfo table)
{
    public TableInfo Table => table;
    DbKind Kind => session.Kind;
    string Q(string n) => SqlText.Quote(Kind, n);
    string FullName => Kind == DbKind.Sqlite ? Q(table.Name) : $"{Q(database)}.{Q(table.Name)}";

    public IReadOnlyList<string> KeyColumns { get; } = FindKey(table);
    // A user column called rowid would hide the real one
    public bool UsesRowId => KeyColumns.Count == 0 && Kind == DbKind.Sqlite && table.HasRowId
        && !table.Columns.Any(c => c.Name.Equals("rowid", StringComparison.OrdinalIgnoreCase));
    public bool CanEdit => !table.IsView && !session.Profile.ReadOnly && (KeyColumns.Count > 0 || UsesRowId);

    static List<string> FindKey(TableInfo t)
    {
        if (t.IsView) return [];
        // SQLite allows NULL in a non-INTEGER primary key, which "=" cannot match, so NULL keys are refused when saving.
        var pk = t.Columns.Where(c => c.IsPrimaryKey).Select(c => c.Name).ToList();
        if (pk.Count > 0) return pk;
        var unique = t.Indexes.FirstOrDefault(i => i.Unique && i.Columns.Count > 0 && i.Columns.All(n => t.Columns.Any(c => c.Name == n && c.NotNull)));
        return unique?.Columns.ToList() ?? [];
    }

    public string BuildSelect(string? where, string? orderBy, bool descending, int limit, int offset)
    {
        var sql = $"SELECT {(UsesRowId ? "rowid, " : "")}{(table.Columns.Count == 0 ? "*" : string.Join(", ", table.Columns.Select(c => Q(c.Name))))} FROM {FullName}";
        if (!string.IsNullOrWhiteSpace(where)) sql += $" WHERE {where}\n"; // new line, in case the filter ends in a comment
        if (orderBy != null) sql += $" ORDER BY {Q(orderBy)}{(descending ? " DESC" : "")}";
        else if (KeyColumns.Count > 0) sql += " ORDER BY " + string.Join(", ", KeyColumns.Select(Q));
        return $"{sql} LIMIT {limit} OFFSET {offset}";
    }

    public Task<TablePage> LoadAsync(string? where, string? orderBy, bool descending, int limit, int offset, CancellationToken ct = default) => session.UseAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = BuildSelect(where, orderBy, descending, limit + 1, offset);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        int skip = UsesRowId ? 1 : 0;
        var cols = new List<ResultColumn>();
        for (int i = skip; i < r.FieldCount; i++) cols.Add(new(r.GetName(i), r.GetDataTypeName(i)));
        var rows = new List<EditRow>();
        while (await r.ReadAsync(ct))
        {
            var v = DbSession.ReadRow(r);
            rows.Add(EditRow.Existing(v[skip..], skip == 1 ? v[0] : null));
        }
        bool more = rows.Count > limit;
        if (more) rows.RemoveAt(rows.Count - 1);
        return new TablePage { Columns = cols, Rows = rows, HasMore = more };
    }, ct);

    public Task<long> CountAsync(string? where, CancellationToken ct = default) => session.UseAsync(async conn =>
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {FullName}{(string.IsNullOrWhiteSpace(where) ? "" : " WHERE " + where)}";
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
    }, ct);

    public EditCommand? BuildCommand(EditRow row)
    {
        if (!CanEdit) throw new InvalidOperationException("This table has no key, so rows cannot be changed safely.");
        var args = new List<object?>();
        string P(object? v) { args.Add(v); return $"@p{args.Count - 1}"; }
        var changed = Enumerable.Range(0, table.Columns.Count).Where(i => row.Touched[i] && !table.Columns[i].IsGenerated).ToList();

        string Where()
        {
            if (UsesRowId) return "rowid = " + P(row.RowId ?? throw new InvalidOperationException("This row was just added. Refresh the table before you change it again."));
            return string.Join(" AND ", KeyColumns.Select(k =>
            {
                int i = table.Columns.FindIndex(c => c.Name == k);
                if (row.Original[i] is null) throw new InvalidOperationException($"Column {k} is NULL in this row, so the row cannot be identified. If the row was just added, refresh the table first.");
                return $"{Q(k)} = {P(row.Original[i])}";
            }));
        }

        string sql;
        switch (row.State)
        {
            case RowState.Deleted:
                if (row.IsNew) return null;
                sql = $"DELETE FROM {FullName} WHERE {Where()}";
                break;
            case RowState.Added:
                sql = changed.Count == 0
                    ? $"INSERT INTO {FullName} {(Kind == DbKind.Sqlite ? "DEFAULT VALUES" : "() VALUES ()")}"
                    : $"INSERT INTO {FullName} ({string.Join(", ", changed.Select(i => Q(table.Columns[i].Name)))}) VALUES ({string.Join(", ", changed.Select(i => P(row.Values[i])))})";
                break;
            case RowState.Modified:
                if (changed.Count == 0) return null;
                sql = $"UPDATE {FullName} SET {string.Join(", ", changed.Select(i => $"{Q(table.Columns[i].Name)} = {P(row.Values[i])}"))} WHERE {Where()}";
                break;
            default: return null;
        }
        // Highest number first, so @p1 does not match inside @p10. Values go in through a split, never into already filled text.
        return new EditCommand(sql, args, Fill(sql, args));
    }

    string Fill(string sql, List<object?> args) => System.Text.RegularExpressions.Regex.Replace(sql, @"@p(\d+)", m =>
        int.TryParse(m.Groups[1].Value, out int i) && i < args.Count ? SqlText.Literal(Kind, args[i]) : m.Value) + ";";

    /// <summary>
    /// Saves all changes or none. Saved rows then count as unchanged; deleted rows stay marked, for the caller to remove.
    /// The rows must not be edited until the task is done.
    /// </summary>
    public async Task<int> SaveAsync(IEnumerable<EditRow> rows, CancellationToken ct = default)
    {
        var changed = rows.Where(r => r.State != RowState.Unchanged).ToList();
        // Deletes first, then updates, then inserts: frees unique values before they are used again.
        var commands = changed.OrderBy(r => r.State switch { RowState.Deleted => 0, RowState.Modified => 1, _ => 2 })
            .Select(BuildCommand).OfType<EditCommand>().ToList();
        int saved = await session.UseAsync(async conn =>
        {
            await using var tx = await conn.BeginTransactionAsync(ct);
            foreach (var c in commands)
            {
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = c.Sql;
                for (int i = 0; i < c.Parameters.Count; i++)
                {
                    var p = cmd.CreateParameter();
                    p.ParameterName = $"@p{i}";
                    p.Value = c.Parameters[i] ?? DBNull.Value;
                    cmd.Parameters.Add(p);
                }
                int n = await cmd.ExecuteNonQueryAsync(ct);
                if (n != 1) throw new InvalidOperationException($"Expected to change 1 row but the database reported {n}. Someone may have changed or removed the row. Nothing was saved.\n\n{c.Preview}");
            }
            await tx.CommitAsync(ct);
            return commands.Count;
        }, ct);
        foreach (var r in changed) r.Accept();
        return saved;
    }
}
