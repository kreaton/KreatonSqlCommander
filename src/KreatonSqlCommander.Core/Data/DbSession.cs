using System.Data.Common;
using System.Diagnostics;
using KreatonSqlCommander.Core.Sql;
using Microsoft.Data.Sqlite;
using MySqlConnector;

namespace KreatonSqlCommander.Core.Data;

/// <summary>
/// One open connection. Every query tab owns its own session, so transactions, temporary tables,
/// user variables and USE stay inside that tab.
/// </summary>
public sealed class DbSession : IAsyncDisposable
{
    readonly DbConnection _connection;
    readonly SemaphoreSlim _gate = new(1, 1);

    public ConnectionProfile Profile { get; }
    public DbKind Kind => Profile.Kind;
    public string Database => Kind == DbKind.Sqlite ? "main" : _connection.Database;
    public DbConnection Connection => _connection;
    /// <summary>MariaDB 10 puts "5.5.5-" in front of its version, for old MySQL clients.</summary>
    public string ServerVersion => _connection.ServerVersion is var v && v.StartsWith("5.5.5-") ? v[6..] : v;
    public bool IsOpen => _connection.State == System.Data.ConnectionState.Open;

    public Task<bool> InTransactionAsync() => UseAsync(async c =>
    {
        if (c is SqliteConnection lite) return SQLitePCL.raw.sqlite3_get_autocommit(lite.Handle) == 0;
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT @@in_transaction";
        return Convert.ToInt64(await cmd.ExecuteScalarAsync()) == 1;
    });

    DbSession(ConnectionProfile profile, DbConnection connection) { Profile = profile; _connection = connection; }

    public static string BuildConnectionString(ConnectionProfile p, string? database)
    {
        if (p.Kind == DbKind.Sqlite)
        {
            return new SqliteConnectionStringBuilder
            {
                DataSource = p.FilePath,
                // Never create a file silently because of a typo in the path.
                Mode = p.ReadOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite,
                ForeignKeys = true,
                Pooling = false,
            }.ConnectionString;
        }
        return new MySqlConnectionStringBuilder
        {
            Server = p.Host,
            Port = p.Port,
            UserID = p.User,
            Password = p.Password ?? "",
            Database = database ?? p.Database,
            SslMode = Enum.TryParse<MySqlSslMode>(p.SslMode, out var ssl) ? ssl : MySqlSslMode.Preferred,
            AllowUserVariables = true,
            AllowZeroDateTime = true,
            TreatTinyAsBoolean = false,
            GuidFormat = MySqlGuidFormat.None,
            Pooling = false,
            ConnectionTimeout = 10,
            DefaultCommandTimeout = 0,
            Keepalive = 60,
            ApplicationName = "KreatonSqlCommander",
        }.ConnectionString;
    }

    public static async Task<DbSession> OpenAsync(ConnectionProfile profile, string? database = null, CancellationToken ct = default)
    {
        var cs = BuildConnectionString(profile, database);
        DbConnection c = profile.Kind == DbKind.Sqlite ? new SqliteConnection(cs) : new MySqlConnection(cs);
        try { await Task.Run(() => c.OpenAsync(ct), ct); }
        catch { await c.DisposeAsync(); throw; }
        return new DbSession(profile, c);
    }

    public static void CreateSqliteFile(string path)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ConnectionString);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA user_version = 0; VACUUM;"; // writes the file header
        cmd.ExecuteNonQuery();
    }

    /// <summary>Runs work with exclusive use of the connection, off the UI thread.</summary>
    public async Task<T> UseAsync<T>(Func<DbConnection, Task<T>> work, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await Task.Run(async () =>
            {
                // SQLite runs synchronously, so cancelling has to interrupt the engine itself.
                using var reg = _connection is SqliteConnection lite
                    ? ct.Register(() => { if (lite.Handle is { IsInvalid: false } h) SQLitePCL.raw.sqlite3_interrupt(h); })
                    : default;
                return await work(_connection);
            }, CancellationToken.None);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Runs statements one at a time. Stops at the first error unless told to continue.</summary>
    public Task<List<StatementResult>> ExecuteAsync(IReadOnlyList<ScriptStatement> statements, int maxRows, bool continueOnError = false,
        IProgress<StatementResult>? progress = null, CancellationToken ct = default) => UseAsync(async conn =>
    {
        var results = new List<StatementResult>();
        foreach (var s in statements)
        {
            if (ct.IsCancellationRequested) break;
            var batch = await ExecuteOneAsync(conn, s, maxRows, ct);
            foreach (var r in batch) { results.Add(r); progress?.Report(r); }
            if (batch.Any(r => r.Cancelled) || (!continueOnError && batch.Any(r => r.Error != null))) break;
        }
        return results;
    }, ct);

    public Task<List<StatementResult>> ExecuteAsync(string sql, int maxRows = int.MaxValue, CancellationToken ct = default) =>
        ExecuteAsync(ScriptSplitter.Split(sql, Kind), maxRows, ct: ct);

    static async Task<List<StatementResult>> ExecuteOneAsync(DbConnection conn, ScriptStatement s, int maxRows, CancellationToken ct)
    {
        var results = new List<StatementResult>();
        var watch = Stopwatch.StartNew();
        StatementResult? current = null;
        StatementResult New(List<ResultColumn>? cols = null) => new() { Sql = s.Text, StartOffset = s.Start, Line = s.Line, Columns = cols ?? [] };
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = s.Text;
            cmd.CommandTimeout = 0;
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            do
            {
                if (reader.FieldCount == 0) continue;
                var cols = new List<ResultColumn>();
                for (int i = 0; i < reader.FieldCount; i++) cols.Add(new(reader.GetName(i), reader.GetDataTypeName(i)));
                current = New(cols);
                while (await reader.ReadAsync(ct))
                {
                    if (current.Rows.Count >= maxRows) { current.Truncated = true; break; }
                    current.Rows.Add(ReadRow(reader));
                }
                current.Elapsed = watch.Elapsed;
                results.Add(current);
                current = null;
                if (results[^1].Truncated) { cmd.Cancel(); break; }
            } while (await reader.NextResultAsync(ct));

            if (!results.Any(r => r.Truncated)) await reader.CloseAsync();
            int affected = reader.RecordsAffected;
            if (results.Count == 0) results.Add(New());
            results[^1].RecordsAffected = affected;
            results[^1].Elapsed = watch.Elapsed;
        }
        catch (Exception ex) when (ex is DbException or OperationCanceledException or InvalidOperationException or IOException or InvalidCastException or FormatException or OverflowException)
        {
            var failed = current ?? New();
            failed.Elapsed = watch.Elapsed;
            if (ct.IsCancellationRequested) { failed.Cancelled = true; failed.Error = "Cancelled."; }
            else failed.Error = Describe(ex);
            results.Add(failed);
        }
        return results;
    }

    public static string Describe(Exception ex) => ex switch
    {
        SqliteException e => $"SQLite error {e.SqliteErrorCode}: {CleanSqlite(e.Message)}",
        MySqlException e => $"MariaDB error {e.Number} ({e.SqlState}): {e.Message}",
        _ => ex.Message,
    };

    static string CleanSqlite(string m)
    {
        int a = m.IndexOf('\''), b = m.LastIndexOf('\'');
        return m.StartsWith("SQLite Error", StringComparison.Ordinal) && a >= 0 && b > a ? m[(a + 1)..b] : m;
    }

    public static object?[] ReadRow(DbDataReader reader)
    {
        var row = new object?[reader.FieldCount];
        for (int i = 0; i < row.Length; i++) row[i] = ReadValue(reader, i);
        return row;
    }

    static object? ReadValue(DbDataReader reader, int i)
    {
        if (reader.IsDBNull(i)) return null;
        object v;
        try { v = reader.GetValue(i); }
        catch (Exception e) when (e is OverflowException or FormatException or InvalidCastException)
        {
            // DECIMAL(65,30) does not fit in System.Decimal
            return reader is MySqlDataReader m ? m.GetMySqlDecimal(i).ToString() : reader.GetString(i);
        }
        return v switch
        {
            DBNull => null,
            MySqlDateTime d => d.IsValidDateTime ? d.GetDateTime()
                : reader.GetDataTypeName(i).Equals("DATE", StringComparison.OrdinalIgnoreCase)
                    ? $"{d.Year:0000}-{d.Month:00}-{d.Day:00}"
                    : $"{d.Year:0000}-{d.Month:00}-{d.Day:00} {d.Hour:00}:{d.Minute:00}:{d.Second:00}",
            _ => v,
        };
    }

    public async Task<List<string>> GetDatabasesAsync()
    {
        if (Kind == DbKind.Sqlite) return ["main"];
        return await UseAsync(async c =>
        {
            var list = new List<string>();
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "SHOW DATABASES";
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) list.Add(r.GetString(0));
            return list;
        });
    }

    public Task ChangeDatabaseAsync(string database) => Kind == DbKind.Sqlite ? Task.CompletedTask
        : UseAsync(async c => { await c.ChangeDatabaseAsync(database); return 0; });

    public Task<DatabaseSchema> GetSchemaAsync(string? database = null) =>
        UseAsync(c => SchemaReader.ReadAsync(c, Kind, database ?? Database));

    public Task<string> GetDdlAsync(string database, string type, string name) =>
        UseAsync(c => SchemaReader.ReadDdlAsync(c, Kind, database, type, name));

    public async ValueTask DisposeAsync()
    {
        // Wait briefly for a running statement, so SQLite is not closed in the middle of a read.
        bool got = await _gate.WaitAsync(3000);
        try { await _connection.DisposeAsync(); }
        catch (Exception e) when (e is DbException or IOException or InvalidOperationException) { }
        finally { if (got) _gate.Release(); }
    }
}
