using System.Globalization;
using System.Windows;

namespace VaultWatch;

public partial class DeviceSettingsWindow : Window
{
    public DeviceSettingsWindow(DeviceSettings settings)
    {
        InitializeComponent();
        DeviceHeading.Text = settings.DeviceId;
        ModuleHeading.Text = settings.ModuleName;
        ThresholdTextBox.Text = settings.Threshold.ToString("G", CultureInfo.CurrentCulture);
        SensitivitySlider.Value = settings.Sensitivity;
    }

    public double Threshold { get; private set; }

    public int Sensitivity { get; private set; }

    private void SensitivitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SensitivityValueText is not null)
        {
            SensitivityValueText.Text = $"{(int)Math.Round(e.NewValue)} / 10";
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(ThresholdTextBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double threshold)
            || !double.IsFinite(threshold))
        {
            ValidationText.Visibility = Visibility.Visible;
            ThresholdTextBox.Focus();
            ThresholdTextBox.SelectAll();
            return;
        }

        Threshold = threshold;
        Sensitivity = (int)Math.Round(SensitivitySlider.Value);
        DialogResult = true;
    }
}
