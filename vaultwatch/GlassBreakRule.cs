// US-10 / REQ-FUN-011: raises an alarm when the glass break sensor reads above its sound threshold.
// Only while the building is watching its doors and windows (not when Disarmed).
public sealed class GlassBreakRule : IAlarmRule
{
    public const string GlassBreakModule = "GlassBreakSensor";
    public const double DefaultSoundThreshold = 80.0; // dB

    // Devices whose current loud reading already raised an alarm (one alarm per event, not per tick).
    private readonly HashSet<string> devicesAboveThreshold =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public GlassBreakRule(double soundThreshold = DefaultSoundThreshold)
    {
        SoundThreshold = soundThreshold;
    }

    // Public so a Supervisor can change it later (US-13).
    public double SoundThreshold { get; set; }

    public AlarmEvent? Evaluate(TelemetryMessage message, IBuildingMode mode)
    {
        if (!string.Equals(message.ModuleName, GlassBreakModule, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (message.NumericValue <= SoundThreshold)
        {
            devicesAboveThreshold.Remove(message.DeviceId); // quiet again, the next break may alarm
            return null;
        }

        if (!mode.IsPerimeterMonitored)
        {
            return null; // Disarmed: only logged
        }

        if (!devicesAboveThreshold.Add(message.DeviceId))
        {
            return null; // same noise still going on, alarm already raised
        }

        return new AlarmEvent(message.Time, message.Zone, message.DeviceId, AlarmSeverity.Critical,
            $"Glass break detected in {message.Zone}");
    }
}