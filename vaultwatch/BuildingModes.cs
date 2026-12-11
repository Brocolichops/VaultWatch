// Building mode, State pattern (US-4, REQ-FUN-007).
// The alarm rules ask the current mode what to do with a reading.
public interface IBuildingMode
{
    string Name { get; }

    // US-4: may motion plus heat count as an intrusion in this mode?
    bool IsIntrusionAlarm(TelemetryMessage message);

    // US-10: are doors and windows being watched in this mode (glass break alerts)?
    bool IsPerimeterMonitored { get; }
}

public sealed class DisarmedMode : IBuildingMode
{
    public string Name => "Disarmed";

    // Open hours: readings are only logged, no intrusion alarms.
    public bool IsIntrusionAlarm(TelemetryMessage message) => false;

    public bool IsPerimeterMonitored => false;
}

public sealed class ArmedMode : IBuildingMode
{
    public string Name => "Armed";

    public bool IsIntrusionAlarm(TelemetryMessage message) => true;

    public bool IsPerimeterMonitored => true;
}

public sealed class AlarmMode : IBuildingMode
{
    public string Name => "Alarm";

    // A Critical alarm is already active, so more intrusion alarms would only repeat it.
    public bool IsIntrusionAlarm(TelemetryMessage message) => false;

    // A break-in is in progress, so glass break alerts still matter.
    public bool IsPerimeterMonitored => true;
}

public sealed class LockdownMode : IBuildingMode
{
    public string Name => "Lockdown";

    public bool IsIntrusionAlarm(TelemetryMessage message) => false;

    public bool IsPerimeterMonitored => true;
}