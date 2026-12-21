using System.Data;
using MySqlConnector;

namespace Sxs.KeyServer;

/// <summary>
/// 중앙 MariaDB 저장소. 시각은 UTC 로 둔다 (DATETIME · 초 단위).
/// 키 하나를 쓰는 일은 거래(transaction) 안에서 키 줄을 <c>FOR UPDATE</c> 로 잠근다 — 같은 키로 두 PC 가 동시에 와도 PC 수를 넘지 않게.
/// </summary>
public sealed class MySqlKeyStore(string connectionString) : IKeyStore
{
    public const string Schema = """
        CREATE TABLE IF NOT EXISTS sxs_keys (
          id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
          hash CHAR(64) NOT NULL,
          tail CHAR(5) NOT NULL,
          who VARCHAR(80) NOT NULL,
          note VARCHAR(400) NOT NULL DEFAULT '',
          created DATETIME NOT NULL,
          until DATETIME NULL,
          max_devices INT NOT NULL,
          revoked DATETIME NULL,
          UNIQUE KEY uq_sxs_keys_hash (hash)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS sxs_devices (
          key_id BIGINT NOT NULL,
          device CHAR(32) NOT NULL,
          first_seen DATETIME NOT NULL,
          last_seen DATETIME NOT NULL,
          version VARCHAR(40) NOT NULL DEFAULT '',
          platform VARCHAR(16) NOT NULL DEFAULT '',
          released DATETIME NULL,
          PRIMARY KEY (key_id, device),
          CONSTRAINT fk_sxs_devices_key FOREIGN KEY (key_id) REFERENCES sxs_keys (id) ON DELETE CASCADE
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS sxs_attempts (
          id BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY,
          key_id BIGINT NOT NULL,
          device CHAR(32) NOT NULL,
          at DATETIME NOT NULL,
          code VARCHAR(32) NOT NULL,
          version VARCHAR(40) NOT NULL DEFAULT '',
          platform VARCHAR(16) NOT NULL DEFAULT '',
          KEY ix_sxs_attempts_key_at (key_id, at),
          KEY ix_sxs_attempts_at (at),
          CONSTRAINT fk_sxs_attempts_key FOREIGN KEY (key_id) REFERENCES sxs_keys (id) ON DELETE CASCADE
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
        """;

    private const string KeyColumns = "id, hash, tail, who, note, created, until, max_devices, revoked";
    private const string DeviceColumns = "key_id, device, first_seen, last_seen, version, platform, released";

    public async Task EnsureSchemaAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand(Schema, db);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<KeyRecord> AddKeyAsync(KeyRecord key, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand(
            "INSERT INTO sxs_keys (hash, tail, who, note, created, until, max_devices, revoked) VALUES (@hash, @tail, @who, @note, @created, @until, @max, @revoked)", db);
        cmd.Parameters.AddWithValue("@hash", key.Hash);
        cmd.Parameters.AddWithValue("@tail", key.Tail);
        cmd.Parameters.AddWithValue("@who", key.Who);
        cmd.Parameters.AddWithValue("@note", key.Note);
        cmd.Parameters.AddWithValue("@created", Utc(key.Created));
        cmd.Parameters.AddWithValue("@until", Utc(key.Until));
        cmd.Parameters.AddWithValue("@max", key.MaxDevices);
        cmd.Parameters.AddWithValue("@revoked", Utc(key.Revoked));
        await cmd.ExecuteNonQueryAsync(ct);
        return key with { Id = cmd.LastInsertedId, Created = Second(key.Created), Until = Second(key.Until), Revoked = Second(key.Revoked) };
    }

    public async Task<IReadOnlyList<KeyRecord>> KeysAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand($"SELECT {KeyColumns} FROM sxs_keys ORDER BY id DESC", db);
        return await ReadAllAsync(cmd, ReadKey, ct);
    }

    public async Task<KeyRecord?> FindAsync(long id, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand($"SELECT {KeyColumns} FROM sxs_keys WHERE id = @id", db);
        cmd.Parameters.AddWithValue("@id", id);
        return (await ReadAllAsync(cmd, ReadKey, ct)).FirstOrDefault();
    }

    public async Task<IReadOnlyList<DeviceRecord>> AllDevicesAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand($"SELECT {DeviceColumns} FROM sxs_devices", db);
        return await ReadAllAsync(cmd, ReadDevice, ct);
    }

    public async Task<IReadOnlyList<DeviceRecord>> DevicesAsync(long keyId, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand($"SELECT {DeviceColumns} FROM sxs_devices WHERE key_id = @key ORDER BY last_seen DESC", db);
        cmd.Parameters.AddWithValue("@key", keyId);
        return await ReadAllAsync(cmd, ReadDevice, ct);
    }

    public async Task<IReadOnlyList<AttemptRecord>> AttemptsAsync(long? keyId, DateTimeOffset since, int limit, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand(
            "SELECT key_id, device, at, code, version, platform FROM sxs_attempts WHERE (@key IS NULL OR key_id = @key) AND at >= @since ORDER BY at DESC, id DESC LIMIT @limit", db);
        cmd.Parameters.AddWithValue("@key", (object?)keyId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@since", Utc(since));
        cmd.Parameters.AddWithValue("@limit", limit);
        return await ReadAllAsync(cmd, r => new AttemptRecord
        {
            KeyId = r.GetInt64(0),
            Device = r.GetString(1),
            At = FromUtc(r.GetDateTime(2)),
            Code = r.GetString(3),
            Version = r.GetString(4),
            Platform = r.GetString(5),
        }, ct);
    }

    public async Task<bool> UpdateKeyAsync(KeyRecord key, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand(
            "UPDATE sxs_keys SET who = @who, note = @note, until = @until, max_devices = @max, revoked = @revoked WHERE id = @id", db);
        cmd.Parameters.AddWithValue("@id", key.Id);
        cmd.Parameters.AddWithValue("@who", key.Who);
        cmd.Parameters.AddWithValue("@note", key.Note);
        cmd.Parameters.AddWithValue("@until", Utc(key.Until));
        cmd.Parameters.AddWithValue("@max", key.MaxDevices);
        cmd.Parameters.AddWithValue("@revoked", Utc(key.Revoked));
        // 바뀐 것이 없어도 줄을 찾았으면 된 것으로 (UseAffectedRows=false 가 기본 — 찾은 줄 수)
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<bool> ReleaseDeviceAsync(long keyId, string device, DateTimeOffset at, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("UPDATE sxs_devices SET released = @at WHERE key_id = @key AND device = @device", db);
        cmd.Parameters.AddWithValue("@key", keyId);
        cmd.Parameters.AddWithValue("@device", device);
        cmd.Parameters.AddWithValue("@at", Utc(at));
        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    public async Task<T> WithKeyAsync<T>(string hash, Func<IKeyLock?, Task<T>> work, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        KeyRecord? key;
        await using (var find = new MySqlCommand($"SELECT {KeyColumns} FROM sxs_keys WHERE hash = @hash FOR UPDATE", db, tx))
        {
            find.Parameters.AddWithValue("@hash", hash);
            key = (await ReadAllAsync(find, ReadKey, ct)).FirstOrDefault();
        }
        if (key is null)
        {
            var none = await work(null);
            await tx.CommitAsync(ct);
            return none;
        }
        List<DeviceRecord> devices;
        await using (var list = new MySqlCommand($"SELECT {DeviceColumns} FROM sxs_devices WHERE key_id = @key", db, tx))
        {
            list.Parameters.AddWithValue("@key", key.Id);
            devices = [.. await ReadAllAsync(list, ReadDevice, ct)];
        }
        var held = new Held(db, tx, key, devices);
        T result = await work(held);   // 던지면 거래가 되돌려진다 (await using 이 Rollback)
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<int> TrimAttemptsAsync(DateTimeOffset before, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await using var cmd = new MySqlCommand("DELETE FROM sxs_attempts WHERE at < @before", db);
        cmd.Parameters.AddWithValue("@before", Utc(before));
        return await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<MySqlConnection> OpenAsync(CancellationToken ct)
    {
        var db = new MySqlConnection(connectionString);
        await db.OpenAsync(ct);
        return db;
    }

    private static async Task<IReadOnlyList<T>> ReadAllAsync<T>(MySqlCommand cmd, Func<MySqlDataReader, T> read, CancellationToken ct)
    {
        var list = new List<T>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) list.Add(read(reader));
        return list;
    }

    private static KeyRecord ReadKey(MySqlDataReader r) => new()
    {
        Id = r.GetInt64(0),
        Hash = r.GetString(1),
        Tail = r.GetString(2),
        Who = r.GetString(3),
        Note = r.GetString(4),
        Created = FromUtc(r.GetDateTime(5)),
        Until = r.IsDBNull(6) ? null : FromUtc(r.GetDateTime(6)),
        MaxDevices = r.GetInt32(7),
        Revoked = r.IsDBNull(8) ? null : FromUtc(r.GetDateTime(8)),
    };

    private static DeviceRecord ReadDevice(MySqlDataReader r) => new()
    {
        KeyId = r.GetInt64(0),
        Device = r.GetString(1),
        FirstSeen = FromUtc(r.GetDateTime(2)),
        LastSeen = FromUtc(r.GetDateTime(3)),
        Version = r.GetString(4),
        Platform = r.GetString(5),
        Released = r.IsDBNull(6) ? null : FromUtc(r.GetDateTime(6)),
    };

    private static DateTime Utc(DateTimeOffset at) => DateTime.SpecifyKind(Second(at).UtcDateTime, DateTimeKind.Unspecified);

    private static object Utc(DateTimeOffset? at) => at is { } a ? Utc(a) : DBNull.Value;

    private static DateTimeOffset FromUtc(DateTime at) => new(DateTime.SpecifyKind(at, DateTimeKind.Utc));

    private static DateTimeOffset Second(DateTimeOffset at) => DateTimeOffset.FromUnixTimeSeconds(at.ToUnixTimeSeconds());

    private static DateTimeOffset? Second(DateTimeOffset? at) => at is { } a ? Second(a) : null;

    private sealed class Held(MySqlConnection db, MySqlTransaction tx, KeyRecord key, List<DeviceRecord> devices) : IKeyLock
    {
        public KeyRecord Key { get; } = key;
        public IReadOnlyList<DeviceRecord> Devices => devices;

        public async Task SaveDeviceAsync(DeviceRecord device, CancellationToken ct)
        {
            await using var cmd = new MySqlCommand(
                """
                INSERT INTO sxs_devices (key_id, device, first_seen, last_seen, version, platform, released)
                VALUES (@key, @device, @first, @last, @version, @platform, @released)
                ON DUPLICATE KEY UPDATE last_seen = VALUES(last_seen), version = VALUES(version), platform = VALUES(platform), released = VALUES(released)
                """, db, tx);
            cmd.Parameters.AddWithValue("@key", device.KeyId);
            cmd.Parameters.AddWithValue("@device", device.Device);
            cmd.Parameters.AddWithValue("@first", Utc(device.FirstSeen));
            cmd.Parameters.AddWithValue("@last", Utc(device.LastSeen));
            cmd.Parameters.AddWithValue("@version", device.Version);
            cmd.Parameters.AddWithValue("@platform", device.Platform);
            cmd.Parameters.AddWithValue("@released", Utc(device.Released));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        public async Task AddAttemptAsync(AttemptRecord attempt, CancellationToken ct)
        {
            await using var cmd = new MySqlCommand(
                "INSERT INTO sxs_attempts (key_id, device, at, code, version, platform) VALUES (@key, @device, @at, @code, @version, @platform)", db, tx);
            cmd.Parameters.AddWithValue("@key", attempt.KeyId);
            cmd.Parameters.AddWithValue("@device", attempt.Device);
            cmd.Parameters.AddWithValue("@at", Utc(attempt.At));
            cmd.Parameters.AddWithValue("@code", attempt.Code);
            cmd.Parameters.AddWithValue("@version", attempt.Version);
            cmd.Parameters.AddWithValue("@platform", attempt.Platform);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }
}
