using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Mem0.Configuration;
using Mem0.Models;

namespace Mem0.VectorStores;

/// <summary>
/// Vector store backed by SQL Server 2025/2026's native <c>VECTOR</c> type and
/// <c>VECTOR_DISTANCE('cosine', ...)</c> similarity search.
///
/// Embeddings are stored in a <c>VECTOR(n)</c> column; queries run an exact
/// cosine search (optionally accelerated by a DiskANN vector index). Scores are
/// reported as cosine similarity (1 - cosine distance) so higher is better,
/// matching the rest of the library.
/// </summary>
public sealed class SqlServerVectorStore : IVectorStore
{
    private readonly string _connectionString;
    private readonly string _table;
    private readonly int _dimensions;
    private readonly bool _useVectorIndex;
    private bool _initialized;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    // Scalar payload columns that get their own table columns; everything else
    // is stored in the JSON "metadata" column.
    private static readonly string[] ScalarColumns =
        { "user_id", "agent_id", "run_id", "actor_id", "role" };

    public SqlServerVectorStore(VectorStoreConfig config)
    {
        _connectionString = config.ConnectionString
            ?? throw new InvalidOperationException("VectorStoreConfig.ConnectionString is required for SQL Server.");
        _table = Sanitize(config.CollectionName);
        _dimensions = config.Dimensions > 0 ? config.Dimensions : 1536;
        _useVectorIndex = config.UseVectorIndex;
    }

    private async Task EnsureInitializedAsync(SqlConnection conn, CancellationToken ct)
    {
        if (_initialized) return;
        await _initLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_initialized) return;
            var scalarDdl = string.Join(",\n", ScalarColumns.Select(c => $"    [{c}] NVARCHAR(256) NULL"));
            var sql = $"""
                IF OBJECT_ID(N'[{_table}]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [{_table}] (
                        [id]         NVARCHAR(64)   NOT NULL PRIMARY KEY,
                        [data]       NVARCHAR(MAX)  NULL,
                        [hash]       NVARCHAR(64)   NULL,
                        [created_at] DATETIMEOFFSET NULL,
                        [updated_at] DATETIMEOFFSET NULL,
                {scalarDdl},
                        [metadata]   NVARCHAR(MAX)  NULL,
                        [embedding]  VECTOR({_dimensions}) NULL
                    );
                END
                """;
            await ExecuteAsync(conn, sql, ct).ConfigureAwait(false);

            if (_useVectorIndex)
            {
                var indexSql = $"""
                    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'vec_{_table}')
                        CREATE VECTOR INDEX [vec_{_table}] ON [{_table}]([embedding])
                        WITH (METRIC = 'cosine', TYPE = 'diskann');
                    """;
                await ExecuteAsync(conn, indexSql, ct).ConfigureAwait(false);
            }
            _initialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task InsertAsync(IReadOnlyList<VectorRecord> records, CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureInitializedAsync(conn, cancellationToken).ConfigureAwait(false);

        foreach (var record in records)
        {
            var sql = $"""
                MERGE [{_table}] AS target
                USING (SELECT @id AS id) AS source ON target.[id] = source.id
                WHEN MATCHED THEN UPDATE SET
                    [data] = @data, [hash] = @hash, [created_at] = @created_at, [updated_at] = @updated_at,
                    [user_id] = @user_id, [agent_id] = @agent_id, [run_id] = @run_id,
                    [actor_id] = @actor_id, [role] = @role, [metadata] = @metadata,
                    [embedding] = CAST(@embedding AS VECTOR({_dimensions}))
                WHEN NOT MATCHED THEN INSERT
                    ([id],[data],[hash],[created_at],[updated_at],[user_id],[agent_id],[run_id],[actor_id],[role],[metadata],[embedding])
                    VALUES (@id,@data,@hash,@created_at,@updated_at,@user_id,@agent_id,@run_id,@actor_id,@role,@metadata,
                            CAST(@embedding AS VECTOR({_dimensions})));
                """;
            await using var cmd = new SqlCommand(sql, conn);
            BindPayload(cmd, record.Id, record.Payload, record.Vector);
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<VectorRecord>> SearchAsync(
        float[] queryVector,
        int limit = 10,
        IReadOnlyDictionary<string, object?>? filters = null,
        CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureInitializedAsync(conn, cancellationToken).ConfigureAwait(false);

        var (whereClause, filterParams) = BuildWhere(filters);
        var sql = $"""
            SELECT TOP (@limit) {ProjectionColumns},
                   VECTOR_DISTANCE('cosine', [embedding], CAST(@q AS VECTOR({_dimensions}))) AS distance
            FROM [{_table}]
            {whereClause}
            ORDER BY distance ASC;
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@limit", limit);
        cmd.Parameters.AddWithValue("@q", VectorJson.Serialize(queryVector));
        foreach (var (name, value) in filterParams) cmd.Parameters.AddWithValue(name, value);

        var results = new List<VectorRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var record = ReadRecord(reader, out var distance);
            // cosine distance in [0,2]; report similarity so higher == closer.
            record.Score = 1.0 - distance;
            results.Add(record);
        }
        return results;
    }

    public async Task<VectorRecord?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureInitializedAsync(conn, cancellationToken).ConfigureAwait(false);

        var sql = $"SELECT {ProjectionColumns}, 0.0 AS distance FROM [{_table}] WHERE [id] = @id;";
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", id);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return ReadRecord(reader, out _);
        return null;
    }

    public async Task UpdateAsync(string id, float[]? vector, Dictionary<string, object?>? payload, CancellationToken cancellationToken = default)
    {
        var existing = await GetAsync(id, cancellationToken).ConfigureAwait(false);
        if (existing is null) return;

        var newPayload = payload ?? existing.Payload;
        var newVector = vector ?? existing.Vector;
        await InsertAsync(new[] { new VectorRecord(id, newVector, newPayload) }, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureInitializedAsync(conn, cancellationToken).ConfigureAwait(false);

        await using var cmd = new SqlCommand($"DELETE FROM [{_table}] WHERE [id] = @id;", conn);
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<VectorRecord>> ListAsync(
        IReadOnlyDictionary<string, object?>? filters = null,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureInitializedAsync(conn, cancellationToken).ConfigureAwait(false);

        var (whereClause, filterParams) = BuildWhere(filters);
        var top = limit == int.MaxValue ? "" : "TOP (@limit) ";
        var sql = $"SELECT {top}{ProjectionColumns}, 0.0 AS distance FROM [{_table}] {whereClause} ORDER BY [created_at] DESC;";

        await using var cmd = new SqlCommand(sql, conn);
        if (limit != int.MaxValue) cmd.Parameters.AddWithValue("@limit", limit);
        foreach (var (name, value) in filterParams) cmd.Parameters.AddWithValue(name, value);

        var results = new List<VectorRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            results.Add(ReadRecord(reader, out _));
        return results;
    }

    public async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureInitializedAsync(conn, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(conn, $"DELETE FROM [{_table}];", cancellationToken).ConfigureAwait(false);
    }

    private const string ProjectionColumns =
        "[id],[data],[hash],[created_at],[updated_at],[user_id],[agent_id],[run_id],[actor_id],[role],[metadata],CAST([embedding] AS NVARCHAR(MAX)) AS embedding_json";

    private static (string where, List<(string, object)> parameters) BuildWhere(IReadOnlyDictionary<string, object?>? filters)
    {
        if (filters is null || filters.Count == 0) return ("", new());

        var clauses = new List<string>();
        var parameters = new List<(string, object)>();
        var i = 0;
        foreach (var (key, value) in filters)
        {
            if (value is null) continue;
            if (!ScalarColumns.Contains(key)) continue; // only scoped columns are filterable
            var p = $"@f{i++}";
            clauses.Add($"[{key}] = {p}");
            parameters.Add((p, value.ToString() ?? string.Empty));
        }
        return clauses.Count == 0 ? ("", parameters) : ("WHERE " + string.Join(" AND ", clauses), parameters);
    }

    private static void BindPayload(SqlCommand cmd, string id, IReadOnlyDictionary<string, object?> payload, float[] vector)
    {
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@data", Value(payload, "data"));
        cmd.Parameters.AddWithValue("@hash", Value(payload, "hash"));
        cmd.Parameters.AddWithValue("@created_at", Value(payload, "created_at"));
        cmd.Parameters.AddWithValue("@updated_at", Value(payload, "updated_at"));
        foreach (var col in ScalarColumns)
            cmd.Parameters.AddWithValue($"@{col}", Value(payload, col));

        var extra = payload
            .Where(kv => kv.Key is not ("data" or "hash" or "created_at" or "updated_at")
                         && !ScalarColumns.Contains(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value);
        cmd.Parameters.AddWithValue("@metadata", extra.Count > 0 ? JsonSerializer.Serialize(extra) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("@embedding", VectorJson.Serialize(vector));
    }

    private static object Value(IReadOnlyDictionary<string, object?> payload, string key) =>
        payload.TryGetValue(key, out var v) && v is not null ? v.ToString()! : DBNull.Value;

    private static VectorRecord ReadRecord(SqlDataReader reader, out double distance)
    {
        var payload = new Dictionary<string, object?>();
        AddIfPresent(reader, "data", payload);
        AddIfPresent(reader, "hash", payload);
        AddIfPresent(reader, "created_at", payload);
        AddIfPresent(reader, "updated_at", payload);
        foreach (var col in ScalarColumns) AddIfPresent(reader, col, payload);

        var metaOrdinal = reader.GetOrdinal("metadata");
        if (!reader.IsDBNull(metaOrdinal))
        {
            var json = reader.GetString(metaOrdinal);
            foreach (var kv in JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? new())
                payload[kv.Key] = kv.Value;
        }

        var embeddingOrdinal = reader.GetOrdinal("embedding_json");
        var vector = reader.IsDBNull(embeddingOrdinal)
            ? Array.Empty<float>()
            : VectorJson.Deserialize(reader.GetString(embeddingOrdinal));

        var distOrdinal = reader.GetOrdinal("distance");
        distance = reader.IsDBNull(distOrdinal) ? 0 : Convert.ToDouble(reader.GetValue(distOrdinal));

        return new VectorRecord(reader.GetString(reader.GetOrdinal("id")), vector, payload);
    }

    private static void AddIfPresent(SqlDataReader reader, string column, Dictionary<string, object?> payload)
    {
        var ordinal = reader.GetOrdinal(column);
        if (!reader.IsDBNull(ordinal)) payload[column] = reader.GetValue(ordinal).ToString();
    }

    private static async Task ExecuteAsync(SqlConnection conn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Allow only safe identifier characters for the table name.</summary>
    private static string Sanitize(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
        if (sb.Length == 0) throw new ArgumentException($"Invalid collection name '{name}'.");
        return sb.ToString();
    }
}
