using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace VaultWatch;

public partial class MainWindow : Window
{
    private readonly MessageBus messageBus = new MessageBus();
    private readonly List<ReplayDevice> replayDevices;
    private readonly string currentUser;
    private readonly VaultWatchDatabase database;
    private readonly AlarmManager alarmManager; // US-4
    private readonly ScadaController scadaController = new ScadaController(new CommandDispatcher());
    private readonly Dictionary<string, FloorMapSensor> floorMapSensors = new Dictionary<string, FloorMapSensor>(StringComparer.OrdinalIgnoreCase);
    private FloorMapWindow? floorMapWindow;

    public ObservableCollection<DeviceMessageLog> DeviceLogs { get; } = new ObservableCollection<DeviceMessageLog>();

    public ICollectionView DeviceLogsView { get; private set; } = null!;

    public ObservableCollection<DeviceAlert> SensorAlerts { get; } = new ObservableCollection<DeviceAlert>();

    public SirenDevice Siren => scadaController.Siren;

    public SecurityLightDevice SecurityLights => scadaController.SecurityLights;

    public CctvCameraDevice Camera => scadaController.Camera;

    public ObservableCollection<FloorMapRoom> MapRooms { get; } = new ObservableCollection<FloorMapRoom>
    {
        new FloorMapRoom("FRONT LOBBY", "Public entrance and reception",
            new FloorMapSensor("CAM-LOBBY-01", "Lobby camera"),
            new FloorMapSensor("CNT-LOBBY-01", "Front entry contact")),
        new FloorMapRoom("TELLER AREA", "Customer counter and emergency response",
            new FloorMapSensor("SOS-TELLER-01", "Teller SOS button"),
            new FloorMapSensor("SMK-TELLER-01", "Teller smoke detector")),
        new FloorMapRoom("BANK VAULT", "Secured by vault doors 01, 02 and 03",
            new FloorMapSensor("VIB-VAULT-01", "Vault vibration sensor")),
        new FloorMapRoom("BACK HALL / SERVICE CORRIDOR", "Staff access and rear service passage",
            new FloorMapSensor("MOT-BACKHALL-01", "Motion sensor"),
            new FloorMapSensor("THM-BACKHALL-01", "Thermal sensor"),
            new FloorMapSensor("GLS-BACKHALL-01", "Glass-break sensor"),
            new FloorMapSensor("CNT-LOADING-01", "Loading entry contact"))
    };

    public ObservableCollection<DoorLock> DoorLocks { get; } = new ObservableCollection<DoorLock>
    {
        new DoorLock("door-vault-01", "BANK VAULT 01"),
        new DoorLock("door-vault-02", "BANK VAULT 02"),
        new DoorLock("door-vault-03", "BANK VAULT 03"),
        new DoorLock("door-front", "FRONT ENTRANCE"),
        new DoorLock("door-loading", "LOADING ENTRANCE")
    };

    // US-4: simple zone status strip. US-1 can replace it with the full floor map.
    public ObservableCollection<ZoneState> Zones { get; } = new ObservableCollection<ZoneState>
    {
        new ZoneState("Lobby"),
        new ZoneState("Teller Area"),
        new ZoneState("Vault"),
        new ZoneState("Offices"),
        new ZoneState("Back Hall"),
        new ZoneState("Loading Door")
    };

    public MainWindow(string currentUser, VaultWatchDatabase database)
    {
        InitializeComponent();
        this.currentUser = currentUser;
        this.database = database;
        DeviceLogsView = CollectionViewSource.GetDefaultView(DeviceLogs);
        DeviceLogsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DeviceMessageLog.Category)));
        foreach (FloorMapSensor sensor in MapRooms.SelectMany(room => room.Sensors))
        {
            floorMapSensors.Add(sensor.DeviceId, sensor);
        }

        DataContext = this;
        SirenVolumeSlider.Value = Siren.Volume;
        SecurityLightBrightnessSlider.Value = SecurityLights.Brightness;

        messageBus.Subscribe(AddMessage);
        foreach (DeviceMessage message in database.GetRecentDeviceMessages())
        {
            AddMessageToView(message);
            UpdateSensorAlert(message);
        }

        replayDevices = new List<ReplayDevice>
        {
            new ReplayDevice(messageBus, "MOT-BACKHALL-01", "MotionSensor", FileDataSource.FromDataFolder("motion_backhall.csv"), "Back Hall"),
            new ReplayDevice(messageBus, "THM-BACKHALL-01", "ThermalSensor", FileDataSource.FromDataFolder("thermal_backhall.csv"), "Back Hall"),
            new ReplayDevice(messageBus, "GLS-BACKHALL-01", "GlassBreakSensor", FileDataSource.FromDataFolder("glassbreak_backhall.csv"), "Back Hall"),
            new ReplayDevice(messageBus, "CAM-LOBBY-01", "CctvCamera", FileDataSource.FromDataFolder("camera_lobby.csv"), "Lobby"),
            new ReplayDevice(messageBus, "SOS-TELLER-01", "EmergencySosButton", FileDataSource.FromDataFolder("sos_teller.csv"), "Teller Area"),
            new ReplayDevice(messageBus, "CNT-LOBBY-01", "EntryContact", FileDataSource.FromDataFolder("lobby_contact.csv"), "Lobby"),
            new ReplayDevice(messageBus, "SMK-TELLER-01", "SmokeDetector", FileDataSource.FromDataFolder("teller_smoke.csv"), "Teller Area"),
            new ReplayDevice(messageBus, "VIB-VAULT-01", "VaultVibrationSensor", FileDataSource.FromDataFolder("vault_vibration.csv"), "Vault"),
            new ReplayDevice(messageBus, "CNT-LOADING-01", "EntryContact", FileDataSource.FromDataFolder("loading_contact.csv"), "Loading Door")
        };

        // US-4: alarm rules. Starts Armed so the break-in demo works until US-13 adds arm/disarm.
        alarmManager = new AlarmManager(
            new IAlarmRule[] { new ConfirmedIntrusionRule() },
            new ArmedMode());
        alarmManager.AlarmRaised += OnAlarmRaised;
        alarmManager.ModeChanged += OnModeChanged;
        messageBus.Subscribe(alarmManager.Evaluate);
        BuildingModeLabel.Text = $"MODE: {alarmManager.Mode.Name.ToUpperInvariant()}";
    }

    private void SendMessages_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            foreach (ReplayDevice replayDevice in replayDevices)
            {
                replayDevice.Tick();
            }
        }
        catch (SqliteException ex)
        {
            ShowDatabaseError(ex);
        }
    }

    private void LockDoor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is DoorLock doorLock)
        {
            CommandResult result = doorLock.Lock();
            ReportCommand(new CommandRecord(doorLock.DeviceId, "Lock", currentUser, result));
        }
    }

    private void UnlockDoor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is DoorLock doorLock)
        {
            MessageBoxResult answer = MessageBox.Show(
               this,
               $"Unlock {doorLock.Name}?",
               "Confirm unlock",
               MessageBoxButton.YesNo,
               MessageBoxImage.Warning);

            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            CommandResult result = doorLock.Unlock(confirmed: true);
            ReportCommand(new CommandRecord(doorLock.DeviceId, "Unlock", currentUser, result));
        }
    }

    private void BuildingModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (alarmManager.Mode is DisarmedMode)
        {
            alarmManager.SetMode(new ArmedMode());
            SetAllRoomsArmed(true);
            foreach (DoorLock doorLock in DoorLocks)
            {
                ReportCommand(new CommandRecord(doorLock.DeviceId, "Lock", currentUser, doorLock.Lock()));
            }

            return;
        }

        MessageBoxResult answer = MessageBox.Show(
            this,
            "Disarm the building? Alarm monitoring will stop until it is armed again.",
            "Confirm disarm",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Yes)
        {
            alarmManager.SetMode(new DisarmedMode());
            SetAllRoomsArmed(false);
        }
    }

    private void OpenFloorMap_Click(object sender, RoutedEventArgs e)
    {
        if (floorMapWindow is not null)
        {
            floorMapWindow.Activate();
            return;
        }

        floorMapWindow = new FloorMapWindow(MapRooms, currentUser, database)
        {
            Owner = this
        };
        floorMapWindow.Closed += (_, _) => floorMapWindow = null;
        floorMapWindow.Show();
    }

    private void SetAllRoomsArmed(bool isArmed)
    {
        foreach (FloorMapRoom room in MapRooms)
        {
            room.IsArmed = isArmed;
        }
    }

    private void InitiateLockdown_Click(object sender, RoutedEventArgs e)
    {
        LockdownAuthenticationWindow authenticationWindow = new LockdownAuthenticationWindow
        {
            Owner = this
        };

        if (authenticationWindow.ShowDialog() != true)
        {
            return;
        }

        try
        {
            database.LogClientEvent("SYSTEM", "LockdownInitiated", "Activated", currentUser, "All access points were locked down.");
        }
        catch (SqliteException ex)
        {
            ShowDatabaseError(ex);
            return;
        }

        foreach (DoorLock doorLock in DoorLocks)
        {
            doorLock.ActivateLockdown();
        }

        SetAllRoomsArmed(true);
        LockdownStatusText.Text = "LOCKDOWN ACTIVE // ALL DOORS LOCKED // SILENT SOS SIMULATED";
        LockdownBanner.Visibility = Visibility.Visible;
        alarmManager.SetMode(new LockdownMode());
    }

    private void AddMessage(DeviceMessage message)
    {
        database.LogDeviceMessage(message, currentUser);
        AddMessageToView(message);
        UpdateSensorAlert(message);
    }

    private void UpdateSensorAlert(DeviceMessage message)
    {
        DeviceAlert? currentAlert = SensorAlerts.FirstOrDefault(
            alert => string.Equals(alert.DeviceId, message.DeviceId, StringComparison.OrdinalIgnoreCase));
        bool isWarning = string.Equals(message.Status, "Warning", StringComparison.OrdinalIgnoreCase);
        bool isFault = string.Equals(message.Status, "Fault", StringComparison.OrdinalIgnoreCase);

        if (isWarning || isFault)
        {
            if (currentAlert is not null
                && string.Equals(currentAlert.Status, "Fault", StringComparison.OrdinalIgnoreCase)
                && isWarning)
            {
                return;
            }

            if (currentAlert is not null)
            {
                SensorAlerts.Remove(currentAlert);
            }

            SensorAlerts.Insert(0, new DeviceAlert(
                message.DeviceId,
                message.ModuleName,
                isFault ? "Fault" : "Warning",
                message.Value,
                message.Time));
            return;
        }

        if (message is TelemetryMessage telemetry
            && string.Equals(telemetry.Status, "Normal", StringComparison.OrdinalIgnoreCase)
            && currentAlert is not null)
        {
            SensorAlerts.Remove(currentAlert);
        }
    }

    private void AcknowledgeSensorAlert_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is DeviceAlert alert)
        {
            SensorAlerts.Remove(alert);
        }
    }

    private void SirenToggleButton_Click(object sender, RoutedEventArgs e)
    {
        CommandRecord command = scadaController.SetSirenEnabled(!Siren.IsOn, currentUser);
        SirenToggleButton.Content = Siren.IsOn ? "TURN SIREN OFF" : "ACTIVATE SIREN";
        RecordAlarmCommand(command, $"Siren {(Siren.IsOn ? "on" : "off")}; volume {Siren.Volume}%.");
        if (Siren.IsOn)
        {
            ShowPoliceAlertNotice();
        }
    }

    private void SirenVolumeButton_Click(object sender, RoutedEventArgs e)
    {
        int volume = (int)Math.Round(SirenVolumeSlider.Value);
        CommandRecord command = scadaController.SetSirenVolume(volume, currentUser);
        RecordAlarmCommand(command, $"Siren volume set to {Siren.Volume}%.");
    }

    private void SecurityLightsToggleButton_Click(object sender, RoutedEventArgs e)
    {
        CommandRecord command = scadaController.SetSecurityLightsEnabled(!SecurityLights.IsOn, currentUser);
        SecurityLightsToggleButton.Content = SecurityLights.IsOn ? "TURN LIGHTS OFF" : "ACTIVATE LIGHTS";
        RecordAlarmCommand(command, $"Security lights {(SecurityLights.IsOn ? "on" : "off")}; brightness {SecurityLights.Brightness}%.");
        if (SecurityLights.IsOn)
        {
            ShowPoliceAlertNotice();
        }
    }

    private void SecurityLightBrightnessButton_Click(object sender, RoutedEventArgs e)
    {
        int brightness = (int)Math.Round(SecurityLightBrightnessSlider.Value);
        CommandRecord command = scadaController.SetSecurityLightBrightness(brightness, currentUser);
        RecordAlarmCommand(command, $"Security light brightness set to {SecurityLights.Brightness}%.");
    }

    private void RecordAlarmCommand(CommandRecord command, string details)
    {
        try
        {
            database.LogClientEvent(command.DeviceId, command.Action, command.Result.ToString(), command.IssuedBy, details);
        }
        catch (SqliteException ex)
        {
            ShowDatabaseError(ex);
        }
    }

    private void ShowPoliceAlertNotice()
    {
        MessageBox.Show(
            this,
            "Police have been alerted (simulation only). This application does not contact real emergency services.",
            "Security alarm activated",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private void AddMessageToView(DeviceMessage message)
    {
        DeviceMessageLog? deviceLog = DeviceLogs.FirstOrDefault(
            log => string.Equals(log.DeviceId, message.DeviceId, StringComparison.OrdinalIgnoreCase));

        if (deviceLog is null)
        {
            deviceLog = new DeviceMessageLog(message.DeviceId, message.ModuleName);
            DeviceLogs.Add(deviceLog);
        }

        deviceLog.Messages.Add(message);
        bool isTelemetry = message is TelemetryMessage
            || string.Equals(message.MessageType, "Reading", StringComparison.OrdinalIgnoreCase);
        if (floorMapSensors.TryGetValue(message.DeviceId, out FloorMapSensor? sensor)
            && (isTelemetry
                || string.Equals(message.Status, "Warning", StringComparison.OrdinalIgnoreCase)
                || string.Equals(message.Status, "Fault", StringComparison.OrdinalIgnoreCase)))
        {
            sensor.UpdateStatus(message.Status, isTelemetry ? message.Value : null, message.Time);
        }
    }

    private void ReportCommand(CommandRecord command)
    {
        try
        {
            messageBus.Publish(new DeviceMessage(
                command.DeviceId,
                "DoorLock",
                $"Command: {command.Action}",
                $"{command.Result} (by {command.IssuedBy})"));
        }
        catch (SqliteException ex)
        {
            ShowDatabaseError(ex);
        }
    }

    private void OnAlarmRaised(AlarmEvent alarm)
    {
        ZoneState? zone = Zones.FirstOrDefault(
            z => string.Equals(z.Name, alarm.Zone, StringComparison.OrdinalIgnoreCase));
        zone?.Raise(alarm.Severity);

        DeviceMessageLog? sourceLog = DeviceLogs.FirstOrDefault(
            log => string.Equals(log.DeviceId, alarm.DeviceId, StringComparison.OrdinalIgnoreCase));
        string moduleName = sourceLog?.ModuleName ?? "MotionSensor";
        string alertStatus = alarm.Severity == AlarmSeverity.Critical ? "Fault" : "Warning";

        messageBus.Publish(new DeviceMessage(
            alarm.DeviceId,
            moduleName,
            $"Alarm: {alarm.Severity}",
            $"[{alarm.Zone}] {alarm.Text}",
            alarm.Time)
        {
            Status = alertStatus
        });
    }

    private void OnModeChanged(IBuildingMode mode)
    {
        BuildingModeLabel.Text = $"MODE: {mode.Name.ToUpperInvariant()}";
        BuildingModeButton.Content = mode is DisarmedMode ? "ARM BUILDING" : "DISARM BUILDING";
        BuildingModeButton.IsEnabled = mode is DisarmedMode or ArmedMode or AlarmMode;
    }

    private void ShowDatabaseError(SqliteException exception)
    {
        MessageBox.Show(
            this,
            $"Could not save the event to the local database: {exception.Message}",
            "Database error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}