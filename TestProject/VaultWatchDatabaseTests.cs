using Microsoft.Data.Sqlite;
using System.IO;
using VaultWatch;

namespace TestProject;

[TestClass]
public sealed class VaultWatchDatabaseTests
{
    [TestMethod]
    public void TelemetryStatusIsAvailableToTheCommonDeviceMessageLogger()
    {
        TelemetryMessage message = new TelemetryMessage(
            "MOT-BACKHALL-01",
            "MotionSensor",
            new DataSample(1, 1, "Alarm"));

        Assert.AreEqual("Alarm", ((DeviceMessage)message).Status);
    }

    [TestMethod]
    public void MigratesLegacyEventLogIntoModuleAndSecurityTables()
    {
        string directory = Path.Combine(Path.GetTempPath(), "VaultWatchTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, "legacy.db");

        try
        {
            using (SqliteConnection connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString()))
            {
                connection.Open();
                using SqliteCommand setupCommand = connection.CreateCommand();
                setupCommand.CommandText = """
                    CREATE TABLE EventLog (
                        Id INTEGER PRIMARY KEY, OccurredAtUtc TEXT NOT NULL, EventCategory TEXT NOT NULL,
                        DeviceId TEXT NOT NULL, ModuleName TEXT NOT NULL, MessageType TEXT NOT NULL,
                        Value TEXT NOT NULL, Status TEXT NOT NULL, Actor TEXT NOT NULL
                    );
                    INSERT INTO EventLog VALUES (1, '2026-01-01T00:00:00.0000000Z', 'Device', 'MOT-01', 'MotionSensor', 'Reading', '1 (Alarm)', 'Alarm', 'operator');
                    INSERT INTO EventLog VALUES (2, '2026-01-01T00:01:00.0000000Z', 'Device', 'door-front', 'DoorLock', 'Command: Lock', 'Accepted (by operator)', '', 'operator');
                    INSERT INTO EventLog VALUES (3, '2026-01-01T00:02:00.0000000Z', 'Security', 'SYSTEM', 'Authentication', 'SignInSucceeded', 'Authenticated.', '', 'operator');
                    INSERT INTO EventLog VALUES (4, '2026-01-01T00:03:00.0000000Z', 'Security', 'SYSTEM', 'Authentication', 'LockdownInitiated', 'All access points were locked down.', '', 'operator');
                    """;
                setupCommand.ExecuteNonQuery();
            }

            _ = new VaultWatchDatabase(databasePath, databasePath);

            using SqliteConnection migratedConnection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadOnly
            }.ToString());
            migratedConnection.Open();
            using SqliteCommand verifyCommand = migratedConnection.CreateCommand();
            verifyCommand.CommandText = "SELECT COUNT(*) FROM MotionEvents;";
            Assert.AreEqual(1L, (long)verifyCommand.ExecuteScalar()!);
            verifyCommand.CommandText = "SELECT Action || ':' || Result FROM ClientEvents;";
            Assert.AreEqual("Lock:Accepted", verifyCommand.ExecuteScalar());
            verifyCommand.CommandText = "SELECT EventType FROM SecurityEvents;";
            Assert.AreEqual("SignInSucceeded", verifyCommand.ExecuteScalar());
            verifyCommand.CommandText = "SELECT Action FROM ClientEvents WHERE DeviceId = 'SYSTEM';";
            Assert.AreEqual("LockdownInitiated", verifyCommand.ExecuteScalar());
            verifyCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'EventLog';";
            Assert.AreEqual(0L, (long)verifyCommand.ExecuteScalar()!);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void DeviceSettingsPersistAndCanBeUpdated()
    {
        string directory = Path.Combine(Path.GetTempPath(), "VaultWatchTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, "settings.db");
        string seedDatabasePath = Path.Combine(AppContext.BaseDirectory, "vaultwatch.db");

        try
        {
            VaultWatchDatabase database = new VaultWatchDatabase(databasePath, seedDatabasePath);
            database.SaveDeviceSettings(new DeviceSettings("MOT-01", "MotionSensor", 12.5, 4));
            database.SaveDeviceSettings(new DeviceSettings("MOT-01", "MotionSensor", 17.25, 8));

            IReadOnlyList<DeviceSettings> restoredSettings = new VaultWatchDatabase(databasePath, seedDatabasePath).GetDeviceSettings();

            Assert.AreEqual(1, restoredSettings.Count);
            Assert.AreEqual("MOT-01", restoredSettings[0].DeviceId);
            Assert.AreEqual("MotionSensor", restoredSettings[0].ModuleName);
            Assert.AreEqual(17.25, restoredSettings[0].Threshold);
            Assert.AreEqual(8, restoredSettings[0].Sensitivity);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void ReplayDeviceReadingsArePersistedAndRestoredAfterDatabaseReopen()
    {
        string directory = Path.Combine(Path.GetTempPath(), "VaultWatchTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, "vaultwatch.db");
        string seedDatabasePath = Path.Combine(AppContext.BaseDirectory, "vaultwatch.db");
        string csvPath = Path.Combine(directory, "sensor.csv");

        try
        {
            VaultWatchDatabase database = new VaultWatchDatabase(databasePath, seedDatabasePath);
            File.WriteAllText(csvPath, "tick,value,status\n1,12.5,Warning\n");
            MessageBus messageBus = new MessageBus();
            messageBus.Subscribe(message => database.LogDeviceMessage(message, "test-operator"));
            ReplayDevice device = new ReplayDevice(
                messageBus,
                "MOT-TEST-01",
                "MotionSensor",
                new FileDataSource(csvPath));

            device.Tick();

            IReadOnlyList<DeviceMessage> restoredMessages = new VaultWatchDatabase(databasePath, seedDatabasePath).GetRecentDeviceMessages();

            Assert.AreEqual(1, restoredMessages.Count);
            Assert.AreEqual("MOT-TEST-01", restoredMessages[0].DeviceId);
            Assert.AreEqual("MotionSensor", restoredMessages[0].ModuleName);
            Assert.AreEqual("Reading", restoredMessages[0].MessageType);
            Assert.AreEqual("12.5 (Warning)", restoredMessages[0].Value);
            Assert.AreEqual("Warning", restoredMessages[0].Status);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void CopiesBundledSeedAndRestoresPersistedDeviceEvents()
    {
        string directory = Path.Combine(Path.GetTempPath(), "VaultWatchTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string databasePath = Path.Combine(directory, "vaultwatch.db");
        string seedDatabasePath = Path.Combine(AppContext.BaseDirectory, "vaultwatch.db");

        try
        {
            VaultWatchDatabase database = new VaultWatchDatabase(databasePath, seedDatabasePath);

            using (SqliteConnection connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadOnly
            }.ToString()))
            {
                connection.Open();
                using SqliteCommand accountCountCommand = connection.CreateCommand();
                accountCountCommand.CommandText = "SELECT COUNT(*) FROM Users;";
                long accountCount = (long)accountCountCommand.ExecuteScalar()!;
                Assert.IsTrue(accountCount > 0);

                using SqliteCommand hashedCredentialsCommand = connection.CreateCommand();
                hashedCredentialsCommand.CommandText = "SELECT COUNT(*) FROM Users WHERE length(PasswordSalt) = 24 AND length(PasswordHash) = 44;";
                Assert.AreEqual(accountCount, (long)hashedCredentialsCommand.ExecuteScalar()!);

                using SqliteCommand eventSchemaCommand = connection.CreateCommand();
                eventSchemaCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('ClientEvents', 'CameraEvents', 'GlassBreakEvents', 'MotionEvents', 'SosEvents', 'ThermalEvents', 'EntryContactEvents', 'SmokeDetectorEvents', 'VaultVibrationEvents', 'SecurityEvents');";
                Assert.AreEqual(10L, (long)eventSchemaCommand.ExecuteScalar()!);
                eventSchemaCommand.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'EventLog';";
                Assert.AreEqual(0L, (long)eventSchemaCommand.ExecuteScalar()!);
            }

            DateTime eventTime = DateTime.UtcNow.AddMinutes(-1);
            DeviceMessage expectedMessage = new DeviceMessage(
                "MOT-BACKHALL-01",
                "MotionSensor",
                "Reading",
                "1 (Alarm)",
                eventTime)
            {
                Status = "Alarm"
            };
            database.LogDeviceMessage(expectedMessage, "operator");
            database.LogSecurityEvent("SignInSucceeded", "operator", "User authenticated.");

            VaultWatchDatabase reopenedDatabase = new VaultWatchDatabase(databasePath, seedDatabasePath);
            IReadOnlyList<DeviceMessage> restoredMessages = reopenedDatabase.GetRecentDeviceMessages();

            Assert.AreEqual(1, restoredMessages.Count);
            Assert.AreEqual(expectedMessage.DeviceId, restoredMessages[0].DeviceId);
            Assert.AreEqual(expectedMessage.MessageType, restoredMessages[0].MessageType);
            Assert.AreEqual(expectedMessage.Value, restoredMessages[0].Value);
            Assert.AreEqual(expectedMessage.Status, restoredMessages[0].Status);
            Assert.AreEqual(eventTime, restoredMessages[0].Time);

            (string Module, string Table)[] moduleTables =
            {
                ("CctvCamera", "CameraEvents"),
                ("GlassBreakSensor", "GlassBreakEvents"),
                ("MotionSensor", "MotionEvents"),
                ("EmergencySosButton", "SosEvents"),
                ("ThermalSensor", "ThermalEvents"),
                ("EntryContact", "EntryContactEvents"),
                ("SmokeDetector", "SmokeDetectorEvents"),
                ("VaultVibrationSensor", "VaultVibrationEvents")
            };
            foreach ((string module, string table) in moduleTables)
            {
                database.LogDeviceMessage(
                    new TelemetryMessage($"test-{module}", module, new DataSample(1, 21.5, "Normal")),
                    "operator");
            }

            database.LogDeviceMessage(new DeviceMessage("door-front", "DoorLock", "Command: Unlock", "Accepted (by operator)"), "operator");
            database.LogClientEvent("SYSTEM", "LockdownInitiated", "Activated", "operator", "All access points locked.");
            database.LogSecurityEvent("SignInSucceeded", "operator", "Authenticated.");
            using SqliteConnection eventConnection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadOnly
            }.ToString());
            eventConnection.Open();
            using SqliteCommand routedEventsCommand = eventConnection.CreateCommand();
            routedEventsCommand.CommandText = "SELECT Action || ':' || Result FROM ClientEvents;";
            Assert.AreEqual("Unlock:Accepted", routedEventsCommand.ExecuteScalar());
            routedEventsCommand.CommandText = "SELECT EventType FROM SecurityEvents;";
            Assert.AreEqual("SignInSucceeded", routedEventsCommand.ExecuteScalar());
            routedEventsCommand.CommandText = "SELECT COUNT(*) FROM ClientEvents WHERE Action = 'LockdownInitiated';";
            Assert.AreEqual(1L, (long)routedEventsCommand.ExecuteScalar()!);
            foreach ((string _, string table) in moduleTables)
            {
                routedEventsCommand.CommandText = $"SELECT COUNT(*) FROM {table};";
                long expectedCount = table == "MotionEvents" ? 2L : 1L;
                Assert.AreEqual(expectedCount, (long)routedEventsCommand.ExecuteScalar()!, $"Unexpected event count in {table}.");
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }
}
