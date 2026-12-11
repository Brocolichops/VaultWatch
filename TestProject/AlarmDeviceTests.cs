using VaultWatch;

namespace TestProject;

[TestClass]
public sealed class AlarmDeviceTests
{
    [TestMethod]
    public void ScadaController_DispatchesSirenAndLightCommandsAndAppliesSettings()
    {
        ScadaController controller = new ScadaController(new CommandDispatcher());

        CommandRecord sirenOn = controller.SetSirenEnabled(true, "operator");
        CommandRecord sirenVolume = controller.SetSirenVolume(55, "operator");
        CommandRecord lightsOn = controller.SetSecurityLightsEnabled(true, "operator");
        CommandRecord lightBrightness = controller.SetSecurityLightBrightness(65, "operator");

        Assert.AreEqual("SIREN-01", sirenOn.DeviceId);
        Assert.AreEqual("Activate", sirenOn.Action);
        Assert.AreEqual(CommandResult.Accepted, sirenOn.Result);
        Assert.IsTrue(controller.Siren.IsOn);
        Assert.AreEqual("ON", controller.Siren.StatusText);
        Assert.AreEqual(55, controller.Siren.Volume);

        Assert.AreEqual("LIGHTS-01", lightsOn.DeviceId);
        Assert.AreEqual("Activate", lightsOn.Action);
        Assert.AreEqual(CommandResult.Accepted, lightsOn.Result);
        Assert.AreEqual("SetVolume", sirenVolume.Action);
        Assert.AreEqual("SetBrightness", lightBrightness.Action);
        Assert.IsTrue(controller.SecurityLights.IsOn);
        Assert.AreEqual("ON", controller.SecurityLights.StatusText);
        Assert.AreEqual(65, controller.SecurityLights.Brightness);

        CommandRecord sirenOff = controller.SetSirenEnabled(false, "operator");
        CommandRecord lightsOff = controller.SetSecurityLightsEnabled(false, "operator");
        Assert.AreEqual("Deactivate", sirenOff.Action);
        Assert.AreEqual("Deactivate", lightsOff.Action);
        Assert.IsFalse(controller.Siren.IsOn);
        Assert.IsFalse(controller.SecurityLights.IsOn);
    }

    [TestMethod]
    public void ScadaController_RejectsOutOfRangeSettingsWithoutChangingDevice()
    {
        ScadaController controller = new ScadaController(new CommandDispatcher());

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => controller.SetSirenVolume(101, "operator"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => controller.SetSecurityLightBrightness(-1, "operator"));
        Assert.AreEqual(75, controller.Siren.Volume);
        Assert.AreEqual(80, controller.SecurityLights.Brightness);
    }

    [TestMethod]
    public void Camera_IsAlwaysRecordingAndHasNoUserActivationCommand()
    {
        ScadaController controller = new ScadaController(new CommandDispatcher());

        Assert.IsTrue(controller.Camera.IsRecording);
        Assert.AreEqual("RECORDING CONTINUOUSLY", controller.Camera.StatusText);
    }
}
