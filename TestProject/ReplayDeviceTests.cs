using System.IO;

namespace TestProject;

[TestClass]
public sealed class ReplayDeviceTests
{
    [TestMethod]
    public void ReplayDevicePublishesOneCsvReadingPerTickAndLoopsToFirstRow()
    {
        string directory = Path.Combine(Path.GetTempPath(), "VaultWatchTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string csvPath = Path.Combine(directory, "sensor.csv");

        try
        {
            File.WriteAllText(csvPath, "tick,value,status\n1,10,Normal\n2,20,Warning\n3,30,Fault\n");
            MessageBus messageBus = new MessageBus();
            List<DeviceMessage> messages = new List<DeviceMessage>();
            messageBus.Subscribe(messages.Add);
            ReplayDevice device = new ReplayDevice(
                messageBus,
                "MOT-TEST-01",
                "MotionSensor",
                new FileDataSource(csvPath));

            for (int tick = 0; tick < 4; tick++)
            {
                device.Tick();
                Assert.AreEqual(tick + 1, messages.Count, "Each tick should publish exactly one telemetry reading.");
            }

            TelemetryMessage[] readings = messages.OfType<TelemetryMessage>().ToArray();
            CollectionAssert.AreEqual(new[] { 10d, 20d, 30d, 10d }, readings.Select(reading => reading.NumericValue).ToArray());
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 1 }, readings.Select(reading => reading.Tick).ToArray());
            Assert.IsTrue(readings.All(reading => reading.DeviceId == "MOT-TEST-01"));
            Assert.AreEqual("Warning", readings[1].Status);
            Assert.AreEqual("Fault", readings[2].Status);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
