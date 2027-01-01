using Bloodlight.Core.Models;
using Microsoft.Data.Sqlite;

namespace Bloodlight.Indexing;

/// <summary>
/// SQLite index store with WAL mode for fast incremental updates and low-latency startup reads.
/// </summary>
public sealed class SqliteIndexStore : IDisposable
{
    private readonly string _connectionString;
    private readonly Lock _lock = new();

    public string DatabasePath { get; }

    public SqliteIndexStore(string databasePath)
    {
        DatabasePath = databasePath;
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = $"Data Source={databasePath};Cache=Shared";
        Initialize();
    }

    private void Initialize()
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode=WAL;
                PRAGMA synchronous=NORMAL;
                CREATE TABLE IF NOT EXISTS entries (
                    id TEXT PRIMARY KEY,
                    kind INTEGER NOT NULL,
                    name TEXT NOT NULL,
                    path TEXT NOT NULL,
                    description TEXT,
                    aliases TEXT,
                    size_bytes INTEGER NOT NULL DEFAULT 0,
                    last_modified_ticks INTEGER NOT NULL DEFAULT 0,
                    launch_count INTEGER NOT NULL DEFAULT 0
                );
                CREATE INDEX IF NOT EXISTS idx_entries_name ON entries(name COLLATE NOCASE);
                CREATE INDEX IF NOT EXISTS idx_entries_path ON entries(path COLLATE NOCASE);
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public List<IndexEntry> LoadAll()
    {
        lock (_lock)
        {
            var list = new List<IndexEntry>(1024);
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, kind, name, path, description, aliases, size_bytes, last_modified_ticks, launch_count FROM entries";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new IndexEntry(
                    Id: r.GetString(0),
                    Kind: (ResultKind)r.GetInt32(1),
                    Name: r.GetString(2),
                    Path: r.GetString(3),
                    Description: r.IsDBNull(4) ? null : r.GetString(4),
                    Aliases: r.IsDBNull(5) ? null : r.GetString(5),
                    SizeBytes: r.GetInt64(6),
                    LastModifiedUtcTicks: r.GetInt64(7),
                    LaunchCount: r.GetInt32(8)
                ));
            }
            return list;
        }
    }

    public void ReplaceAll(IReadOnlyList<IndexEntry> entries)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            // Preserve launch counts across reindexes
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (var getCounts = conn.CreateCommand())
            {
                getCounts.Transaction = tx;
                getCounts.CommandText = "SELECT path, launch_count FROM entries WHERE launch_count > 0";
                using var r = getCounts.ExecuteReader();
                while (r.Read()) counts[r.GetString(0)] = r.GetInt32(1);
            }

            using (var clear = conn.CreateCommand())
            {
                clear.Transaction = tx;
                clear.CommandText = "DELETE FROM entries";
                clear.ExecuteNonQuery();
            }

            using (var ins = conn.CreateCommand())
            {
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT OR REPLACE INTO entries
                    (id, kind, name, path, description, aliases, size_bytes, last_modified_ticks, launch_count)
                    VALUES ($id, $kind, $name, $path, $desc, $aliases, $size, $mtime, $lc)
                    """;
                var pId = ins.Parameters.Add("$id", SqliteType.Text);
                var pKind = ins.Parameters.Add("$kind", SqliteType.Integer);
                var pName = ins.Parameters.Add("$name", SqliteType.Text);
                var pPath = ins.Parameters.Add("$path", SqliteType.Text);
                var pDesc = ins.Parameters.Add("$desc", SqliteType.Text);
                var pAliases = ins.Parameters.Add("$aliases", SqliteType.Text);
                var pSize = ins.Parameters.Add("$size", SqliteType.Integer);
                var pMtime = ins.Parameters.Add("$mtime", SqliteType.Integer);
                var pLc = ins.Parameters.Add("$lc", SqliteType.Integer);

                foreach (var e in entries)
                {
                    pId.Value = e.Id;
                    pKind.Value = (int)e.Kind;
                    pName.Value = e.Name;
                    pPath.Value = e.Path;
                    pDesc.Value = (object?)e.Description ?? DBNull.Value;
                    pAliases.Value = (object?)e.Aliases ?? DBNull.Value;
                    pSize.Value = e.SizeBytes;
                    pMtime.Value = e.LastModifiedUtcTicks;
                    pLc.Value = counts.TryGetValue(e.Path, out var c) ? c : e.LaunchCount;
                    ins.ExecuteNonQuery();
                }
            }

            tx.Commit();
        }
    }

    public void IncrementLaunchCount(string path)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE entries SET launch_count = launch_count + 1 WHERE path = $p COLLATE NOCASE";
            cmd.Parameters.AddWithValue("$p", path);
            cmd.ExecuteNonQuery();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM entries; VACUUM;";
            cmd.ExecuteNonQuery();
        }
    }

    public void Dispose() { }
}
