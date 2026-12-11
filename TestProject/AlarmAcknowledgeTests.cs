namespace TestProject
{
    // US-7: Alarm list and acknowledge
    [TestClass]
    public sealed class AlarmAcknowledgeTests
    {
        private static DateTime At(int hour, int minute) =>
            new DateTime(2026, 12, 11, hour, minute, 0, DateTimeKind.Utc);

        // A rule that hands out the alarms we give it, one per reading.
        private sealed class FakeRule : IAlarmRule
        {
            private readonly Queue<AlarmEvent> alarms;

            public FakeRule(params AlarmEvent[] alarms)
            {
                this.alarms = new Queue<AlarmEvent>(alarms);
            }

            public AlarmEvent? Evaluate(TelemetryMessage message, IBuildingMode mode)
            {
                return alarms.Count > 0 ? alarms.Dequeue() : null;
            }
        }

        private static AlarmEvent Alarm(int hour, int minute, string zone = "Back Hall")
            => new AlarmEvent(At(hour, minute), zone, "MOT-01", AlarmSeverity.Warning, "Motion detected");

        private static void Feed(AlarmManager manager, int readings)
        {
            for (int i = 0; i < readings; i++)
            {
                manager.Evaluate(new TelemetryMessage("X-01", "MotionSensor", new DataSample(i + 1, 1, "Alarm"), "Back Hall"));
            }
        }

        private static AlarmManager ManagerWith(Func<DateTime>? clock, params AlarmEvent[] alarms)
        {
            AlarmManager manager = new AlarmManager(new IAlarmRule[] { new FakeRule(alarms) }, new DisarmedMode(), clock);
            Feed(manager, alarms.Length);
            return manager;
        }

        // ---- Newest first ----

        [TestMethod]
        public void Alarms_AreListedNewestFirst()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13), Alarm(2, 14));

            IReadOnlyList<AlarmEvent> list = manager.GetAlarmsNewestFirst();

            Assert.AreEqual(2, list.Count);
            Assert.AreEqual(At(2, 14), list[0].Time);
            Assert.AreEqual(At(2, 13), list[1].Time);
        }

        [TestMethod]
        public void Alarms_AreSortedByTime_NotByTheOrderTheyArrived()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 14), Alarm(2, 13), Alarm(2, 15));

            IReadOnlyList<AlarmEvent> list = manager.GetAlarmsNewestFirst();

            Assert.AreEqual(At(2, 15), list[0].Time);
            Assert.AreEqual(At(2, 14), list[1].Time);
            Assert.AreEqual(At(2, 13), list[2].Time);
        }

        [TestMethod]
        public void NoAlarms_GivesAnEmptyList()
        {
            AlarmManager manager = ManagerWith(null);

            Assert.AreEqual(0, manager.GetAlarmsNewestFirst().Count);
        }

        // ---- Acknowledge ----

        [TestMethod]
        public void Acknowledge_StoresUserAndTime()
        {
            DateTime ackTime = At(2, 20);
            AlarmManager manager = ManagerWith(() => ackTime, Alarm(2, 13));
            AlarmEvent alarm = manager.GetAlarmsNewestFirst()[0];
            Assert.IsFalse(alarm.IsAcknowledged);
            Assert.AreEqual("Active", alarm.StatusText);

            bool result = manager.Acknowledge(alarm.Id, "operator1");

            Assert.IsTrue(result);
            Assert.IsTrue(alarm.IsAcknowledged);
            Assert.AreEqual("operator1", alarm.AcknowledgedBy);
            Assert.AreEqual(ackTime, alarm.AcknowledgedAt);
            StringAssert.Contains(alarm.StatusText, "operator1");
            StringAssert.Contains(alarm.StatusText, "02:20:00");
        }

        [TestMethod]
        public void Acknowledge_RaisesAlarmAcknowledgedOnce()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13));
            AlarmEvent alarm = manager.GetAlarmsNewestFirst()[0];
            List<AlarmEvent> events = new List<AlarmEvent>();
            manager.AlarmAcknowledged += events.Add;

            manager.Acknowledge(alarm.Id, "operator1");
            manager.Acknowledge(alarm.Id, "operator2");

            Assert.AreEqual(1, events.Count);
            Assert.AreSame(alarm, events[0]);
        }

        [TestMethod]
        public void Acknowledge_AlreadyAcknowledged_KeepsFirstUser()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13));
            AlarmEvent alarm = manager.GetAlarmsNewestFirst()[0];

            Assert.IsTrue(manager.Acknowledge(alarm.Id, "operator1"));
            Assert.IsFalse(manager.Acknowledge(alarm.Id, "supervisor1"));

            Assert.AreEqual("operator1", alarm.AcknowledgedBy);
        }

        [TestMethod]
        public void Acknowledge_UnknownAlarm_ReturnsFalse()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13));

            Assert.IsFalse(manager.Acknowledge(999, "operator1"));
        }

        [TestMethod]
        public void Acknowledge_BlankUser_IsRejected()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13));
            AlarmEvent alarm = manager.GetAlarmsNewestFirst()[0];

            Assert.IsFalse(manager.Acknowledge(alarm.Id, "  "));
            Assert.IsFalse(alarm.IsAcknowledged);
        }

        [TestMethod]
        public void Acknowledge_OnlyAffectsThatAlarm()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13), Alarm(2, 14));
            IReadOnlyList<AlarmEvent> list = manager.GetAlarmsNewestFirst();

            manager.Acknowledge(list[1].Id, "operator1"); // the 02:13 alarm

            Assert.IsFalse(list[0].IsAcknowledged);
            Assert.IsTrue(list[1].IsAcknowledged);
        }

        [TestMethod]
        public void Acknowledge_TellsTheAlarmPanelThatTheAlarmChanged()
        {
            AlarmManager manager = ManagerWith(null, Alarm(2, 13));
            AlarmEvent alarm = manager.GetAlarmsNewestFirst()[0];
            List<string?> changed = new List<string?>();
            alarm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            manager.Acknowledge(alarm.Id, "operator1");

            CollectionAssert.Contains(changed, "IsAcknowledged");
            CollectionAssert.Contains(changed, "StatusText");
        }

        [TestMethod]
        public void SeverityText_MatchesSeverity()
        {
            AlarmEvent warning = new AlarmEvent(At(2, 13), "Lobby", "D", AlarmSeverity.Warning, "w");
            AlarmEvent critical = new AlarmEvent(At(2, 13), "Lobby", "D", AlarmSeverity.Critical, "c");

            Assert.AreEqual("WARNING", warning.SeverityText);
            Assert.AreEqual("CRITICAL", critical.SeverityText);
        }
    }
}