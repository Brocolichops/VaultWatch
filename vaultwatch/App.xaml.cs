using Microsoft.Data.Sqlite;
using System.IO;
using System.Windows;

namespace VaultWatch;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        VaultWatchDatabase database;
        try
        {
            database = new VaultWatchDatabase();
        }
        catch (Exception ex) when (ex is IOException
            or UnauthorizedAccessException
            or SqliteException)
        {
            MessageBox.Show(
                $"VaultWatch could not initialize its local database: {ex.Message}",
                "Database error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
            return;
        }

        LoginWindow loginWindow = new LoginWindow(database);
        if (loginWindow.ShowDialog() != true)
        {
            Shutdown();
            return;
        }

        try
        {
            MainWindow mainWindow = new MainWindow(loginWindow.LoggedInUsername, database);
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
        }
        catch (Exception ex) when (ex is SqliteException or FormatException)
        {
            MessageBox.Show(
                $"VaultWatch could not load its event history: {ex.Message}",
                "Database error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }
}
