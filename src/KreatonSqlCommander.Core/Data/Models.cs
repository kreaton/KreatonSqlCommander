namespace KreatonSqlCommander.Core.Data;

public enum DbKind { Sqlite, MariaDb }

public sealed class ConnectionProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public DbKind Kind { get; set; }

    // SQLite
    public string FilePath { get; set; } = "";
    public bool ReadOnly { get; set; }

    // MariaDB
    public string Host { get; set; } = "localhost";
    public uint Port { get; set; } = 3306;
    public string User { get; set; } = "root";
    public string Database { get; set; } = "";
    /// <summary>None, Preferred, Required, VerifyCA or VerifyFull.</summary>
    public string SslMode { get; set; } = "Preferred";
    public bool SavePassword { get; set; } = true;
    /// <summary>Encrypted with Windows DPAPI for the current user. Never plain text.</summary>
    public string? ProtectedPassword { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string? Password { get; set; }

    public string Describe() => Kind == DbKind.Sqlite ? FilePath : $"{User}@{Host}:{Port}";
}

public sealed record ColumnInfo(string Name, string Type, bool NotNull, bool IsPrimaryKey, string? Default, bool IsGenerated, bool IsAutoIncrement);
public sealed record ForeignKeyInfo(string Name, IReadOnlyList<string> Columns, string RefTable, IReadOnlyList<string> RefColumns);
public sealed record IndexInfo(string Name, bool Unique, IReadOnlyList<string> Columns);

public sealed class TableInfo
{
    public required string Name { get; init; }
    public bool IsView { get; init; }
    /// <summary>False for SQLite WITHOUT ROWID tables, views and all MariaDB tables.</summary>
    public bool HasRowId { get; init; }
    public List<ColumnInfo> Columns { get; } = [];
    public List<ForeignKeyInfo> ForeignKeys { get; } = [];
    public List<IndexInfo> Indexes { get; } = [];
    public override string ToString() => Name;
}

public sealed record DbObject(string Name, string Type, string? Parent = null);

public sealed class DatabaseSchema
{
    public static readonly DatabaseSchema Empty = new();
    public string Database { get; init; } = "";
    public List<TableInfo> Tables { get; } = [];
    /// <summary>Triggers, procedures, functions and events.</summary>
    public List<DbObject> Objects { get; } = [];
    public TableInfo? Find(string name) =>
        Tables.FirstOrDefault(t => t.Name == name) ??
        Tables.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

public sealed record ResultColumn(string Name, string TypeName);

public sealed class StatementResult
{
    public required string Sql { get; init; }
    public int StartOffset { get; init; }
    public int Line { get; init; }
    public List<ResultColumn> Columns { get; init; } = [];
    public List<object?[]> Rows { get; } = [];
    public bool HasGrid => Columns.Count > 0;
    public bool Truncated { get; set; }
    public int RecordsAffected { get; set; } = -1;
    public TimeSpan Elapsed { get; set; }
    public string? Error { get; set; }
    public bool Cancelled { get; set; }
}
