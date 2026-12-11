using Microsoft.Data.Sqlite;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace VaultWatch;

public partial class FloorMapWindow : Window
{
    private readonly string currentUser;
    private readonly VaultWatchDatabase database;

    public FloorMapWindow(ObservableCollection<FloorMapRoom> mapRooms, string currentUser, VaultWatchDatabase database)
    {
        InitializeComponent();
        MapRooms = mapRooms;
        this.currentUser = currentUser;
        this.database = database;
        DataContext = this;
    }

    public ObservableCollection<FloorMapRoom> MapRooms { get; }

    private void SensorDetails_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not FloorMapSensor sensor)
        {
            return;
        }

        string lastReported = sensor.LastReportedAt?.ToLocalTime().ToString("G") ?? "Never";
        string details = $"Device: {sensor.DeviceId}\nSensor: {sensor.Label}\nStatus: {sensor.Status}\nLatest reading: {sensor.LatestValue}\nLast reported: {lastReported}";
        MessageBox.Show(
            this,
            details,
            "Live device details",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void RoomArmButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not FloorMapRoom room)
        {
            return;
        }

        bool armRoom = !room.IsArmed;
        string action = armRoom ? "RoomArmed" : "RoomDisarmed";
        try
        {
            database.LogClientEvent(room.Name, action, "Updated", currentUser, $"{room.Name} changed to {(armRoom ? "armed" : "disarmed")}.");
            room.IsArmed = armRoom;
        }
        catch (SqliteException ex)
        {
            MessageBox.Show(
                this,
                $"Could not save the room state to the local database: {ex.Message}",
                "Database error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
