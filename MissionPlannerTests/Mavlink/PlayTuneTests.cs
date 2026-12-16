using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner;
using MissionPlanner.Comms;
using MissionPlanner.Utilities;

namespace MissionPlannerTests.Mavlink
{
    [TestClass]
    public class PlayTuneTests
    {
        private const byte AllComponents = (byte)MAVLink.MAV_COMPONENT.MAV_COMP_ID_ALL;
        private const byte OurComponent = (byte)MAVLink.MAV_COMPONENT.MAV_COMP_ID_MISSIONPLANNER;

        private class RecordingTunePlayer : ITunePlayer
        {
            public readonly List<string> Played = new List<string>();
            public Func<bool> CanBeStopped;
            public bool Enabled { get; set; } = true;
            public void Play(object link, uint sysid, byte compid, string tune, Func<bool> canBeStopped)
            {
                Played.Add(sysid + "/" + compid + " " + tune);
                CanBeStopped = canBeStopped;
            }
        }

        private static byte[] Field(string text, int size)
        {
            var field = new byte[size];
            Encoding.ASCII.GetBytes(text).CopyTo(field, 0);
            return field;
        }

        // What is played after a vehicle (1/1) sends this tune
        private static string Receive(string tune, uint targetSystem, byte targetComponent)
        {
            var saved = MAVLinkInterface.TunePlayer;
            var player = new RecordingTunePlayer();
            MAVLinkInterface.TunePlayer = player;
            try
            {
                using (var link = new MAVLinkInterface())
                {
                    var wire = new CommsInjection();
                    link.BaseStream = wire;
                    var message = new MAVLink.mavlink_play_tune_t
                    {
                        tune = Field(tune.Substring(0, Math.Min(30, tune.Length)), 30),
                        tune2 = Field(tune.Substring(Math.Min(30, tune.Length)), 200)
                    };
                    wire.AppendBuffer(new MAVLink.MavlinkParse().GenerateMAVLinkPacket20(MAVLink.MAVLINK_MSG_ID.PLAY_TUNE,
                        message, false, 1, 1, -1, targetSystem, targetComponent));
                    link.readPacketAsync().GetAwaiter().GetResult();
                }

                return player.Played.SingleOrDefault();
            }
            finally
            {
                MAVLinkInterface.TunePlayer = saved;
            }
        }

        private static MAVLinkInterface OpenLink()
        {
            return new MAVLinkInterface { BaseStream = new CommsInjection() };
        }

        // A vehicle (1/1) sends a tune to this ground station
        private static void Send(MAVLinkInterface link, string tune)
        {
            ((CommsInjection)link.BaseStream).AppendBuffer(new MAVLink.MavlinkParse().GenerateMAVLinkPacket20(
                MAVLink.MAVLINK_MSG_ID.PLAY_TUNE,
                new MAVLink.mavlink_play_tune_t { tune = Field(tune, 30), tune2 = Field("", 200) },
                false, 1, 1, -1, MAVLinkInterface.gcssysid, AllComponents));
        }

        // A vehicle (1/1) sends a heartbeat
        private static void SendHeartbeat(MAVLinkInterface link)
        {
            ((CommsInjection)link.BaseStream).AppendBuffer(new MAVLink.MavlinkParse().GenerateMAVLinkPacket20(
                MAVLink.MAVLINK_MSG_ID.HEARTBEAT,
                new MAVLink.mavlink_heartbeat_t { type = 2, autopilot = 3, mavlink_version = 3 },
                false, 1, 1));
        }

        // Whether a vehicle could still stop its alarm after something happens to its link
        private static bool CanStopAlarmAfter(Action<MAVLinkInterface> action)
        {
            return CanStopAfter("MBA", action);
        }

        // Whether a vehicle could still stop its tune after something happens to its link
        private static bool CanStopAfter(string tune, Action<MAVLinkInterface> action)
        {
            var saved = MAVLinkInterface.TunePlayer;
            uint savedSysid = MAVLinkInterface.gcssysid;
            var savedTimeout = MAVLinkInterface.TuneRepeatTimeout;
            var player = new RecordingTunePlayer();
            MAVLinkInterface.TunePlayer = player;
            try
            {
                using (var link = OpenLink())
                {
                    Send(link, tune);
                    link.readPacketAsync().GetAwaiter().GetResult();
                    action(link);
                    return player.CanBeStopped();
                }
            }
            finally
            {
                MAVLinkInterface.TunePlayer = saved;
                MAVLinkInterface.gcssysid = savedSysid;
                MAVLinkInterface.TuneRepeatTimeout = savedTimeout;
            }
        }

        [TestMethod]
        public void TunesEndWhenTheVehicleCannotStopThem()
        {
            Assert.IsTrue(CanStopAlarmAfter(link => { }));
            Assert.IsFalse(CanStopAlarmAfter(link => link.Close()), "disconnecting");
            Assert.IsFalse(CanStopAlarmAfter(link => link.BaseStream.Close()), "closing the port directly");
            Assert.IsFalse(CanStopAlarmAfter(link => link.BaseStream = new CommsInjection()), "changing port");
            Assert.IsFalse(CanStopAlarmAfter(link => link.logreadmode = true), "opening a log");
            Assert.IsFalse(CanStopAlarmAfter(link => MAVLinkInterface.gcssysid = 254), "changing our system ID");
        }

        [TestMethod]
        public void AlarmsEndUnlessSentAgain()
        {
            // the vehicle is still heard, but the stop was lost
            Assert.IsFalse(CanStopAlarmAfter(link =>
            {
                MAVLinkInterface.TuneRepeatTimeout = TimeSpan.FromMilliseconds(100);
                System.Threading.Thread.Sleep(200);
                SendHeartbeat(link);
                link.readPacketAsync().GetAwaiter().GetResult();
            }), "the alarm not being sent again");
            Assert.IsTrue(CanStopAlarmAfter(link =>
            {
                MAVLinkInterface.TuneRepeatTimeout = TimeSpan.FromMilliseconds(100);
                System.Threading.Thread.Sleep(200);
                Send(link, "MBA");
                link.readPacketAsync().GetAwaiter().GetResult();
            }), "the alarm being sent again");
            Assert.IsTrue(CanStopAfter("A", link => MAVLinkInterface.TuneRepeatTimeout = TimeSpan.Zero),
                "a tune which doesn't repeat");
        }

        [TestMethod]
        public void TunesStayInOrderWithSeveralReaders()
        {
            var saved = MAVLinkInterface.TunePlayer;
            var player = new RecordingTunePlayer();
            MAVLinkInterface.TunePlayer = player;
            try
            {
                using (var link = OpenLink())
                {
                    // another reader takes the stop while the alarm's message is still being handled
                    bool first = true;
                    link.OnPacketReceived += (sender, message) =>
                    {
                        if (!first)
                            return;
                        first = false;
                        Send(link, "");
                        link.readPacketAsync().GetAwaiter().GetResult();
                    };
                    Send(link, "MBA");
                    link.readPacketAsync().GetAwaiter().GetResult();
                }

                CollectionAssert.AreEqual(new[] { "1/1 MBA", "1/1 " }, player.Played);
            }
            finally
            {
                MAVLinkInterface.TunePlayer = saved;
            }
        }

        [TestMethod]
        public void TunesOfEveryLengthAreJoined()
        {
            string longest = string.Concat(Enumerable.Repeat("CDEFGAB", 33)).Substring(0, 230);
            foreach (int length in new[] { 0, 1, 29, 30, 31, 230 })
            {
                string tune = longest.Substring(0, length);
                Assert.AreEqual("1/1 " + tune, Receive(tune, 255, AllComponents));
            }
        }

        [TestMethod]
        public void OnlyTunesForThisGroundStationArePlayed()
        {
            Assert.AreEqual("1/1 A", Receive("A", 255, OurComponent));
            Assert.IsNull(Receive("A", 0, AllComponents), "A broadcast is for vehicles to play");
            Assert.IsNull(Receive("A", 254, AllComponents));
            Assert.IsNull(Receive("A", 255, 1));
            Assert.IsNull(Receive("A", 100000, AllComponents));
        }

        [TestMethod]
        public void TunesForA32BitSystemIdArePlayed()
        {
            uint saved = MAVLinkInterface.gcssysid;
            MAVLinkInterface.gcssysid = 100000;
            try
            {
                Assert.AreEqual("1/1 A", Receive("A", 100000, AllComponents));
                Assert.IsNull(Receive("A", 255, AllComponents));
            }
            finally
            {
                MAVLinkInterface.gcssysid = saved;
            }
        }
    }
}
