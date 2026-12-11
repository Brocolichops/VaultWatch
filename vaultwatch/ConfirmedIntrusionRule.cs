// US-4 / REQ-FUN-008: motion alone is a Warning. Motion plus body heat in the same zone
// within the confirmation window (default 5 seconds) is a Critical alarm.
public sealed class ConfirmedIntrusionRule : IAlarmRule
{
    public const string MotionModule = "MotionSensor";
    public const string ThermalModule = "ThermalSensor";
    public const double DefaultHeatThreshold = 32.0;
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(5);

    // When motion was last seen in each zone, used for the confirmation window.
    private readonly Dictionary<string, DateTime> lastMotionByZone =
        new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

    // Zones where the current movement already raised its Warning (one Warning per movement).
    private readonly HashSet<string> zonesWithMotion =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public ConfirmedIntrusionRule(double heatThreshold = DefaultHeatThreshold, TimeSpan? window = null)
    {
        HeatThreshold = heatThreshold;
        Window = window ?? DefaultWindow;
    }

    // Public so a Supervisor can change it later (US-13).
    public double HeatThreshold { get; set; }

    public TimeSpan Window { get; }

    public AlarmEvent? Evaluate(TelemetryMessage message, IBuildingMode mode)
    {
        if (IsModule(message, MotionModule))
        {
            return EvaluateMotion(message, mode);
        }

        if (IsModule(message, ThermalModule))
        {
            return EvaluateHeat(message, mode);
        }

        return null;
    }

    private AlarmEvent? EvaluateMotion(TelemetryMessage message, IBuildingMode mode)
    {
        string zone = message.Zone;

        if (message.NumericValue <= 0)
        {
            zonesWithMotion.Remove(zone); // movement stopped, the next movement may warn again
            return null;
        }

        if (!mode.IsIntrusionAlarm(message))
        {
            return null; // Disarmed: only logged
        }

        lastMotionByZone[zone] = message.Time;

        if (!zonesWithMotion.Add(zone))
        {
            return null; // still the same movement, Warning already raised
        }

        return new AlarmEvent(message.Time, zone, message.DeviceId, AlarmSeverity.Warning,
            $"Motion detected in {zone}");
    }

    private AlarmEvent? EvaluateHeat(TelemetryMessage message, IBuildingMode mode)
    {
        if (!mode.IsIntrusionAlarm(message) || message.NumericValue <= HeatThreshold)
        {
            return null;
        }

        string zone = message.Zone;
        if (!lastMotionByZone.TryGetValue(zone, out DateTime motionTime))
        {
            return null; // heat without motion is not confirmed
        }

        TimeSpan elapsed = message.Time - motionTime;
        if (elapsed < TimeSpan.Zero || elapsed > Window)
        {
            return null; // motion is too old to confirm this heat
        }

        lastMotionByZone.Remove(zone);

        return new AlarmEvent(message.Time, zone, message.DeviceId, AlarmSeverity.Critical,
            $"Intruder confirmed in {zone}: motion and body heat")
        {
            TriggersAlarmMode = true
        };
    }

    private static bool IsModule(TelemetryMessage message, string moduleName)
    {
        return string.Equals(message.ModuleName, moduleName, StringComparison.OrdinalIgnoreCase);
    }
}