using System.IO;

namespace TestProject
{
    [TestClass]
    public sealed class Test1
    {
        [TestMethod]
        public void DoorLock_ChangesStatusWhenLockedAndUnlocked()
        {
            DoorLock door = new DoorLock("door-test", "TEST DOOR");

            Assert.IsTrue(door.IsLocked);
            Assert.AreEqual("LOCKED", door.StatusText);

            Assert.AreEqual(CommandResult.Accepted, door.Lock());
            Assert.IsTrue(door.IsLocked);
            Assert.AreEqual("LOCKED", door.StatusText);

            Assert.AreEqual(CommandResult.Rejected, door.Unlock(confirmed: false));
            Assert.IsTrue(door.IsLocked);
            Assert.AreEqual("LOCKED", door.StatusText);

            Assert.AreEqual(CommandResult.Accepted, door.Unlock(confirmed: true));
            Assert.IsFalse(door.IsLocked);
            Assert.AreEqual("UNLOCKED", door.StatusText);
        }

        [TestMethod]
        public void SensorCsvFiles_AdvanceOneRowPerRead()
        {
            string dataDirectory = Path.Combine(AppContext.BaseDirectory, "data");
            (string FileName, double FirstValue, double SecondValue)[] expectedRows =
            {
                ("motion_backhall.csv", 0, 0),
                ("thermal_backhall.csv", 21.5, 21.6),
                ("glassbreak_backhall.csv", 32, 35),
                ("camera_lobby.csv", 1, 1),
                ("sos_teller.csv", 0, 0),
                ("lobby_contact.csv", 1, 1),
                ("teller_smoke.csv", 0, 0),
                ("vault_vibration.csv", 0, 0),
                ("loading_contact.csv", 1, 1)
            };

            foreach ((string fileName, double firstValue, double secondValue) in expectedRows)
            {
                FileDataSource source = new FileDataSource(Path.Combine(dataDirectory, fileName));
                Assert.IsTrue(source.IsAvailable, $"Could not load {fileName}: {source.Error}");

                Assert.IsTrue(CsvSampleParser.TryParse(source.NextLine(), out DataSample first));
                Assert.AreEqual(1, first.Tick, $"Unexpected first tick in {fileName}.");
                Assert.AreEqual(firstValue, first.Value, 0.0001, $"Unexpected first value in {fileName}.");

                Assert.IsTrue(CsvSampleParser.TryParse(source.NextLine(), out DataSample second));
                Assert.AreEqual(2, second.Tick, $"Unexpected second tick in {fileName}.");
                Assert.AreEqual(secondValue, second.Value, 0.0001, $"Unexpected second value in {fileName}.");
            }
        }

        [TestMethod]
        public void ReplayDeviceFaultsAfterThreeMissedTicksAndRecoversOnValidTelemetry()
        {
            MessageBus messageBus = new MessageBus();
            List<DeviceMessage> messages = new List<DeviceMessage>();
            messageBus.Subscribe(messages.Add);
            QueueDataSource source = new QueueDataSource(null, "invalid", null, "1,42,Normal");
            ReplayDevice device = new ReplayDevice(messageBus, "CAM-TEST-01", "CctvCamera", source);

            device.Tick();
            Assert.AreEqual(0, messages.Count(message => message.Status == "Fault"));
            device.Tick();
            Assert.AreEqual(0, messages.Count(message => message.Status == "Fault"));
            device.Tick();
            Assert.AreEqual(1, messages.Count(message => message.Status == "Fault"));
            Assert.IsNull(device.LastGoodSample);

            device.Tick();
            Assert.AreEqual("Normal", device.LastGoodSample?.Status);
            Assert.AreEqual(42d, device.LastGoodSample?.Value);
            Assert.IsTrue(messages.Any(message => message is TelemetryMessage && message.DeviceId == "CAM-TEST-01"));
        }

        [TestMethod]
        public void CameraOfflineScenarioPublishesFaultTelemetry()
        {
            MessageBus messageBus = new MessageBus();
            List<DeviceMessage> messages = new List<DeviceMessage>();
            messageBus.Subscribe(messages.Add);
            ReplayDevice camera = new ReplayDevice(
                messageBus,
                "CAM-LOBBY-01",
                "CctvCamera",
                new FileDataSource(Path.Combine(AppContext.BaseDirectory, "data", "camera_lobby.csv")),
                "FRONT LOBBY");

            for (int tick = 0; tick < 4; tick++)
            {
                camera.Tick();
            }

            TelemetryMessage? offlineTelemetry = messages.OfType<TelemetryMessage>().LastOrDefault();
            Assert.IsNotNull(offlineTelemetry);
            Assert.AreEqual("Fault", offlineTelemetry.Status);
            Assert.AreEqual(4, offlineTelemetry.Tick);
            Assert.AreEqual("FRONT LOBBY", offlineTelemetry.Zone);
        }

        [TestMethod]
        public void MalformedReplayLineKeepsLastGoodReadingAndLogsWarning()
        {
            MessageBus messageBus = new MessageBus();
            List<DeviceMessage> messages = new List<DeviceMessage>();
            messageBus.Subscribe(messages.Add);
            ReplayDevice device = new ReplayDevice(
                messageBus,
                "MOT-TEST-01",
                "MotionSensor",
                new QueueDataSource("1,23,Normal", "invalid", "2,24,Normal"));

            device.Tick();
            DataSample lastGood = device.LastGoodSample!.Value;
            device.Tick();

            Assert.AreEqual(lastGood, device.LastGoodSample);
            Assert.AreEqual(1, messages.Count(message => message.Status == "Warning"));
            Assert.AreEqual(1, messages.OfType<TelemetryMessage>().Count());

            device.Tick();
            Assert.AreEqual(24d, device.LastGoodSample?.Value);
        }

        [TestMethod]
        public void UnreadableReplayFilePublishesFaultImmediately()
        {
            MessageBus messageBus = new MessageBus();
            List<DeviceMessage> messages = new List<DeviceMessage>();
            messageBus.Subscribe(messages.Add);
            string missingPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.csv");
            ReplayDevice device = new ReplayDevice(
                messageBus,
                "THM-TEST-01",
                "ThermalSensor",
                new FileDataSource(missingPath));

            device.Tick();

            Assert.AreEqual(1, messages.Count(message => message.Status == "Fault"));
        }

        private sealed class QueueDataSource : IDataSource
        {
            private readonly Queue<string?> lines;

            public QueueDataSource(params string?[] lines)
            {
                this.lines = new Queue<string?>(lines);
            }

            public string? NextLine() => lines.Count == 0 ? null : lines.Dequeue();

            public void Reset() => throw new NotSupportedException();
        }
    }
}