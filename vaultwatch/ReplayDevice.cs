// A device that replays its own data file (US-3). One tick = one line from the data source.
// Works for any sensor type, so scenarios (break-in, SOS, camera offline) are just CSV files.
public sealed class ReplayDevice : ISensor
{
    private readonly MessageBus messageBus;
    private readonly string deviceId;
    private readonly string moduleName;
    private readonly IDataSource source;
    private readonly string zone;
    private int missedTicks;
    private bool faultReported;

    public ReplayDevice(MessageBus messageBus, string deviceId, string moduleName, IDataSource source, string zone = "")
    {
        this.messageBus = messageBus;
        this.deviceId = deviceId;
        this.moduleName = moduleName;
        this.source = source;
        this.zone = zone;
    }

    // The last reading that parsed correctly. Kept when a bad line is skipped (NFR-006).
    public DataSample? LastGoodSample { get; private set; }

    public void Tick()
    {
        if (source is FileDataSource fileSource && fileSource.Error is not null)
        {
            Warn($"Could not read the data source: {fileSource.Error}");
            ReportFault(fileSource.Error);
            return;
        }

        string? line;
        try
        {
            line = source.NextLine();
        }
        catch (Exception ex)
        {
            Warn($"Could not read the data source: {ex.Message}");
            ReportFault(ex.Message);
            return;
        }

        if (line is null)
        {
            MissedTick("No data available from the data source");
            return;
        }

        if (!CsvSampleParser.TryParse(line, out DataSample sample))
        {
            MissedTick($"Skipped malformed line: {line}");
            return;
        }

        LastGoodSample = sample;
        missedTicks = 0;
        faultReported = false;
        messageBus.Publish(new TelemetryMessage(deviceId, moduleName, sample, zone));
    }

    // Lets the existing "SEND SENSOR MESSAGES" button drive this device.
    public void SendMessage()
    {
        Tick();
    }

    private void MissedTick(string warning)
    {
        Warn(warning);
        missedTicks++;
        if (missedTicks >= 3)
        {
            ReportFault($"Device missed {missedTicks} consecutive ticks.");
        }
    }

    private void ReportFault(string details)
    {
        if (faultReported)
        {
            return;
        }

        faultReported = true;
        messageBus.Publish(new DeviceMessage(deviceId, moduleName, "Fault", details)
        {
            Status = "Fault"
        });
    }

    private void Warn(string text)
    {
        messageBus.Publish(new DeviceMessage(deviceId, moduleName, "Warning", text)
        {
            Status = "Warning"
        });
    }
}