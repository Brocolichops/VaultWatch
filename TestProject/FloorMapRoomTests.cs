using System.Windows.Media;
using VaultWatch;

namespace TestProject;

[TestClass]
public sealed class FloorMapRoomTests
{
    [TestMethod]
    public void RoomColorTracksArmedAndSensorAlertStates()
    {
        FloorMapSensor sensor = new FloorMapSensor("MOT-01", "Motion sensor");
        FloorMapRoom room = new FloorMapRoom("BACK HALL", "Service corridor", sensor);

        Assert.AreEqual(Color.FromRgb(255, 190, 53), ((SolidColorBrush)room.StatusBrush).Color);
        Assert.AreEqual("AWAITING SENSOR TELEMETRY", room.StatusText);

        sensor.UpdateStatus("Normal", "1", DateTime.UtcNow);
        Assert.AreEqual("ALL SENSORS NORMAL", room.StatusText);
        Assert.AreEqual(Color.FromRgb(46, 145, 78), ((SolidColorBrush)room.StatusBrush).Color);
        Assert.AreEqual("1", sensor.LatestValue);

        room.IsArmed = true;
        Assert.AreEqual("ROOM ARMED // ALL SENSORS NORMAL", room.StatusText);
        Assert.AreEqual(Color.FromRgb(46, 145, 78), ((SolidColorBrush)room.StatusBrush).Color);

        sensor.UpdateStatus("Warning");
        Assert.IsTrue(room.StatusText.Contains("WARNING", StringComparison.Ordinal));
        Assert.AreEqual(Color.FromRgb(255, 190, 53), ((SolidColorBrush)room.StatusBrush).Color);

        sensor.UpdateStatus("Fault");
        Assert.IsTrue(room.StatusText.Contains("CRITICAL", StringComparison.Ordinal));
        Assert.AreEqual(Color.FromRgb(193, 48, 48), ((SolidColorBrush)room.StatusBrush).Color);
    }
}
