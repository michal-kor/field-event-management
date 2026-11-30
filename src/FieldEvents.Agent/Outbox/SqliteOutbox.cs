using System.Text.Json;
using FieldEvents.Agent.Configuration;
using FieldEvents.Contracts;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace FieldEvents.Agent.Outbox;

public sealed record OutboxItem(Guid Id, IngestEventRequest Request, int Attempts);

/// <summary>
/// Durable local queue (store-and-forward). An event is acknowledged to the source ONLY after it is
/// committed here, so from that moment it survives a server outage, a network failure or an Agent restart.
/// </summary>
public interface IOutbox
{
    Task EnqueueAsync(IngestEventRequest request, CancellationToken ct);
    Task<IReadOnlyList<OutboxItem>> GetDueAsync(int max, DateTimeOffset now, CancellationToken ct);
    Task MarkDeliveredAsync(Guid id, CancellationToken ct);
    Task ScheduleRetryAsync(Guid id, int attempts, DateTimeOffset nextAttemptAt, string error, CancellationToken ct);
    Task MoveToDeadLetterAsync(Guid id, string error, CancellationToken ct);
    Task<int> CountPendingAsync(CancellationToken ct);
}

/// <summary>
/// SQLite implementation: an embedded, transactional, single-file DB - no extra server to install or operate
/// next to the Agent. (Alternatives considered: plain files - no atomic updates / querying;
/// a local message broker - too heavy for a single-producer local buffer.)
/// </summary>
public sealed class SqliteOutbox : IOutbox
{
    private const string Pending = "Pending";
    private const string DeadLetter = "DeadLetter";

    private readonly string _connectionString;

    public SqliteOutbox(IOptions<AgentOptions> options, IHostEnvironment env)
    {
        var path = options.Value.Outbox.DatabasePath;
        if (!Path.IsPathRooted(path))
            path = Path.Combine(env.ContentRootPath, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        Initialize();
    }

    private void Initialize()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        // WAL: concurrent reader (forwarder) and writer (ingestion). synchronous stays FULL (default) -
        // a committed event is on disk before we return 202 to the source.
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS outbox (
                id              TEXT    PRIMARY KEY,
                payload         TEXT    NOT NULL,
                created_at      INTEGER NOT NULL,
                attempts        INTEGER NOT NULL DEFAULT 0,
                next_attempt_at INTEGER NOT NULL,
                status          TEXT    NOT NULL,
                last_error      TEXT    NULL
            );
            CREATE INDEX IF NOT EXISTS ix_outbox_due ON outbox(status, next_attempt_at);
            """;
        command.ExecuteNonQuery();
    }

    public async Task EnqueueAsync(IngestEventRequest request, CancellationToken ct)
    {
        var now = request.ReceivedAt.ToUnixTimeMilliseconds();
        await ExecuteAsync("""
            INSERT INTO outbox (id, payload, created_at, attempts, next_attempt_at, status)
            VALUES ($id, $payload, $now, 0, $now, $status)
            """, ct,
            ("$id", request.EventId.ToString()),
            ("$payload", JsonSerializer.Serialize(request)),
            ("$now", now),
            ("$status", Pending));
    }

    public async Task<IReadOnlyList<OutboxItem>> GetDueAsync(int max, DateTimeOffset now, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, payload, attempts FROM outbox
            WHERE status = $status AND next_attempt_at <= $now
            ORDER BY created_at
            LIMIT $max
            """;
        command.Parameters.AddWithValue("$status", Pending);
        command.Parameters.AddWithValue("$now", now.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$max", max);

        var items = new List<OutboxItem>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var request = JsonSerializer.Deserialize<IngestEventRequest>(reader.GetString(1))!;
            items.Add(new OutboxItem(Guid.Parse(reader.GetString(0)), request, reader.GetInt32(2)));
        }
        return items;
    }

    public Task MarkDeliveredAsync(Guid id, CancellationToken ct) =>
        ExecuteAsync("DELETE FROM outbox WHERE id = $id", ct, ("$id", id.ToString()));

    public Task ScheduleRetryAsync(Guid id, int attempts, DateTimeOffset nextAttemptAt, string error, CancellationToken ct) =>
        ExecuteAsync("UPDATE outbox SET attempts = $attempts, next_attempt_at = $next, last_error = $error WHERE id = $id", ct,
            ("$id", id.ToString()),
            ("$attempts", attempts),
            ("$next", nextAttemptAt.ToUnixTimeMilliseconds()),
            ("$error", error));

    /// <summary>Kept (not deleted) for inspection and manual replay - an event is never silently dropped.</summary>
    public Task MoveToDeadLetterAsync(Guid id, string error, CancellationToken ct) =>
        ExecuteAsync("UPDATE outbox SET status = $status, last_error = $error WHERE id = $id", ct,
            ("$id", id.ToString()),
            ("$status", DeadLetter),
            ("$error", error));

    public async Task<int> CountPendingAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM outbox WHERE status = $status";
        command.Parameters.AddWithValue("$status", Pending);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    private async Task ExecuteAsync(string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>Wakes the forwarder as soon as an event is enqueued - low latency without a tight polling loop.</summary>
public sealed class OutboxSignal
{
    private readonly SemaphoreSlim _signal = new(0, 1);

    public void Notify()
    {
        try { _signal.Release(); }
        catch (SemaphoreFullException) { /* already signalled */ }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken ct) => _signal.WaitAsync(timeout, ct);
}
