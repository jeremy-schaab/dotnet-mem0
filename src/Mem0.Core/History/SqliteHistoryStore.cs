using Microsoft.Data.Sqlite;
using Mem0.Models;

namespace Mem0.History;

/// <summary>
/// SQLite-backed history store. Uses a single shared connection so that a
/// ":memory:" database survives across calls.
/// </summary>
public sealed class SqliteHistoryStore : IHistoryStore, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly object _lock = new();

    public SqliteHistoryStore(string dbPath = "mem0_history.db")
    {
        var connectionString = dbPath == ":memory:"
            ? "Data Source=InMemoryHistory;Mode=Memory;Cache=Shared"
            : $"Data Source={dbPath}";

        _connection = new SqliteConnection(connectionString);
        _connection.Open();
        EnsureSchema();
    }

    private void EnsureSchema()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS history (
                id           TEXT PRIMARY KEY,
                memory_id    TEXT,
                old_memory   TEXT,
                new_memory   TEXT,
                event        TEXT,
                created_at   TEXT,
                updated_at   TEXT,
                is_deleted   INTEGER,
                actor_id     TEXT,
                role         TEXT
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public void Add(
        string memoryId,
        string? oldMemory,
        string? newMemory,
        MemoryEvent @event,
        DateTimeOffset createdAt,
        DateTimeOffset? updatedAt = null,
        bool isDeleted = false,
        string? actorId = null,
        string? role = null)
    {
        lock (_lock)
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO history (id, memory_id, old_memory, new_memory, event,
                                     created_at, updated_at, is_deleted, actor_id, role)
                VALUES ($id, $mid, $old, $new, $event, $created, $updated, $deleted, $actor, $role);
                """;
            cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
            cmd.Parameters.AddWithValue("$mid", memoryId);
            cmd.Parameters.AddWithValue("$old", (object?)oldMemory ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$new", (object?)newMemory ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$event", @event.ToString().ToUpperInvariant());
            cmd.Parameters.AddWithValue("$created", createdAt.ToString("o"));
            cmd.Parameters.AddWithValue("$updated", (object?)updatedAt?.ToString("o") ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$deleted", isDeleted ? 1 : 0);
            cmd.Parameters.AddWithValue("$actor", (object?)actorId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$role", (object?)role ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    public IReadOnlyList<HistoryEntry> Get(string memoryId)
    {
        lock (_lock)
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = """
                SELECT id, memory_id, old_memory, new_memory, event, created_at,
                       updated_at, is_deleted, actor_id, role
                FROM history WHERE memory_id = $mid ORDER BY created_at ASC;
                """;
            cmd.Parameters.AddWithValue("$mid", memoryId);

            var results = new List<HistoryEntry>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                results.Add(new HistoryEntry
                {
                    Id = reader.GetString(0),
                    MemoryId = reader.GetString(1),
                    OldMemory = reader.IsDBNull(2) ? null : reader.GetString(2),
                    NewMemory = reader.IsDBNull(3) ? null : reader.GetString(3),
                    Event = Enum.TryParse<MemoryEvent>(reader.GetString(4), true, out var ev) ? ev : MemoryEvent.None,
                    CreatedAt = DateTimeOffset.Parse(reader.GetString(5)),
                    UpdatedAt = reader.IsDBNull(6) ? null : DateTimeOffset.Parse(reader.GetString(6)),
                    IsDeleted = reader.GetInt32(7) == 1,
                    ActorId = reader.IsDBNull(8) ? null : reader.GetString(8),
                    Role = reader.IsDBNull(9) ? null : reader.GetString(9)
                });
            }
            return results;
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = "DELETE FROM history;";
            cmd.ExecuteNonQuery();
        }
    }

    public void Dispose() => _connection.Dispose();
}
