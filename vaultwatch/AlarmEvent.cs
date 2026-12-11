// US-4: one alarm raised by an alarm rule.
public enum AlarmSeverity
{
    Warning = 1,
    Critical = 2
}

public class AlarmEvent
{
    public AlarmEvent(DateTime time, string zone, string deviceId, AlarmSeverity severity, string text)
    {
        Time = time;
        Zone = zone;
        DeviceId = deviceId;
        Severity = severity;
        Text = text;
    }

    // Set by AlarmManager when the alarm is raised (US-7 uses it to acknowledge a specific alarm).
    public int Id { get; set; }

    public DateTime Time { get; }

    public string Zone { get; }

    public string DeviceId { get; }

    public AlarmSeverity Severity { get; }

    public string Text { get; }

    // True for a confirmed intrusion: AlarmManager then switches the building to Alarm mode (REQ-FUN-009).
    public bool TriggersAlarmMode { get; init; }
}