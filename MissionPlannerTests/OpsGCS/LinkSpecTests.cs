using MissionPlanner.OpsGCS.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MissionPlannerTests.OpsGCS
{
    [TestClass]
    public class LinkSpecTests
    {
        private static LinkSpec Ok(string kind, string port, string host = null, string baud = null)
        {
            LinkSpec s;
            string err;
            Assert.IsTrue(LinkSpec.TryCreate(kind, port, host, baud, out s, out err), err);
            return s;
        }

        private static string Bad(string kind, string port, string host = null, string baud = null)
        {
            LinkSpec s;
            string err;
            Assert.IsFalse(LinkSpec.TryCreate(kind, port, host, baud, out s, out err));
            Assert.IsNull(s);
            return err;
        }

        [TestMethod]
        public void BuildsEachKindWithNameAndKey()
        {
            var u = Ok("udp", "14551");
            Assert.AreEqual(LinkKind.UdpListen, u.Kind);
            Assert.AreEqual("UDP :14551", u.Name);
            Assert.AreEqual("udp:14551", u.Key);

            var t = Ok("tcp", "5760", " 127.0.0.1 ");
            Assert.AreEqual("TCP 127.0.0.1:5760", t.Name);
            Assert.AreEqual("tcp:127.0.0.1:5760", t.Key);

            var c = Ok("udpclient", "14550", "Sitl-Host.local");
            Assert.AreEqual("udpc:sitl-host.local:14550", c.Key);

            var s = Ok("serial", "com6", null, "57600");
            Assert.AreEqual("com6 · 57600", s.Name);
            Assert.AreEqual("serial:COM6", s.Key);
            Assert.AreEqual(Ok("serial", "COM6", null, "115200").Key, s.Key); // same port, other baud: same key
        }

        [TestMethod]
        public void RejectsWhatCannotBeOpened()
        {
            Bad("carrier-pigeon", "1");
            Bad("udp", "0");
            Bad("udp", "70000");
            Bad("udp", "abc");
            Bad("tcp", "5760", "");
            Bad("tcp", "5760", "bad host name");
            Bad("udpclient", "14550", "http://x");
            Bad("serial", "", null, "57600");
            Bad("serial", "UDP", null, "57600");   // Mission Planner's pseudo-ports are not serial ports
            Bad("serial", "COM3", null, "fast");
            Bad("serial", "COM3", null, "300");
        }

        [TestMethod]
        public void AcceptsIpv6Literals()
        {
            var t = Ok("tcp", "5760", "[::1]");
            Assert.AreEqual("::1", t.Host);
        }
    }
}
