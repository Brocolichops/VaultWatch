// US-4: runs the alarm rules on every device reading and raises AlarmRaised (Observer).
// US-7: keeps the list of alarms and lets a user acknowledge them.
// It only knows IAlarmRule and IBuildingMode, so new rules need no change here (Open/Closed).
public sealed class AlarmManager
{
    private readonly List<IAlarmRule> rules;
    private readonly List<AlarmEvent> alarms = new List<AlarmEvent>();
    private readonly Func<DateTime> clock;
    private int nextAlarmId = 1;

    // clock is only for tests, so they can control the acknowledge time.
    public AlarmManager(IEnumerable<IAlarmRule> rules, IBuildingMode? initialMode = null, Func<DateTime>? clock = null)
    {
        this.rules = rules.ToList();
        this.clock = clock ?? (() => DateTime.UtcNow);
        Mode = initialMode ?? new DisarmedMode();
    }

    public IBuildingMode Mode { get; private set; }

    public event Action<AlarmEvent>? AlarmRaised;

    public event Action<AlarmEvent>? AlarmAcknowledged;

    public event Action<IBuildingMode>? ModeChanged;

    public void SetMode(IBuildingMode mode)
    {
        if (mode.Name == Mode.Name)
        {
            return;
        }

        Mode = mode;
        ModeChanged?.Invoke(mode);
    }

    // Subscribe this to the MessageBus. Messages that are not device readings are ignored.
    public void Evaluate(DeviceMessage message)
    {
        if (message is not TelemetryMessage telemetry)
        {
            return;
        }

        foreach (IAlarmRule rule in rules)
        {
            AlarmEvent? alarm = rule.Evaluate(telemetry, Mode);
            if (alarm is null)
            {
                continue;
            }

            alarm.Id = nextAlarmId++;
            alarms.Add(alarm);

            if (alarm.TriggersAlarmMode)
            {
                SetMode(new AlarmMode());
            }

            AlarmRaised?.Invoke(alarm);
        }
    }

    // US-7: every alarm, newest first (the alarm panel shows this list).
    public IReadOnlyList<AlarmEvent> GetAlarmsNewestFirst()
    {
        return alarms
            .OrderByDescending(a => a.Time)
            .ThenByDescending(a => a.Id)
            .ToList();
    }

    // US-7 / REQ-FUN-016: records who acknowledged the alarm and when.
    // Returns false for an unknown alarm, an alarm that is already acknowledged, or a blank user.
    public bool Acknowledge(int alarmId, string user)
    {
        if (string.IsNullOrWhiteSpace(user))
        {
            return false;
        }

        AlarmEvent? alarm = alarms.FirstOrDefault(a => a.Id == alarmId);
        if (alarm is null || alarm.IsAcknowledged)
        {
            return false;
        }

        alarm.MarkAcknowledged(user, clock());
        AlarmAcknowledged?.Invoke(alarm);
        return true;
    }
}