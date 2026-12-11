// US-10 / REQ-FUN-011: raises a Critical alarm when the vibration sensor reads above its level
// threshold for 3 ticks in a row (drilling or hammering). One short bump is ignored.
// It works in every building mode, because the vault wall is always watched.
public sealed class VibrationRule : IAlarmRule
{
    public const string VibrationModule = "VibrationSensor";
    public const double DefaultLevelThreshold = 50.0;
    public const int DefaultTicksRequired = 3;

    // How many readings in a row each device has been above the threshold.
    private readonly Dictionary<string, int> consecutiveByDevice =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    public VibrationRule(double levelThreshold = DefaultLevelThreshold, int ticksRequired = DefaultTicksRequired)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ticksRequired, 1);
        LevelThreshold = levelThreshold;
        TicksRequired = ticksRequired;
    }

    // Public so a Supervisor can change it later (US-13).
    public double LevelThreshold { get; set; }

    public int TicksRequired { get; }

    public AlarmEvent? Evaluate(TelemetryMessage message, IBuildingMode mode)
    {
        if (!string.Equals(message.ModuleName, VibrationModule, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (message.NumericValue <= LevelThreshold)
        {
            consecutiveByDevice[message.DeviceId] = 0; // a quiet reading breaks the run
            return null;
        }

        consecutiveByDevice.TryGetValue(message.DeviceId, out int count);
        count++;
        consecutiveByDevice[message.DeviceId] = count;

        if (count != TicksRequired)
        {
            return null; // too short so far, or the alarm for this run was already raised
        }

        return new AlarmEvent(message.Time, message.Zone, message.DeviceId, AlarmSeverity.Critical,
            $"Drilling or hammering detected on the {message.Zone} wall");
    }
}