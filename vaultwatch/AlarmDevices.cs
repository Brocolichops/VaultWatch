using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace VaultWatch;

public abstract class AlarmDevice : INotifyPropertyChanged
{
    protected AlarmDevice(string deviceId, string name)
    {
        DeviceId = deviceId;
        Name = name;
    }

    public string DeviceId { get; }

    public string Name { get; }

    public bool IsOn { get; private set; }

    public string StatusText => IsOn ? "ON" : "OFF";

    public event PropertyChangedEventHandler? PropertyChanged;

    internal void SetEnabled(bool isOn)
    {
        if (IsOn == isOn)
        {
            return;
        }

        IsOn = isOn;
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(StatusText));
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

public sealed class SirenDevice : AlarmDevice
{
    public SirenDevice() : base("SIREN-01", "Security siren")
    {
    }

    public int Volume { get; private set; } = 75;

    internal void SetVolume(int volume)
    {
        if (Volume == volume)
        {
            return;
        }

        Volume = volume;
        OnPropertyChanged(nameof(Volume));
    }
}

public sealed class SecurityLightDevice : AlarmDevice
{
    public SecurityLightDevice() : base("LIGHTS-01", "Security lights")
    {
    }

    public int Brightness { get; private set; } = 80;

    internal void SetBrightness(int brightness)
    {
        if (Brightness == brightness)
        {
            return;
        }

        Brightness = brightness;
        OnPropertyChanged(nameof(Brightness));
    }
}

public sealed class CctvCameraDevice
{
    public string DeviceId => "CAM-LOBBY-01";

    public bool IsRecording => true;

    public string StatusText => "RECORDING CONTINUOUSLY";
}

public sealed class CommandDispatcher
{
    public CommandRecord SetSirenEnabled(SirenDevice siren, bool isOn, string issuedBy)
    {
        ArgumentNullException.ThrowIfNull(siren);
        siren.SetEnabled(isOn);
        return CreateCommand(siren.DeviceId, isOn ? "Activate" : "Deactivate", issuedBy);
    }

    public CommandRecord SetSirenVolume(SirenDevice siren, int volume, string issuedBy)
    {
        ArgumentNullException.ThrowIfNull(siren);
        if (volume is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(volume), "Siren volume must be between 0 and 100.");
        }

        siren.SetVolume(volume);
        return CreateCommand(siren.DeviceId, "SetVolume", issuedBy);
    }

    public CommandRecord SetSecurityLightsEnabled(SecurityLightDevice lights, bool isOn, string issuedBy)
    {
        ArgumentNullException.ThrowIfNull(lights);
        lights.SetEnabled(isOn);
        return CreateCommand(lights.DeviceId, isOn ? "Activate" : "Deactivate", issuedBy);
    }

    public CommandRecord SetSecurityLightBrightness(SecurityLightDevice lights, int brightness, string issuedBy)
    {
        ArgumentNullException.ThrowIfNull(lights);
        if (brightness is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(brightness), "Security light brightness must be between 0 and 100.");
        }

        lights.SetBrightness(brightness);
        return CreateCommand(lights.DeviceId, "SetBrightness", issuedBy);
    }

    private static CommandRecord CreateCommand(string deviceId, string action, string issuedBy)
    {
        return new CommandRecord(deviceId, action, issuedBy, CommandResult.Accepted);
    }
}

public sealed class ScadaController
{
    private readonly CommandDispatcher commandDispatcher;

    public ScadaController(CommandDispatcher commandDispatcher)
    {
        this.commandDispatcher = commandDispatcher ?? throw new ArgumentNullException(nameof(commandDispatcher));
    }

    public SirenDevice Siren { get; } = new SirenDevice();

    public SecurityLightDevice SecurityLights { get; } = new SecurityLightDevice();

    public CctvCameraDevice Camera { get; } = new CctvCameraDevice();

    public CommandRecord SetSirenEnabled(bool isOn, string issuedBy)
    {
        return commandDispatcher.SetSirenEnabled(Siren, isOn, issuedBy);
    }

    public CommandRecord SetSirenVolume(int volume, string issuedBy)
    {
        return commandDispatcher.SetSirenVolume(Siren, volume, issuedBy);
    }

    public CommandRecord SetSecurityLightsEnabled(bool isOn, string issuedBy)
    {
        return commandDispatcher.SetSecurityLightsEnabled(SecurityLights, isOn, issuedBy);
    }

    public CommandRecord SetSecurityLightBrightness(int brightness, string issuedBy)
    {
        return commandDispatcher.SetSecurityLightBrightness(SecurityLights, brightness, issuedBy);
    }
}
