using System.Globalization;

// A device reading on the message bus. It is a DeviceMessage, so the existing message grid
// shows it unchanged, but rules (alarms) can read the number and status without parsing text.
public class TelemetryMessage : DeviceMessage
{
    // US-4: zone is optional so existing callers and tests still compile.
    public TelemetryMessage(string deviceId, string moduleName, DataSample sample, string zone = "")
        : base(deviceId, moduleName, "Reading",
               $"{sample.Value.ToString(CultureInfo.InvariantCulture)} ({sample.Status})")
    {
        Tick = sample.Tick;
        NumericValue = sample.Value;
        base.Status = sample.Status;
        Zone = zone;
    }

    public int Tick { get; }

    public double NumericValue { get; }

    // The zone this device is in, for example "Back Hall" (US-4).
    public string Zone { get; }
}