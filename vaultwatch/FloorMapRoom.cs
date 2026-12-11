using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace VaultWatch;

public sealed class FloorMapRoom : INotifyPropertyChanged
{
    private bool isArmed;

    public FloorMapRoom(string name, string description, params FloorMapSensor[] sensors)
    {
        Name = name;
        Description = description;
        Sensors = new ObservableCollection<FloorMapSensor>(sensors);
        foreach (FloorMapSensor sensor in Sensors)
        {
            sensor.PropertyChanged += Sensor_PropertyChanged;
        }
    }

    public string Name { get; }

    public string Description { get; }

    public ObservableCollection<FloorMapSensor> Sensors { get; }

    public bool IsArmed
    {
        get => isArmed;
        set
        {
            if (isArmed == value)
            {
                return;
            }

            isArmed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ArmButtonText));
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusBrush));
        }
    }

    public string ArmButtonText => IsArmed ? "DISARM ROOM" : "ARM ROOM";

    public string StatusText
    {
        get
        {
            FloorMapSensor? criticalSensor = Sensors.FirstOrDefault(sensor => sensor.IsCritical);
            if (criticalSensor is not null)
            {
                return $"CRITICAL // {criticalSensor.Label} {criticalSensor.Status.ToUpperInvariant()}";
            }

            FloorMapSensor? warningSensor = Sensors.FirstOrDefault(sensor => sensor.IsWarning);
            if (warningSensor is not null)
            {
                return $"WARNING // {warningSensor.Label} {warningSensor.Status.ToUpperInvariant()}";
            }

            if (Sensors.Any(sensor => !sensor.HasReceivedTelemetry))
            {
                return IsArmed ? "ROOM ARMED // AWAITING TELEMETRY" : "AWAITING SENSOR TELEMETRY";
            }

            return IsArmed ? "ROOM ARMED // ALL SENSORS NORMAL" : "ALL SENSORS NORMAL";
        }
    }

    public Brush StatusBrush
    {
        get
        {
            if (Sensors.Any(sensor => sensor.IsCritical))
            {
                return new SolidColorBrush(Color.FromRgb(193, 48, 48));
            }

            if (Sensors.Any(sensor => sensor.IsWarning || !sensor.HasReceivedTelemetry))
            {
                return new SolidColorBrush(Color.FromRgb(255, 190, 53));
            }

            return new SolidColorBrush(Color.FromRgb(46, 145, 78));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Sensor_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FloorMapSensor.Status)
            or nameof(FloorMapSensor.HasReceivedTelemetry)
            or nameof(FloorMapSensor.IsCritical)
            or nameof(FloorMapSensor.IsWarning)
            or nameof(FloorMapSensor.IsAlert))
        {
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(StatusBrush));
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class FloorMapSensor : INotifyPropertyChanged
{
    private string status = "Awaiting data";
    private bool hasReceivedTelemetry;

    public FloorMapSensor(string deviceId, string label)
    {
        DeviceId = deviceId;
        Label = label;
    }

    public string DeviceId { get; }

    public string Label { get; }

    public string Status => status;

    public bool HasReceivedTelemetry => hasReceivedTelemetry;

    public bool IsCritical => string.Equals(status, "Alarm", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "Fault", StringComparison.OrdinalIgnoreCase);

    public bool IsWarning => string.Equals(status, "Warning", StringComparison.OrdinalIgnoreCase);

    public bool IsAlert => IsCritical || string.Equals(status, "Warning", StringComparison.OrdinalIgnoreCase);

    public string LatestValue { get; private set; } = "No reading received";

    public DateTime? LastReportedAt { get; private set; }

    public string DisplayText => $"{Label}  //  {status.ToUpperInvariant()}";

    public Brush IndicatorBrush => IsCritical
        ? new SolidColorBrush(Color.FromRgb(193, 48, 48))
        : IsWarning || !hasReceivedTelemetry
            ? new SolidColorBrush(Color.FromRgb(125, 75, 0))
            : new SolidColorBrush(Color.FromRgb(25, 105, 70));

    public event PropertyChangedEventHandler? PropertyChanged;

    public void UpdateStatus(string? newStatus, string? latestValue = null, DateTime? reportedAt = null)
    {
        status = string.IsNullOrWhiteSpace(newStatus) ? "Unknown" : newStatus;
        if (!string.IsNullOrWhiteSpace(latestValue))
        {
            LatestValue = latestValue;
        }

        LastReportedAt = reportedAt ?? DateTime.UtcNow;
        hasReceivedTelemetry = true;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(HasReceivedTelemetry));
        OnPropertyChanged(nameof(IsCritical));
        OnPropertyChanged(nameof(IsWarning));
        OnPropertyChanged(nameof(IsAlert));
        OnPropertyChanged(nameof(LatestValue));
        OnPropertyChanged(nameof(LastReportedAt));
        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(IndicatorBrush));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
