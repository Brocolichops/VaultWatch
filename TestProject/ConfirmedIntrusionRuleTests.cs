namespace TestProject
{
    // US-4: Confirmed intrusion alarm
    [TestClass]
    public sealed class ConfirmedIntrusionRuleTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 2, 14, 0, DateTimeKind.Utc);

        private static TelemetryMessage Reading(string module, double value, int secondsAfterT0, string zone)
        {
            string deviceId = module == "MotionSensor" ? "MOT-01" : "THM-01";
            DataSample sample = new DataSample(1, value, value > 0 ? "Alarm" : "Normal");
            return new TelemetryMessage(deviceId, module, sample, zone) { Time = T0.AddSeconds(secondsAfterT0) };
        }

        private static TelemetryMessage Motion(double value, int seconds, string zone = "Back Hall")
            => Reading("MotionSensor", value, seconds, zone);

        private static TelemetryMessage Heat(double value, int seconds, string zone = "Back Hall")
            => Reading("ThermalSensor", value, seconds, zone);

        // ---- Rule tests (the scenarios from the SRS) ----

        [TestMethod]
        public void MotionOnly_WhenArmed_RaisesWarning()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();

            AlarmEvent? alarm = rule.Evaluate(Motion(1, 0), new ArmedMode());
            AlarmEvent? heatAlarm = rule.Evaluate(Heat(25, 1), new ArmedMode()); // below threshold

            Assert.IsNotNull(alarm);
            Assert.AreEqual(AlarmSeverity.Warning, alarm.Severity);
            Assert.AreEqual("Back Hall", alarm.Zone);
            Assert.IsFalse(alarm.TriggersAlarmMode);
            Assert.IsNull(heatAlarm);
        }

        [TestMethod]
        public void MotionThenHeatWithinWindow_RaisesCritical()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();
            rule.Evaluate(Motion(1, 0), new ArmedMode());

            AlarmEvent? alarm = rule.Evaluate(Heat(38.2, 3), new ArmedMode());

            Assert.IsNotNull(alarm);
            Assert.AreEqual(AlarmSeverity.Critical, alarm.Severity);
            Assert.AreEqual("Back Hall", alarm.Zone);
            Assert.IsTrue(alarm.TriggersAlarmMode);
        }

        [TestMethod]
        public void HeatExactlyAtWindowEdge_RaisesCritical()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();
            rule.Evaluate(Motion(1, 0), new ArmedMode());

            AlarmEvent? alarm = rule.Evaluate(Heat(38.2, 5), new ArmedMode());

            Assert.IsNotNull(alarm);
            Assert.AreEqual(AlarmSeverity.Critical, alarm.Severity);
        }

        [TestMethod]
        public void HeatOutsideWindow_RaisesNoAlarm()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();
            rule.Evaluate(Motion(1, 0), new ArmedMode());

            AlarmEvent? alarm = rule.Evaluate(Heat(38.2, 6), new ArmedMode());

            Assert.IsNull(alarm);
        }

        [TestMethod]
        public void HeatAtThreshold_IsNotAbove_RaisesNoAlarm()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule(heatThreshold: 32.0);
            rule.Evaluate(Motion(1, 0), new ArmedMode());

            Assert.IsNull(rule.Evaluate(Heat(32.0, 1), new ArmedMode()));
            Assert.IsNotNull(rule.Evaluate(Heat(32.1, 2), new ArmedMode()));
        }

        [TestMethod]
        public void HeatWithoutMotion_RaisesNoAlarm()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();

            Assert.IsNull(rule.Evaluate(Heat(38.2, 0), new ArmedMode()));
        }

        [TestMethod]
        public void HeatInDifferentZone_RaisesNoAlarm()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();
            rule.Evaluate(Motion(1, 0, "Back Hall"), new ArmedMode());

            Assert.IsNull(rule.Evaluate(Heat(38.2, 1, "Lobby"), new ArmedMode()));
        }

        [TestMethod]
        public void WhenDisarmed_NoAlarmIsRaised()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();

            Assert.IsNull(rule.Evaluate(Motion(1, 0, "Lobby"), new DisarmedMode()));
            Assert.IsNull(rule.Evaluate(Heat(38.2, 1, "Lobby"), new DisarmedMode()));
        }

        [TestMethod]
        public void SameMovementOverSeveralTicks_RaisesOnlyOneWarning()
        {
            ConfirmedIntrusionRule rule = new ConfirmedIntrusionRule();

            Assert.IsNotNull(rule.Evaluate(Motion(1, 0), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Motion(1, 1), new ArmedMode()));
            Assert.IsNull(rule.Evaluate(Motion(1, 2), new ArmedMode()));

            rule.Evaluate(Motion(0, 3), new ArmedMode()); // movement stops
            Assert.IsNotNull(rule.Evaluate(Motion(1, 4), new ArmedMode())); // new movement warns again
        }

        // ---- AlarmManager tests ----

        private static AlarmManager ArmedManager()
        {
            return new AlarmManager(new IAlarmRule[] { new ConfirmedIntrusionRule() }, new ArmedMode());
        }

        [TestMethod]
        public void Manager_CriticalAlarm_SwitchesBuildingToAlarmMode()
        {
            AlarmManager manager = ArmedManager();
            List<IBuildingMode> modeChanges = new List<IBuildingMode>();
            manager.ModeChanged += modeChanges.Add;

            manager.Evaluate(Motion(1, 0));
            Assert.AreEqual("Armed", manager.Mode.Name);

            manager.Evaluate(Heat(38.2, 1));

            Assert.AreEqual("Alarm", manager.Mode.Name);
            Assert.AreEqual(1, modeChanges.Count);
        }

        [TestMethod]
        public void Manager_RaisesWarningThenCritical_WithIncreasingIds()
        {
            AlarmManager manager = ArmedManager();
            List<AlarmEvent> raised = new List<AlarmEvent>();
            manager.AlarmRaised += raised.Add;

            manager.Evaluate(Motion(1, 0));
            manager.Evaluate(Heat(38.2, 1));

            Assert.AreEqual(2, raised.Count);
            Assert.AreEqual(AlarmSeverity.Warning, raised[0].Severity);
            Assert.AreEqual(AlarmSeverity.Critical, raised[1].Severity);
            Assert.AreEqual(1, raised[0].Id);
            Assert.AreEqual(2, raised[1].Id);
        }

        [TestMethod]
        public void Manager_WhenDisarmed_RaisesNothingAndKeepsMode()
        {
            AlarmManager manager = new AlarmManager(
                new IAlarmRule[] { new ConfirmedIntrusionRule() }, new DisarmedMode());
            int raisedCount = 0;
            manager.AlarmRaised += _ => raisedCount++;

            manager.Evaluate(Motion(1, 0, "Lobby"));
            manager.Evaluate(Heat(38.2, 1, "Lobby"));

            Assert.AreEqual(0, raisedCount);
            Assert.AreEqual("Disarmed", manager.Mode.Name);
        }

        [TestMethod]
        public void Manager_IgnoresMessagesThatAreNotReadings()
        {
            AlarmManager manager = ArmedManager();
            int raisedCount = 0;
            manager.AlarmRaised += _ => raisedCount++;

            manager.Evaluate(new DeviceMessage("door-front", "DoorLock", "Command: Lock", "Accepted"));

            Assert.AreEqual(0, raisedCount);
        }

        [TestMethod]
        public void ZoneState_WorstAlarmWins()
        {
            ZoneState zone = new ZoneState("Back Hall");
            Assert.AreEqual("NORMAL", zone.StatusText);

            zone.Raise(AlarmSeverity.Warning);
            Assert.AreEqual("WARNING", zone.StatusText);

            zone.Raise(AlarmSeverity.Critical);
            Assert.AreEqual("CRITICAL", zone.StatusText);

            zone.Raise(AlarmSeverity.Warning); // a Warning must not lower a Critical
            Assert.AreEqual("CRITICAL", zone.StatusText);
        }
    }
}