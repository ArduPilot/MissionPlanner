using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace MissionPlanner.OpsGCS.Core
{
    public enum LinkKind
    {
        /// <summary>A COM port (radio modem, USB autopilot).</summary>
        Serial,

        /// <summary>Listen on a local UDP port; the vehicle, router or simulator sends to it.</summary>
        UdpListen,

        /// <summary>Send to a remote UDP host:port and take replies (also joins multicast groups).</summary>
        UdpClient,

        /// <summary>Connect to a remote TCP host:port (SITL, a MAVLink router, a network radio).</summary>
        Tcp
    }

    /// <summary>
    /// One link to open, as the web UI asks for it: checked before anything is opened, with a readable
    /// name and a key that spots a link already open on the same port. Pure for testing.
    /// </summary>
    public class LinkSpec
    {
        public LinkKind Kind;
        public string SerialPort;
        public int Baud;
        public string Host;
        public int Port;

        private static readonly Regex HostRx = new Regex(@"^[A-Za-z0-9]([A-Za-z0-9\-\.]{0,251}[A-Za-z0-9])?$|^\[?[0-9A-Fa-f:]+\]?$");
        private static readonly string[] NotSerial = { "AUTO", "TCP", "UDP", "UDPCL", "WS", "PRESET" };

        public static bool TryCreate(string kind, string port, string host, string baud, out LinkSpec spec, out string error)
        {
            spec = null;
            error = null;
            LinkKind k;
            switch ((kind ?? "").Trim().ToLowerInvariant())
            {
                case "serial": k = LinkKind.Serial; break;
                case "udp": k = LinkKind.UdpListen; break;
                case "udpclient": k = LinkKind.UdpClient; break;
                case "tcp": k = LinkKind.Tcp; break;
                default:
                    error = "unknown link type '" + kind + "'";
                    return false;
            }

            var s = new LinkSpec { Kind = k };
            port = (port ?? "").Trim();
            host = (host ?? "").Trim();

            if (k == LinkKind.Serial)
            {
                if (port.Length == 0 || Array.IndexOf(NotSerial, port.ToUpperInvariant()) >= 0)
                {
                    error = "pick a serial port";
                    return false;
                }

                int b;
                if (!int.TryParse((baud ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out b) || b < 1200 || b > 3000000)
                {
                    error = "baud rate must be 1200 to 3000000";
                    return false;
                }

                s.SerialPort = port;
                s.Baud = b;
                spec = s;
                return true;
            }

            int p;
            if (!int.TryParse(port, NumberStyles.Integer, CultureInfo.InvariantCulture, out p) || p < 1 || p > 65535)
            {
                error = "port must be 1 to 65535";
                return false;
            }

            s.Port = p;
            if (k != LinkKind.UdpListen)
            {
                if (host.Length == 0 || !HostRx.IsMatch(host))
                {
                    error = "enter a host name or IP address";
                    return false;
                }

                s.Host = host.Trim('[', ']');
            }

            spec = s;
            return true;
        }

        public string Name
        {
            get
            {
                switch (Kind)
                {
                    case LinkKind.Serial: return SerialPort + " · " + Baud;
                    case LinkKind.UdpListen: return "UDP :" + Port;
                    case LinkKind.UdpClient: return "UDP → " + Host + ":" + Port;
                    default: return "TCP " + Host + ":" + Port;
                }
            }
        }

        /// <summary>Two links with the same key would fight over one port.</summary>
        public string Key
        {
            get { return MakeKey(Kind, SerialPort, Host, Port); }
        }

        public static string MakeKey(LinkKind kind, string serialPort, string host, int port)
        {
            switch (kind)
            {
                case LinkKind.Serial: return "serial:" + (serialPort ?? "").ToUpperInvariant();
                case LinkKind.UdpListen: return "udp:" + port;
                case LinkKind.UdpClient: return "udpc:" + (host ?? "").ToLowerInvariant() + ":" + port;
                default: return "tcp:" + (host ?? "").ToLowerInvariant() + ":" + port;
            }
        }
    }
}
