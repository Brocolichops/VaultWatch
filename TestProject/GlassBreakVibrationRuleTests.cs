using System.IO;
namespace TestProject
{
    // US-10: Glass break and vibration alerts
    [TestClass]
    public sealed class GlassBreakVibrationRuleTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 3, 0, 0, DateTimeKind.Utc);

        private static TelemetryMessage Reading(string module, string deviceId, double value, int seconds, string zone)
        {
            DataSample sample = new DataSample(1, value, "Normal");
            return new TelemetryMessage(deviceId, module, sample, zone) { Time = T0.AddSeconds(seconds) };
        }

        private static TelemetryMessage Glass(double value, int seconds = 0)
            => Reading("GlassBreakSensor", "GLS-01", value, seconds, "Back Hall");

        private static TelemetryMessage Vibration(double value, int seconds = 0, string deviceId = "VIB-01")
            => Reading("VibrationSensor", deviceId, value, seconds, "Vault");

        // ---- Glass break ----

        [TestMethod]
        public void GlassBreak_AboveThreshold_WhenArmed_RaisesAlarmForThatZone()
        {
            GlassBreakRule rule = new GlassBreakRule();

            AlarmEvent? alarm = rule.Evaluate(Glass(92), new ArmedMode());

            Assert.IsNotNull(alarm);
            Assert.AreEqual(AlarmSeverity.Critical, alarm.Severity);
            Assert.AreEqual("Back Hall", alarm.Zone);
            Assert.AreEqual("GLS-01", alarm.DeviceId);
            Assert.IsFalse(alarm.TriggersAlarmMode);
        }

        [TestMethod]
        public void GlassBreak_BelowThreshold_RaisesNoAlarm()
        {
            GlassBreakRule rule = new GlassBreakRule();

            Assert.IsNull(rule.Evaluate(Glass(35), new ArmedMode()));
        }

        [TestMethod]
        public void GlassBreak_ThresholdEdge_OnlyAboveRaisesAlarm()
        {
            GlassBreakRule rule = new GlassBreakRule(soundThreshold: 80.0);

            Assert.IsNull(rule.Evaluate(Glass(80.0), new ArmedMode()));
            Assert.IsNotNull(rule.Evaluate(Glass(80.1, 1), new ArmedMode()));
        }

        [TestMethod]
        public void GlassBreak_WhenDisarmed_RaisesNoAlarm()
        {
            GlassBreakRule rule = new GlassBreakRule();

            Assert.IsNull(rule.Evaluate(Glass(92), new DisarmedMode()));
        }

        [TestMethod]
        public void GlassBreak_StillAlarms_WhenBuildingIsAlreadyInAlarmMode()
        {
            GlassBreakRule rule = new GlassBreakRule();

            Assert.IsNotNull(rule.Evaluate(Glass(92), new AlarmMode()));
        }

        [TestMethod]
        public void GlassBreak_LoudForSeveralTicks_RaisesOneAlarm_ThenAgainAfterQuiet()
        {
            GlassBreakRule rule = new GlassBreakRule();

            Assert.IsNotNull(rule.Evaluate(Glass(92, 0), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Glass(88, 1), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Glass(40, 2), new ArmedMode()));
            Assert.IsNotNull(rule.Evaluate(Glass(95, 3), new ArmedMode()));
        }

        [TestMethod]
        public void GlassBreak_CustomThreshold_IsUsed()
        {
            GlassBreakRule rule = new GlassBreakRule(soundThreshold: 50.0);

            Assert.IsNotNull(rule.Evaluate(Glass(60), new ArmedMode()));
        }

        [TestMethod]
        public void GlassBreak_IgnoresOtherDevices()
        {
            GlassBreakRule rule = new GlassBreakRule();
            TelemetryMessage motion = Reading("MotionSensor", "MOT-01", 99, 0, "Back Hall");

            Assert.IsNull(rule.Evaluate(motion, new ArmedMode()));
        }

        // ---- Vibration ----

        [TestMethod]
        public void Vibration_ThreeTicksAboveThreshold_RaisesCriticalForVault()
        {
            VibrationRule rule = new VibrationRule();

            Assert.IsNull(rule.Evaluate(Vibration(71, 0), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(78, 1), new ArmedMode()));
            AlarmEvent? alarm = rule.Evaluate(Vibration(80, 2), new ArmedMode());

            Assert.IsNotNull(alarm);
            Assert.AreEqual(AlarmSeverity.Critical, alarm.Severity);
            Assert.AreEqual("Vault", alarm.Zone);
        }

        [TestMethod]
        public void Vibration_ShortBump_RaisesNoAlarm()
        {
            VibrationRule rule = new VibrationRule();

            Assert.IsNull(rule.Evaluate(Vibration(62, 0), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(9, 1), new ArmedMode()));
        }

        [TestMethod]
        public void Vibration_TwoTicksThenQuiet_ThenOneTick_RaisesNoAlarm()
        {
            VibrationRule rule = new VibrationRule();

            Assert.IsNull(rule.Evaluate(Vibration(70, 0), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(70, 1), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(5, 2), new ArmedMode()));   // the run is broken
            Assert.IsNull(rule.Evaluate(Vibration(70, 3), new ArmedMode()));  // counts as tick 1 again
        }

        [TestMethod]
        public void Vibration_WorksInEveryBuildingMode()
        {
            foreach (IBuildingMode mode in new IBuildingMode[]
                     { new DisarmedMode(), new ArmedMode(), new AlarmMode(), new LockdownMode() })
            {
                VibrationRule rule = new VibrationRule();
                rule.Evaluate(Vibration(70, 0), mode);
                rule.Evaluate(Vibration(70, 1), mode);

                Assert.IsNotNull(rule.Evaluate(Vibration(70, 2), mode), $"No alarm in {mode.Name} mode.");
            }
        }

        [TestMethod]
        public void Vibration_ThresholdEdge_ExactlyAtThresholdDoesNotCount()
        {
            VibrationRule rule = new VibrationRule(levelThreshold: 50.0);

            rule.Evaluate(Vibration(50.0, 0), new ArmedMode());
            rule.Evaluate(Vibration(50.0, 1), new ArmedMode());

            Assert.IsNull(rule.Evaluate(Vibration(50.0, 2), new ArmedMode()));
        }

        [TestMethod]
        public void Vibration_KeepsGoing_RaisesOneAlarm_ThenAgainForTheNextRun()
        {
            VibrationRule rule = new VibrationRule();
            int alarms = 0;

            for (int i = 0; i < 6; i++)
            {
                if (rule.Evaluate(Vibration(70, i), new ArmedMode()) is not null)
                {
                    alarms++;
                }
            }

            Assert.AreEqual(1, alarms); // ticks 4, 5 and 6 do not repeat it

            rule.Evaluate(Vibration(5, 6), new ArmedMode());
            rule.Evaluate(Vibration(70, 7), new ArmedMode());
            rule.Evaluate(Vibration(70, 8), new ArmedMode());
            Assert.IsNotNull(rule.Evaluate(Vibration(70, 9), new ArmedMode()));
        }

        [TestMethod]
        public void Vibration_EachDeviceIsCountedSeparately()
        {
            VibrationRule rule = new VibrationRule();

            Assert.IsNull(rule.Evaluate(Vibration(70, 0, "VIB-01"), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(70, 0, "VIB-02"), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(70, 1, "VIB-01"), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Vibration(70, 1, "VIB-02"), new ArmedMode()));

            Assert.IsNotNull(rule.Evaluate(Vibration(70, 2, "VIB-01"), new ArmedMode()));
        }

        [TestMethod]
        public void Vibration_IgnoresOtherDevices()
        {
            VibrationRule rule = new VibrationRule(ticksRequired: 1);
            TelemetryMessage glass = Reading("GlassBreakSensor", "GLS-01", 99, 0, "Back Hall");

            Assert.IsNull(rule.Evaluate(glass, new ArmedMode()));
        }

        [TestMethod]
        public void Vibration_TicksRequiredBelowOne_IsRejected()
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new VibrationRule(50.0, 0));
        }

        // ---- Together with AlarmManager ----

        [TestMethod]
        public void Manager_VibrationAlarm_IsRaisedWithoutChangingTheBuildingMode()
        {
            AlarmManager manager = new AlarmManager(
                new IAlarmRule[] { new ConfirmedIntrusionRule(), new GlassBreakRule(), new VibrationRule() },
                new DisarmedMode());
            List<AlarmEvent> raised = new List<AlarmEvent>();
            manager.AlarmRaised += raised.Add;

            manager.Evaluate(Vibration(70, 0));
            manager.Evaluate(Vibration(70, 1));
            manager.Evaluate(Vibration(70, 2));

            Assert.AreEqual(1, raised.Count);
            Assert.AreEqual("Vault", raised[0].Zone);
            Assert.AreEqual("Disarmed", manager.Mode.Name);
        }

        // ---- The real data files (the scenarios from the demo) ----

        private static List<TelemetryMessage> ReplayFile(string fileName, string module, string deviceId, string zone)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "data", fileName);
            FileDataSource source = new FileDataSource(path);
            Assert.IsTrue(source.IsAvailable, $"Could not load {fileName}: {source.Error}");

            int rows = File.ReadLines(path).Skip(1).Count(line => line.Trim().Length > 0);
            List<TelemetryMessage> messages = new List<TelemetryMessage>();

            for (int i = 0; i < rows; i++)
            {
                Assert.IsTrue(CsvSampleParser.TryParse(source.NextLine(), out DataSample sample));
                messages.Add(new TelemetryMessage(deviceId, module, sample, zone) { Time = T0.AddSeconds(i) });
            }

            return messages;
        }

        [TestMethod]
        public void DataFile_VibrationVault_HasOneBumpAndOneDrillingRun()
        {
            VibrationRule rule = new VibrationRule();
            int alarms = 0;

            foreach (TelemetryMessage message in ReplayFile("vibration_vault.csv", "VibrationSensor", "VIB-VAULT-01", "Vault"))
            {
                if (rule.Evaluate(message, new ArmedMode()) is not null)
                {
                    alarms++;
                }
            }

            Assert.AreEqual(1, alarms);
        }

        [TestMethod]
        public void DataFile_GlassBreakBackHall_RaisesOneAlarmForTheLoudPart()
        {
            GlassBreakRule rule = new GlassBreakRule();
            int alarms = 0;

            foreach (TelemetryMessage message in ReplayFile("glassbreak_backhall.csv", "GlassBreakSensor", "GLS-BACKHALL-01", "Back Hall"))
            {
                if (rule.Evaluate(message, new ArmedMode()) is not null)
                {
                    alarms++;
                }
            }

            Assert.AreEqual(1, alarms);
        }
    }
}