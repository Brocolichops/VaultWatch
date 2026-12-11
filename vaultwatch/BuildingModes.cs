// Building mode, State pattern (US-4, REQ-FUN-007).
// The alarm rules ask the current mode whether a reading may count as an intrusion.
public interface IBuildingMode
{
    string Name { get; }

    bool IsIntrusionAlarm(TelemetryMessage message);
}

public sealed class DisarmedMode : IBuildingMode
{
    public string Name => "Disarmed";

    // Open hours: readings are only logged, no intrusion alarms.
    public bool IsIntrusionAlarm(TelemetryMessage message) => false;
}

public sealed class ArmedMode : IBuildingMode
{
    public string Name => "Armed";

    public bool IsIntrusionAlarm(TelemetryMessage message) => true;
}

public sealed class AlarmMode : IBuildingMode
{
    public string Name => "Alarm";

    // A Critical alarm is already active, so more intrusion alarms would only repeat it.
    public bool IsIntrusionAlarm(TelemetryMessage message) => false;
}

public sealed class LockdownMode : IBuildingMode
{
    public string Name => "Lockdown";

    public bool IsIntrusionAlarm(TelemetryMessage message) => false;
}