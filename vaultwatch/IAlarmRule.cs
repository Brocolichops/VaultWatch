// One alarm rule (Strategy). AlarmManager runs every rule on every reading (US-4, REQ-NFR-003).
public interface IAlarmRule
{
    // Returns the alarm to raise for this reading, or null when the reading is not an alarm.
    AlarmEvent? Evaluate(TelemetryMessage message, IBuildingMode mode);
}