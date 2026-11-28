using Microsoft.Data.Sqlite;
using System.IO;
using System.Windows;

namespace VaultWatch;

public partial class LoginWindow : Window
{
    private const int MaximumFailedAttempts = 4;
    private readonly VaultWatchDatabase database;

    private static readonly string LockoutFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VaultWatch",
        "login.locked");

    private int failedAttempts;
    private bool isLockedOut;

    public string LoggedInUsername { get; private set; } = string.Empty;

    public LoginWindow(VaultWatchDatabase database)
    {
        this.database = database;
        InitializeComponent();

        if (File.Exists(LockoutFilePath))
        {
            isLockedOut = true;
            SetLockedOutState();
            LoginStatusText.Text = "Sign-in remains disabled. Administrator approval is required.";
            AdminUsernameTextBox.Focus();
        }
        else
        {
            UsernameTextBox.Focus();
        }
    }

    private void Login_Click(object sender, RoutedEventArgs e)
    {
        if (isLockedOut)
        {
            return;
        }

        string username = UsernameTextBox.Text.Trim();
        if (!TryAuthenticate(username, PasswordBox.Password, "User", out bool authenticated, out string? databaseError))
        {
            LoginStatusText.Text = databaseError;
            return;
        }

        try
        {
            database.LogSecurityEvent(
                authenticated ? "SignInSucceeded" : "SignInFailed",
                username,
                authenticated ? "User authenticated." : "Invalid credentials.");
        }
        catch (SqliteException ex)
        {
            LoginStatusText.Text = $"Could not record the sign-in event: {ex.Message}";
            return;
        }

        if (authenticated)
        {
            failedAttempts = 0;
            LoggedInUsername = username;
            DialogResult = true;
            return;
        }

        failedAttempts++;
        PasswordBox.Clear();

        if (failedAttempts >= MaximumFailedAttempts)
        {
            isLockedOut = true;
            SetLockedOutState();

            try
            {
                string? lockoutDirectory = Path.GetDirectoryName(LockoutFilePath);
                if (lockoutDirectory is null)
                {
                    throw new IOException("The lockout storage path is invalid.");
                }

                Directory.CreateDirectory(lockoutDirectory);
                File.WriteAllText(LockoutFilePath, string.Empty);
                LoginStatusText.Text = "Sign-in disabled. An administrator must approve access.";
            }
            catch (IOException ex)
            {
                LoginStatusText.Text = $"Sign-in is locked for this session, but the lockout could not be saved: {ex.Message}";
            }
            catch (UnauthorizedAccessException ex)
            {
                LoginStatusText.Text = $"Sign-in is locked for this session, but the lockout could not be saved: {ex.Message}";
            }

            return;
        }

        int attemptsRemaining = MaximumFailedAttempts - failedAttempts;
        LoginStatusText.Text = $"Invalid username or password. {attemptsRemaining} attempt(s) remaining.";
    }

    private void ApproveUnlock_Click(object sender, RoutedEventArgs e)
    {
        string administratorUsername = AdminUsernameTextBox.Text.Trim();
        if (!TryAuthenticate(administratorUsername, AdminPasswordBox.Password, "Admin", out bool administratorAuthenticated, out string? databaseError))
        {
            AdminStatusText.Text = databaseError;
            return;
        }

        if (!administratorAuthenticated)
        {
            try
            {
                database.LogSecurityEvent("AdminSignInFailed", administratorUsername, "Invalid administrator credentials.");
            }
            catch (SqliteException ex)
            {
                AdminStatusText.Text = $"Could not record the administrator sign-in event: {ex.Message}";
                return;
            }

            AdminStatusText.Text = "Administrator credentials were not accepted.";
            AdminPasswordBox.Clear();
            return;
        }

        try
        {
            database.LogSecurityEvent("LockoutCleared", administratorUsername, "Administrator approved sign-in reactivation.");
            File.Delete(LockoutFilePath);
        }
        catch (SqliteException ex)
        {
            AdminStatusText.Text = $"Could not record administrator approval: {ex.Message}";
            return;
        }
        catch (IOException ex)
        {
            AdminStatusText.Text = $"Could not clear the saved lockout: {ex.Message}";
            return;
        }
        catch (UnauthorizedAccessException ex)
        {
            AdminStatusText.Text = $"Could not clear the saved lockout: {ex.Message}";
            return;
        }

        failedAttempts = 0;
        isLockedOut = false;
        UsernameTextBox.IsEnabled = true;
        PasswordBox.IsEnabled = true;
        LoginButton.IsEnabled = true;
        AdminApprovalPanel.Visibility = Visibility.Collapsed;
        AdminUsernameTextBox.Clear();
        AdminPasswordBox.Clear();
        AdminStatusText.Text = string.Empty;
        LoginStatusText.Text = "Access re-enabled by administrator. Sign in to continue.";
        UsernameTextBox.Focus();
    }

    private bool TryAuthenticate(
        string username,
        string password,
        string requiredRole,
        out bool authenticated,
        out string? error)
    {
        try
        {
            authenticated = database.Authenticate(username, password, requiredRole);
            error = null;
            return true;
        }
        catch (SqliteException ex)
        {
            authenticated = false;
            error = $"Could not authenticate from the local database: {ex.Message}";
            return false;
        }
    }

    private void SetLockedOutState()
    {
        UsernameTextBox.IsEnabled = false;
        PasswordBox.IsEnabled = false;
        LoginButton.IsEnabled = false;
        AdminApprovalPanel.Visibility = Visibility.Visible;
    }
}
