using System.ComponentModel;
using System.Windows.Media;

// One zone on the status strip (US-4). Colour plus a text label, so status never
// depends on colour alone (REQ-USE-001). US-1 can replace this with the full floor map.
public sealed class ZoneState : INotifyPropertyChanged
{
    private static readonly Brush NormalBrush = MakeBrush(0x3D, 0xDC, 0x84);
    private static readonly Brush WarningBrush = MakeBrush(0xFF, 0xB4, 0x54);
    private static readonly Brush CriticalBrush = MakeBrush(0xFF, 0x40, 0x38);

    private AlarmSeverity? worst;

    public ZoneState(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public string StatusText => worst switch
    {
        AlarmSeverity.Critical => "CRITICAL",
        AlarmSeverity.Warning => "WARNING",
        _ => "NORMAL"
    };

    public Brush StatusBrush => worst switch
    {
        AlarmSeverity.Critical => CriticalBrush,
        AlarmSeverity.Warning => WarningBrush,
        _ => NormalBrush
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    // The worst alarm decides the colour: a Warning never lowers a Critical.
    public void Raise(AlarmSeverity severity)
    {
        if (worst.HasValue && worst.Value >= severity)
        {
            return;
        }

        worst = severity;
        NotifyChanged();
    }

    public void Clear()
    {
        worst = null;
        NotifyChanged();
    }

    private void NotifyChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBrush)));
    }

    private static Brush MakeBrush(byte r, byte g, byte b)
    {
        SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}