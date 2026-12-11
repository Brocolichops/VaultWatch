using Microsoft.Data.Sqlite;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace VaultWatch;

public sealed class VaultWatchDatabase
{
    private const int CurrentSchemaVersion = 4;
    private static readonly string[] ModuleTableNames =
    {
        "CameraEvents",
        "GlassBreakEvents",
        "MotionEvents",
        "SosEvents",
        "ThermalEvents",
        "EntryContactEvents",
        "SmokeDetectorEvents",
        "VaultVibrationEvents"
    };
    private readonly string connectionString;

    public VaultWatchDatabase(string? databasePath = null, string? seedDatabasePath = null)
    {
        databasePath ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VaultWatch",
            "vaultwatch.db");
        seedDatabasePath ??= Path.Combine(AppContext.BaseDirectory, "vaultwatch.db");

        string? databaseDirectory = Path.GetDirectoryName(databasePath);
        if (databaseDirectory is null)
        {
            throw new IOException("The database storage path is invalid.");
        }

        Directory.CreateDirectory(databaseDirectory);
        if (!File.Exists(databasePath))
        {
            if (!File.Exists(seedDatabasePath))
            {
                throw new FileNotFoundException("The bundled VaultWatch SQLite database seed was not found.", seedDatabasePath);
            }

            File.Copy(seedDatabasePath, databasePath);
        }

        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite
        }.ToString();
        InitializeSchema();
    }

    public bool Authenticate(string username, string password, string requiredRole)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT PasswordSalt, PasswordHash, Role FROM Users WHERE Username = $username COLLATE NOCASE;";
        command.Parameters.AddWithValue("$username", username);

        using SqliteDataReader reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return false;
        }

        byte[] salt = Convert.FromBase64String(reader.GetString(0));
        byte[] expectedHash = Convert.FromBase64String(reader.GetString(1));
        string role = reader.GetString(2);
        byte[] suppliedHash = HashPassword(password, salt);
        return CryptographicOperations.FixedTimeEquals(suppliedHash, expectedHash)
            && string.Equals(role, requiredRole, StringComparison.OrdinalIgnoreCase);
    }

    public void LogDeviceMessage(DeviceMessage message, string actor)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.Parameters.AddWithValue("$occurredAtUtc", message.Time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$deviceId", message.DeviceId);
        command.Parameters.AddWithValue("$messageType", message.MessageType);
        command.Parameters.AddWithValue("$value", message.Value);
        command.Parameters.AddWithValue("$status", message.Status);
        command.Parameters.AddWithValue("$actor", actor);

        if (string.Equals(message.ModuleName, "DoorLock", StringComparison.OrdinalIgnoreCase))
        {
            (string action, string result) = ParseClientAction(message);
            command.CommandText = """
                INSERT INTO ClientEvents (OccurredAtUtc, DeviceId, Action, Result, Actor, Details)
                VALUES ($occurredAtUtc, $deviceId, $action, $result, $actor, $value);
                """;
            command.Parameters.AddWithValue("$action", action);
            command.Parameters.AddWithValue("$result", result);
        }
        else
        {
            string tableName = GetModuleTableName(message.ModuleName);
            command.CommandText = $"""
                INSERT INTO {tableName} (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor, Tick, NumericValue)
                VALUES ($occurredAtUtc, $deviceId, $messageType, $value, $status, $actor, $tick, $numericValue);
                """;
            if (message is TelemetryMessage telemetry)
            {
                command.Parameters.AddWithValue("$tick", telemetry.Tick);
                command.Parameters.AddWithValue("$numericValue", telemetry.NumericValue);
            }
            else
            {
                command.Parameters.AddWithValue("$tick", DBNull.Value);
                command.Parameters.AddWithValue("$numericValue", DBNull.Value);
            }
        }

        command.ExecuteNonQuery();
    }

    public void LogClientEvent(string deviceId, string action, string result, string actor, string details)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO ClientEvents (OccurredAtUtc, DeviceId, Action, Result, Actor, Details)
            VALUES ($occurredAtUtc, $deviceId, $action, $result, $actor, $details);
            """;
        command.Parameters.AddWithValue("$occurredAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$deviceId", deviceId);
        command.Parameters.AddWithValue("$action", action);
        command.Parameters.AddWithValue("$result", result);
        command.Parameters.AddWithValue("$actor", actor);
        command.Parameters.AddWithValue("$details", details);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<DeviceSettings> GetDeviceSettings()
    {
        List<DeviceSettings> settings = new List<DeviceSettings>();
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT DeviceId, ModuleName, Threshold, Sensitivity FROM DeviceSettings ORDER BY DeviceId;";
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            settings.Add(new DeviceSettings(reader.GetString(0), reader.GetString(1), reader.GetDouble(2), reader.GetInt32(3)));
        }

        return settings;
    }

    public void SaveDeviceSettings(DeviceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(settings.DeviceId) || string.IsNullOrWhiteSpace(settings.ModuleName))
        {
            throw new ArgumentException("Device ID and module name are required.", nameof(settings));
        }

        if (!double.IsFinite(settings.Threshold))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "The threshold must be a finite number.");
        }

        if (settings.Sensitivity is < 1 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "Sensitivity must be between 1 and 10.");
        }

        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO DeviceSettings (DeviceId, ModuleName, Threshold, Sensitivity)
            VALUES ($deviceId, $moduleName, $threshold, $sensitivity)
            ON CONFLICT(DeviceId) DO UPDATE SET
                ModuleName = excluded.ModuleName,
                Threshold = excluded.Threshold,
                Sensitivity = excluded.Sensitivity;
            """;
        command.Parameters.AddWithValue("$deviceId", settings.DeviceId);
        command.Parameters.AddWithValue("$moduleName", settings.ModuleName);
        command.Parameters.AddWithValue("$threshold", settings.Threshold);
        command.Parameters.AddWithValue("$sensitivity", settings.Sensitivity);
        command.ExecuteNonQuery();
    }

    public void LogSecurityEvent(string eventType, string actor, string details)
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO SecurityEvents (OccurredAtUtc, EventType, Actor, Details)
            VALUES ($occurredAtUtc, $eventType, $actor, $details);
            """;
        command.Parameters.AddWithValue("$occurredAtUtc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$eventType", eventType);
        command.Parameters.AddWithValue("$details", details);
        command.Parameters.AddWithValue("$actor", actor);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<DeviceMessage> GetRecentDeviceMessages(int limit = 500)
    {
        if (limit is < 1 or > 10_000)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "The event limit must be between 1 and 10,000.");
        }

        List<DeviceMessage> messages = new List<DeviceMessage>();
        using SqliteConnection connection = OpenConnection();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT DeviceId, ModuleName, MessageType, Value, Status, OccurredAtUtc
            FROM (
                SELECT DeviceId, 'CctvCamera' AS ModuleName, MessageType, Value, Status, OccurredAtUtc, Id FROM CameraEvents
                UNION ALL
                SELECT DeviceId, 'GlassBreakSensor', MessageType, Value, Status, OccurredAtUtc, Id FROM GlassBreakEvents
                UNION ALL
                SELECT DeviceId, 'MotionSensor', MessageType, Value, Status, OccurredAtUtc, Id FROM MotionEvents
                UNION ALL
                SELECT DeviceId, 'EmergencySosButton', MessageType, Value, Status, OccurredAtUtc, Id FROM SosEvents
                UNION ALL
                SELECT DeviceId, 'ThermalSensor', MessageType, Value, Status, OccurredAtUtc, Id FROM ThermalEvents
                UNION ALL
                SELECT DeviceId, 'EntryContact', MessageType, Value, Status, OccurredAtUtc, Id FROM EntryContactEvents
                UNION ALL
                SELECT DeviceId, 'SmokeDetector', MessageType, Value, Status, OccurredAtUtc, Id FROM SmokeDetectorEvents
                UNION ALL
                SELECT DeviceId, 'VaultVibrationSensor', MessageType, Value, Status, OccurredAtUtc, Id FROM VaultVibrationEvents
                UNION ALL
                SELECT DeviceId, 'DoorLock', 'Command: ' || Action, Result || ' (by ' || Actor || ')', '', OccurredAtUtc, Id FROM ClientEvents
            )
            ORDER BY OccurredAtUtc DESC, Id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            DateTime timestamp = DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            DeviceMessage message = new DeviceMessage(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                timestamp)
            {
                Status = reader.GetString(4)
            };
            messages.Add(message);
        }

        messages.Reverse();
        return messages;
    }

    private void InitializeSchema()
    {
        using SqliteConnection connection = OpenConnection();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS ClientEvents (
                Id INTEGER PRIMARY KEY, OccurredAtUtc TEXT NOT NULL, DeviceId TEXT NOT NULL,
                Action TEXT NOT NULL, Result TEXT NOT NULL, Actor TEXT NOT NULL, Details TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS DeviceSettings (
                DeviceId TEXT PRIMARY KEY COLLATE NOCASE, ModuleName TEXT NOT NULL,
                Threshold REAL NOT NULL, Sensitivity INTEGER NOT NULL CHECK (Sensitivity BETWEEN 1 AND 10)
            );
            CREATE TABLE IF NOT EXISTS SecurityEvents (
                Id INTEGER PRIMARY KEY, OccurredAtUtc TEXT NOT NULL, EventType TEXT NOT NULL,
                Actor TEXT NOT NULL, Details TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        foreach (string tableName in ModuleTableNames)
        {
            using SqliteCommand tableCommand = connection.CreateCommand();
            tableCommand.Transaction = transaction;
            tableCommand.CommandText = $"""
                CREATE TABLE IF NOT EXISTS {tableName} (
                    Id INTEGER PRIMARY KEY, OccurredAtUtc TEXT NOT NULL, DeviceId TEXT NOT NULL,
                    MessageType TEXT NOT NULL, Value TEXT NOT NULL, Status TEXT NOT NULL,
                    Actor TEXT NOT NULL, Tick INTEGER, NumericValue REAL
                );
                CREATE INDEX IF NOT EXISTS IX_{tableName}_OccurredAtUtc ON {tableName} (OccurredAtUtc);
                """;
            tableCommand.ExecuteNonQuery();
        }

        long schemaVersion = GetSchemaVersion(connection, transaction);
        if (schemaVersion < CurrentSchemaVersion && TableExists(connection, transaction, "EventLog"))
        {
            MigrateLegacyEvents(connection, transaction);
        }

        using SqliteCommand versionCommand = connection.CreateCommand();
        versionCommand.Transaction = transaction;
        versionCommand.CommandText = $"PRAGMA user_version = {CurrentSchemaVersion};";
        versionCommand.ExecuteNonQuery();
        transaction.Commit();
    }

    private static void MigrateLegacyEvents(SqliteConnection connection, SqliteTransaction transaction)
    {
        using SqliteCommand countCommand = connection.CreateCommand();
        countCommand.Transaction = transaction;
        countCommand.CommandText = """
            SELECT COUNT(*) FROM EventLog
            WHERE EventCategory = 'Security'
               OR (EventCategory = 'Device' AND ModuleName IN
                    ('DoorLock', 'CctvCamera', 'GlassBreakSensor', 'MotionSensor', 'EmergencySosButton', 'ThermalSensor',
                     'EntryContact', 'SmokeDetector', 'VaultVibrationSensor'));
            """;
        long supportedRows = (long)countCommand.ExecuteScalar()!;
        countCommand.CommandText = "SELECT COUNT(*) FROM EventLog;";
        long allRows = (long)countCommand.ExecuteScalar()!;
        if (allRows != supportedRows)
        {
            throw new InvalidDataException("The legacy event log contains an unknown event category or module; migration was stopped to preserve that data.");
        }

        using SqliteCommand migrateCommand = connection.CreateCommand();
        migrateCommand.Transaction = transaction;
        migrateCommand.CommandText = """
            INSERT INTO ClientEvents (OccurredAtUtc, DeviceId, Action, Result, Actor, Details)
            SELECT OccurredAtUtc, DeviceId, substr(MessageType, 10),
                   CASE WHEN instr(Value, ' (by ') > 0 THEN substr(Value, 1, instr(Value, ' (by ') - 1) ELSE Value END,
                   Actor, Value
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'DoorLock';
            INSERT INTO CameraEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'CctvCamera';
            INSERT INTO GlassBreakEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'GlassBreakSensor';
            INSERT INTO MotionEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'MotionSensor';
            INSERT INTO SosEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'EmergencySosButton';
            INSERT INTO ThermalEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'ThermalSensor';
            INSERT INTO EntryContactEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'EntryContact';
            INSERT INTO SmokeDetectorEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'SmokeDetector';
            INSERT INTO VaultVibrationEvents (OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor)
            SELECT OccurredAtUtc, DeviceId, MessageType, Value, Status, Actor
            FROM EventLog WHERE EventCategory = 'Device' AND ModuleName = 'VaultVibrationSensor';
            INSERT INTO ClientEvents (OccurredAtUtc, DeviceId, Action, Result, Actor, Details)
            SELECT OccurredAtUtc, 'SYSTEM', MessageType, 'Activated', Actor, Value
            FROM EventLog WHERE EventCategory = 'Security' AND MessageType = 'LockdownInitiated';
            INSERT INTO SecurityEvents (OccurredAtUtc, EventType, Actor, Details)
            SELECT OccurredAtUtc, MessageType, Actor, Value
            FROM EventLog WHERE EventCategory = 'Security' AND MessageType <> 'LockdownInitiated';
            DROP TABLE EventLog;
            """;
        migrateCommand.ExecuteNonQuery();
    }

    private static long GetSchemaVersion(SqliteConnection connection, SqliteTransaction transaction)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        return (long)command.ExecuteScalar()!;
    }

    private static bool TableExists(SqliteConnection connection, SqliteTransaction transaction, string tableName)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $tableName);";
        command.Parameters.AddWithValue("$tableName", tableName);
        return (long)command.ExecuteScalar()! != 0;
    }

    private static (string Action, string Result) ParseClientAction(DeviceMessage message)
    {
        const string prefix = "Command: ";
        string action = message.MessageType.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? message.MessageType[prefix.Length..]
            : message.MessageType;
        int actorSuffixIndex = message.Value.LastIndexOf(" (by ", StringComparison.Ordinal);
        string result = actorSuffixIndex >= 0 ? message.Value[..actorSuffixIndex] : message.Value;
        return (action, result);
    }

    private static string GetModuleTableName(string moduleName)
    {
        return moduleName switch
        {
            "CctvCamera" => "CameraEvents",
            "GlassBreakSensor" => "GlassBreakEvents",
            "MotionSensor" => "MotionEvents",
            "EmergencySosButton" => "SosEvents",
            "ThermalSensor" => "ThermalEvents",
            "EntryContact" => "EntryContactEvents",
            "SmokeDetector" => "SmokeDetectorEvents",
            "VaultVibrationSensor" => "VaultVibrationEvents",
            _ => throw new ArgumentException($"Unsupported event module: {moduleName}", nameof(moduleName))
        };
    }

    private SqliteConnection OpenConnection()
    {
        SqliteConnection connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    private static byte[] HashPassword(string password, byte[] salt)
    {
        return Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            600_000,
            HashAlgorithmName.SHA256,
            32);
    }
}
