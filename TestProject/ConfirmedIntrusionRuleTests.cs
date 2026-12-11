using VaultWatch;

namespace TestProject;

[TestClass]
public sealed class ConfirmedIntrusionRuleTests
{
    private static readonly DateTime MotionTime = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void MotionFollowedByHeatWithinWindowRaisesCriticalAndEntersAlarmMode()
    {
        AlarmManager alarmManager = CreateArmedAlarmManager(out List<AlarmEvent> alarms);

        alarmManager.Evaluate(CreateTelemetry("MOT-01", "MotionSensor", 1, "Back Hall", MotionTime));
        alarmManager.Evaluate(CreateTelemetry("THM-01", "ThermalSensor", 33, "Back Hall", MotionTime.AddSeconds(4.9)));

        Assert.AreEqual(2, alarms.Count);
        Assert.AreEqual(AlarmSeverity.Warning, alarms[0].Severity);
        Assert.AreEqual("Back Hall", alarms[0].Zone);
        Assert.AreEqual(AlarmSeverity.Critical, alarms[1].Severity);
        Assert.AreEqual("THM-01", alarms[1].DeviceId);
        Assert.IsTrue(alarms[1].TriggersAlarmMode);
        Assert.AreEqual("Alarm", alarmManager.Mode.Name);
    }

    [TestMethod]
    public void HeatAtExactFiveSecondWindowBoundaryRaisesCritical()
    {
        AlarmManager alarmManager = CreateArmedAlarmManager(out List<AlarmEvent> alarms);

        alarmManager.Evaluate(CreateTelemetry("MOT-01", "MotionSensor", 1, "Back Hall", MotionTime));
        alarmManager.Evaluate(CreateTelemetry("THM-01", "ThermalSensor", 33, "Back Hall", MotionTime.AddSeconds(5)));

        Assert.AreEqual(AlarmSeverity.Critical, alarms.Last().Severity);
        Assert.AreEqual("Alarm", alarmManager.Mode.Name);
    }

    [TestMethod]
    public void HeatAfterFiveSecondWindowDoesNotRaiseCritical()
    {
        AlarmManager alarmManager = CreateArmedAlarmManager(out List<AlarmEvent> alarms);

        alarmManager.Evaluate(CreateTelemetry("MOT-01", "MotionSensor", 1, "Back Hall", MotionTime));
        alarmManager.Evaluate(CreateTelemetry("THM-01", "ThermalSensor", 33, "Back Hall", MotionTime.AddSeconds(5.1)));

        Assert.AreEqual(1, alarms.Count);
        Assert.AreEqual(AlarmSeverity.Warning, alarms[0].Severity);
        Assert.AreEqual("Armed", alarmManager.Mode.Name);
    }

    [TestMethod]
    public void MotionAndHeatInDifferentZonesDoNotConfirmIntrusion()
    {
        AlarmManager alarmManager = CreateArmedAlarmManager(out List<AlarmEvent> alarms);

        alarmManager.Evaluate(CreateTelemetry("MOT-01", "MotionSensor", 1, "Back Hall", MotionTime));
        alarmManager.Evaluate(CreateTelemetry("THM-01", "ThermalSensor", 33, "Lobby", MotionTime.AddSeconds(1)));

        Assert.AreEqual(1, alarms.Count);
        Assert.AreEqual(AlarmSeverity.Warning, alarms[0].Severity);
        Assert.AreEqual("Armed", alarmManager.Mode.Name);
    }

    [TestMethod]
    public void DisarmedModeDoesNotRaiseMotionOrThermalAlarms()
    {
        AlarmManager alarmManager = new AlarmManager(new[] { new ConfirmedIntrusionRule() }, new DisarmedMode());
        List<AlarmEvent> alarms = new List<AlarmEvent>();
        alarmManager.AlarmRaised += alarms.Add;

        alarmManager.Evaluate(CreateTelemetry("MOT-01", "MotionSensor", 1, "Back Hall", MotionTime));
        alarmManager.Evaluate(CreateTelemetry("THM-01", "ThermalSensor", 33, "Back Hall", MotionTime.AddSeconds(1)));

        Assert.AreEqual(0, alarms.Count);
        Assert.AreEqual("Disarmed", alarmManager.Mode.Name);
    }

    private static AlarmManager CreateArmedAlarmManager(out List<AlarmEvent> alarms)
    {
        AlarmManager alarmManager = new AlarmManager(new[] { new ConfirmedIntrusionRule() }, new ArmedMode());
        alarms = new List<AlarmEvent>();
        alarmManager.AlarmRaised += alarms.Add;
        return alarmManager;
    }

    private static TelemetryMessage CreateTelemetry(string deviceId, string moduleName, double value, string zone, DateTime time)
    {
        TelemetryMessage message = new TelemetryMessage(
            deviceId,
            moduleName,
            new DataSample(1, value, "Normal"),
            zone)
        {
            Time = time
        };
        return message;
    }
}
