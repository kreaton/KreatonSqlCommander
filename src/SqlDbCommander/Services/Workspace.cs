using System.Collections.ObjectModel;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SqlDbCommander.Controls;
using SqlDbCommander.Core.Ai;
using SqlDbCommander.Core.Data;

namespace SqlDbCommander.Services;

public sealed class AppSettings
{
    public bool DarkTheme { get; set; } = true;
    public double EditorFontSize { get; set; } = 14;
    public int RowLimit { get; set; } = 10000;
    public bool ConfirmDangerous { get; set; } = true;
    public bool KeepHistory { get; set; } = true;
    public bool AutoComplete { get; set; } = true;
    public string ClaudeModel { get; set; } = ClaudeClient.DefaultModel;
    /// <summary>Encrypted with DPAPI for the current Windows user.</summary>
    public string? ProtectedApiKey { get; set; }
}

public sealed record HistoryEntry(DateTime Time, string Connection, DbKind Kind, string Sql, bool Failed)
{
    public string Title => string.Join(' ', Sql.Split((char[]?)null, 40, StringSplitOptions.RemoveEmptyEntries));
    public string Detail => $"{Time:g}  {Connection}{(Failed ? "  (failed)" : "")}";
}

public static class Secret
{
    // The app's old name, kept: with another value the saved passwords and API key can't be decrypted.
    static readonly byte[] Salt = "KreatonSqlCommander.v1"u8.ToArray();
    public static string? Protect(string? s) => string.IsNullOrEmpty(s) ? null : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(s), Salt, DataProtectionScope.CurrentUser));
    /// <summary>Null when the value was stored by another user or PC.</summary>
    public static string? Unprotect(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(s), Salt, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return null; }
    }
}

/// <summary>An open connection in the explorer, with a cache of the schema for each database.</summary>
public sealed class LiveConnection(ConnectionProfile profile, DbSession session)
{
    readonly Dictionary<string, Task<DatabaseSchema>> _schemas = [];
    DbSession _session = session;
    public ConnectionProfile Profile => profile;
    public string Version { get; } = session.ServerVersion;
    public string DefaultDatabase { get; } = session.Database;
    public List<string> Databases { get; private set; } = [];
    public event Action<string>? SchemaChanged;

    public async Task<DbSession> SessionAsync()
    {
        // Servers close idle connections, so open a new one when needed
        if (!_session.IsOpen) { await _session.DisposeAsync(); _session = await DbSession.OpenAsync(profile, DefaultDatabase.Length > 0 ? DefaultDatabase : null); }
        return _session;
    }
    public async Task LoadDatabasesAsync() => Databases = await (await SessionAsync()).GetDatabasesAsync();

    public async Task<DatabaseSchema> SchemaAsync(string database)
    {
        if (!_schemas.TryGetValue(database, out var task)) _schemas[database] = task = Load();
        try { return await task; }
        catch { _schemas.Remove(database); throw; }
        async Task<DatabaseSchema> Load() => await (await SessionAsync()).GetSchemaAsync(database);
    }
    /// <summary>The schema if it is already loaded. Never waits.</summary>
    public DatabaseSchema? Cached(string database) => _schemas.TryGetValue(database, out var t) && t.IsCompletedSuccessfully ? t.Result : null;

    public async Task RefreshAsync(string database)
    {
        _schemas.Remove(database);
        await SchemaAsync(database);
        SchemaChanged?.Invoke(database);
    }
    public Task<DbSession> OpenSessionAsync(string? database, CancellationToken ct = default) => DbSession.OpenAsync(profile, string.IsNullOrEmpty(database) ? null : database, ct);
    public ValueTask CloseAsync() => _session.DisposeAsync();
}

public static class Workspace
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kreaton", "SqlCommander");
    public static AppSettings Settings { get; private set; } = new();
    public static ObservableCollection<ConnectionProfile> Profiles { get; private set; } = [];
    public static ObservableCollection<HistoryEntry> History { get; private set; } = [];
    static readonly Dictionary<Guid, LiveConnection> Live = [];
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public static event Action<LiveConnection>? Connected;
    public static event Action<LiveConnection>? Disconnected;
    public static event Action? SettingsChanged;

    public static void Load()
    {
        Directory.CreateDirectory(Folder);
        Settings = Read<AppSettings>("settings.json") ?? new();
        Profiles = Read<ObservableCollection<ConnectionProfile>>("connections.json") ?? [];
        History = Read<ObservableCollection<HistoryEntry>>("history.json") ?? [];
    }

    static T? Read<T>(string name) where T : class
    {
        var path = Path.Combine(Folder, name);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<T>(File.ReadAllText(path)); }
        catch (JsonException)
        {
            // Keep the damaged file so nothing is lost, and start fresh
            File.Copy(path, path + ".damaged", true);
            return null;
        }
    }

    static void Write<T>(string name, T value)
    {
        var path = Path.Combine(Folder, name);
        try { File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value, Json)); File.Move(path + ".tmp", path, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void SaveSettings() { Write("settings.json", Settings); SettingsChanged?.Invoke(); }
    public static void SaveProfiles() => Write("connections.json", Profiles);

    public static void AddHistory(HistoryEntry e)
    {
        if (!Settings.KeepHistory) return;
        if (History.Count > 0 && History[0].Sql == e.Sql) History.RemoveAt(0);
        History.Insert(0, e);
        while (History.Count > 500) History.RemoveAt(History.Count - 1);
        Write("history.json", History);
    }
    public static void ClearHistory() { History.Clear(); Write("history.json", History); }

    public static LiveConnection? Find(ConnectionProfile p) => Live.GetValueOrDefault(p.Id);

    /// <summary>Connects, asking for the password when none is stored. Returns null if the user cancels or it fails.</summary>
    public static async Task<LiveConnection?> ConnectAsync(ConnectionProfile p)
    {
        if (Live.TryGetValue(p.Id, out var open)) return open;
        if (p.Kind == DbKind.Sqlite && !File.Exists(p.FilePath)) { Msg.Info($"The file does not exist:\n{p.FilePath}", p.Name); return null; }
        if (p.Kind == DbKind.MariaDb && p.Password is null)
        {
            p.Password = Secret.Unprotect(p.ProtectedPassword);
            if (p.Password is null)
            {
                p.Password = Msg.Prompt(p.Name, $"Password for {p.User} on {p.Host}:", password: true);
                if (p.Password is null) return null;
            }
        }
        try
        {
            var live = new LiveConnection(p, await DbSession.OpenAsync(p));
            await live.LoadDatabasesAsync();
            // Two tabs may have asked at the same time
            if (Live.TryGetValue(p.Id, out var other)) { await live.CloseAsync(); return other; }
            Live[p.Id] = live;
            Connected?.Invoke(live);
            return live;
        }
        catch (Exception e)
        {
            if (p.ProtectedPassword is null) p.Password = null; // ask again next time
            Msg.Error(e, $"Could not connect to {p.Name}");
            return null;
        }
    }

    public static async Task DisconnectAsync(LiveConnection c)
    {
        Live.Remove(c.Profile.Id);
        if (!c.Profile.SavePassword) c.Profile.Password = null;
        Disconnected?.Invoke(c);
        await c.CloseAsync();
    }

    public static ConnectionProfile AddSqlite(string path)
    {
        path = Path.GetFullPath(path);
        var p = Profiles.FirstOrDefault(x => x.Kind == DbKind.Sqlite && x.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (p != null) return p;
        p = new ConnectionProfile { Kind = DbKind.Sqlite, FilePath = path, Name = Path.GetFileNameWithoutExtension(path) };
        Profiles.Add(p);
        SaveProfiles();
        return p;
    }

    public static ClaudeClient? Claude() => Secret.Unprotect(Settings.ProtectedApiKey) is { } key ? new ClaudeClient(Http, key, Settings.ClaudeModel) : null;
}
