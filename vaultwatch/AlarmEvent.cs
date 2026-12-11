using System.ComponentModel;

// US-4: one alarm raised by an alarm rule.
// US-7: it can now be acknowledged, and it tells the alarm panel when that happens.
public enum AlarmSeverity
{
    Warning = 1,
    Critical = 2
}

public class AlarmEvent : INotifyPropertyChanged
{
    public AlarmEvent(DateTime time, string zone, string deviceId, AlarmSeverity severity, string text)
    {
        Time = time;
        Zone = zone;
        DeviceId = deviceId;
        Severity = severity;
        Text = text;
    }

    // Set by AlarmManager when the alarm is raised.
    public int Id { get; set; }

    public DateTime Time { get; }

    public string Zone { get; }

    public string DeviceId { get; }

    public AlarmSeverity Severity { get; }

    public string Text { get; }

    // True for a confirmed intrusion: AlarmManager then switches the building to Alarm mode (REQ-FUN-009).
    public bool TriggersAlarmMode { get; init; }

    // Severity as text, so the alarm panel does not rely on colour alone (REQ-USE-001).
    public string SeverityText => Severity == AlarmSeverity.Critical ? "CRITICAL" : "WARNING";

    // US-7: who acknowledged the alarm and when (REQ-FUN-016).
    public string? AcknowledgedBy { get; private set; }

    public DateTime? AcknowledgedAt { get; private set; }

    public bool IsAcknowledged => AcknowledgedBy is not null;

    public string StatusText => IsAcknowledged
        ? $"Acknowledged by {AcknowledgedBy} at {AcknowledgedAt?.ToString("HH:mm:ss")}"
        : "Active";

    public event PropertyChangedEventHandler? PropertyChanged;

    // Called by AlarmManager.Acknowledge.
    public void MarkAcknowledged(string user, DateTime time)
    {
        AcknowledgedBy = user;
        AcknowledgedAt = time;

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AcknowledgedBy)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AcknowledgedAt)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsAcknowledged)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
    }
}