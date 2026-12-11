// US-4: runs the alarm rules on every device reading and raises AlarmRaised (Observer).
// It only knows IAlarmRule and IBuildingMode, so new rules need no change here (Open/Closed).
public sealed class AlarmManager
{
    private readonly List<IAlarmRule> rules;
    private int nextAlarmId = 1;

    public AlarmManager(IEnumerable<IAlarmRule> rules, IBuildingMode? initialMode = null)
    {
        this.rules = rules.ToList();
        Mode = initialMode ?? new DisarmedMode();
    }

    public IBuildingMode Mode { get; private set; }

    public event Action<AlarmEvent>? AlarmRaised;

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

            if (alarm.TriggersAlarmMode)
            {
                SetMode(new AlarmMode());
            }

            AlarmRaised?.Invoke(alarm);
        }
    }
}