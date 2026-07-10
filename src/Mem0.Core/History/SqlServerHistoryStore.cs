using System.Text;
using Microsoft.Data.SqlClient;
using Mem0.Models;

namespace Mem0.History;

/// <summary>
/// History store backed by SQL Server 2025/2026, so the entire persistence layer
/// (vectors + audit log) can live in one database.
/// </summary>
public sealed class SqlServerHistoryStore : IHistoryStore
{
    private readonly string _connectionString;
    private readonly string _table;
    private bool _initialized;
    private readonly object _initLock = new();

    public SqlServerHistoryStore(string connectionString, string table = "mem0_history")
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _table = Sanitize(table);
    }

    private void EnsureInitialized(SqlConnection conn)
    {
        if (_initialized) return;
        lock (_initLock)
        {
            if (_initialized) return;
            var sql = $"""
                IF OBJECT_ID(N'[{_table}]', N'U') IS NULL
                CREATE TABLE [{_table}] (
                    [id]         NVARCHAR(64)   NOT NULL PRIMARY KEY,
                    [memory_id]  NVARCHAR(64)   NULL,
                    [old_memory] NVARCHAR(MAX)  NULL,
                    [new_memory] NVARCHAR(MAX)  NULL,
                    [event]      NVARCHAR(16)   NULL,
                    [created_at] DATETIMEOFFSET NULL,
                    [updated_at] DATETIMEOFFSET NULL,
                    [is_deleted] BIT            NULL,
                    [actor_id]   NVARCHAR(256)  NULL,
                    [role]       NVARCHAR(64)   NULL
                );
                """;
            using var cmd = new SqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            _initialized = true;
        }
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
        using var conn = new SqlConnection(_connectionString);
        conn.Open();
        EnsureInitialized(conn);

        var sql = $"""
            INSERT INTO [{_table}] ([id],[memory_id],[old_memory],[new_memory],[event],[created_at],[updated_at],[is_deleted],[actor_id],[role])
            VALUES (@id,@mid,@old,@new,@event,@created,@updated,@deleted,@actor,@role);
            """;
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("@mid", memoryId);
        cmd.Parameters.AddWithValue("@old", (object?)oldMemory ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@new", (object?)newMemory ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@event", @event.ToString().ToUpperInvariant());
        cmd.Parameters.AddWithValue("@created", createdAt);
        cmd.Parameters.AddWithValue("@updated", (object?)updatedAt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@deleted", isDeleted);
        cmd.Parameters.AddWithValue("@actor", (object?)actorId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@role", (object?)role ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<HistoryEntry> Get(string memoryId)
    {
        using var conn = new SqlConnection(_connectionString);
        conn.Open();
        EnsureInitialized(conn);

        var sql = $"""
            SELECT [id],[memory_id],[old_memory],[new_memory],[event],[created_at],[updated_at],[is_deleted],[actor_id],[role]
            FROM [{_table}] WHERE [memory_id] = @mid ORDER BY [created_at] ASC;
            """;
        using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@mid", memoryId);

        var results = new List<HistoryEntry>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new HistoryEntry
            {
                Id = reader.GetString(0),
                MemoryId = reader.IsDBNull(1) ? "" : reader.GetString(1),
                OldMemory = reader.IsDBNull(2) ? null : reader.GetString(2),
                NewMemory = reader.IsDBNull(3) ? null : reader.GetString(3),
                Event = Enum.TryParse<MemoryEvent>(reader.IsDBNull(4) ? "None" : reader.GetString(4), true, out var ev) ? ev : MemoryEvent.None,
                CreatedAt = reader.IsDBNull(5) ? default : reader.GetDateTimeOffset(5),
                UpdatedAt = reader.IsDBNull(6) ? null : reader.GetDateTimeOffset(6),
                IsDeleted = !reader.IsDBNull(7) && reader.GetBoolean(7),
                ActorId = reader.IsDBNull(8) ? null : reader.GetString(8),
                Role = reader.IsDBNull(9) ? null : reader.GetString(9)
            });
        }
        return results;
    }

    public void Reset()
    {
        using var conn = new SqlConnection(_connectionString);
        conn.Open();
        EnsureInitialized(conn);
        using var cmd = new SqlCommand($"DELETE FROM [{_table}];", conn);
        cmd.ExecuteNonQuery();
    }

    private static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
        if (sb.Length == 0) throw new ArgumentException($"Invalid table name '{name}'.");
        return sb.ToString();
    }
}
