using Microsoft.Data.Sqlite;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace VaultWatch;

public partial class MainWindow : Window
{
    private readonly MessageBus messageBus = new MessageBus();
    private readonly List<ReplayDevice> replayDevices;
    private readonly string currentUser;
    private readonly VaultWatchDatabase database;
    private readonly AlarmManager alarmManager; // US-4

    public ObservableCollection<DeviceMessageLog> DeviceLogs { get; } = new ObservableCollection<DeviceMessageLog>();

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

    // US-7: alarms shown in the alarm panel, newest first.
    public ObservableCollection<AlarmEvent> ActiveAlarms { get; } = new ObservableCollection<AlarmEvent>();

    public MainWindow(string currentUser, VaultWatchDatabase database)
    {
        InitializeComponent();
        this.currentUser = currentUser;
        this.database = database;
        DataContext = this;

        messageBus.Subscribe(AddMessage);
        foreach (DeviceMessage message in database.GetRecentDeviceMessages())
        {
            AddMessageToView(message);
        }

        replayDevices = new List<ReplayDevice>
        {
            new ReplayDevice(messageBus, "MOT-BACKHALL-01", "MotionSensor", FileDataSource.FromDataFolder("motion_backhall.csv"), "Back Hall"),
            new ReplayDevice(messageBus, "THM-BACKHALL-01", "ThermalSensor", FileDataSource.FromDataFolder("thermal_backhall.csv"), "Back Hall"),
            new ReplayDevice(messageBus, "GLS-BACKHALL-01", "GlassBreakSensor", FileDataSource.FromDataFolder("glassbreak_backhall.csv"), "Back Hall"),
            new ReplayDevice(messageBus, "CAM-LOBBY-01", "CctvCamera", FileDataSource.FromDataFolder("camera_lobby.csv"), "Lobby"),
            new ReplayDevice(messageBus, "SOS-TELLER-01", "EmergencySosButton", FileDataSource.FromDataFolder("sos_teller.csv"), "Teller Area"),
            new ReplayDevice(messageBus, "VIB-VAULT-01", "VibrationSensor", FileDataSource.FromDataFolder("vibration_vault.csv"), "Vault")
        };

        // US-4: alarm rules. Starts Armed so the break-in demo works until US-13 adds arm/disarm.
        alarmManager = new AlarmManager(
            new IAlarmRule[] { new ConfirmedIntrusionRule(), new GlassBreakRule(), new VibrationRule() },
            new ArmedMode());
        alarmManager.AlarmRaised += OnAlarmRaised;
        alarmManager.ModeChanged += OnModeChanged;
        alarmManager.AlarmAcknowledged += OnAlarmAcknowledged; // US-7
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

        LockdownStatusText.Text = "LOCKDOWN ACTIVE // ALL DOORS LOCKED // SILENT SOS SIMULATED";
        LockdownBanner.Visibility = Visibility.Visible;
    }

    private void AddMessage(DeviceMessage message)
    {
        database.LogDeviceMessage(message, currentUser);
        AddMessageToView(message);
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
        RefreshAlarmList(); // US-7

        // Publishing the alarm on the bus shows it in the message grid and saves it to SQLite.
        messageBus.Publish(new DeviceMessage(
            alarm.DeviceId,
            "AlarmManager",
            $"Alarm: {alarm.Severity}",
            $"[{alarm.Zone}] {alarm.Text}"));
    }

    // US-7: the Acknowledge button on an alarm row.
    private void AcknowledgeAlarm_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is AlarmEvent alarm)
        {
            try
            {
                alarmManager.Acknowledge(alarm.Id, currentUser);
            }
            catch (SqliteException ex)
            {
                ShowDatabaseError(ex);
            }
        }
    }

    // US-7: the acknowledgement goes on the bus, so it appears in the message grid and the SQLite log.
    private void OnAlarmAcknowledged(AlarmEvent alarm)
    {
        messageBus.Publish(new DeviceMessage(
            alarm.DeviceId,
            "AlarmManager",
            "Alarm acknowledged",
            $"[{alarm.Zone}] {alarm.Text} - acknowledged by {alarm.AcknowledgedBy}"));
    }

    private void RefreshAlarmList()
    {
        ActiveAlarms.Clear();
        foreach (AlarmEvent alarm in alarmManager.GetAlarmsNewestFirst())
        {
            ActiveAlarms.Add(alarm);
        }
    }

    private void OnModeChanged(IBuildingMode mode)
    {
        BuildingModeLabel.Text = $"MODE: {mode.Name.ToUpperInvariant()}";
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