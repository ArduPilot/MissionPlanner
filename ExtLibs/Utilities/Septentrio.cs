using log4net;
using MissionPlanner.Comms;
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// Class to interact with Septentrio receivers.
    /// </summary>
    public class Septentrio
    {
        /// <summary>
        /// An exception representing a missing acknowledgement.
        /// </summary>
        public class FailedAckException : Exception { }

        /// <summary>
        /// Default fallback ports we expect the receiver to be connected to.
        /// </summary>
        public const string DefaultPorts = "USB1+USB2+COM1+COM2";

        /// <summary>
        /// Selection of messages from what MSM level to output.
        /// </summary>
        public enum RTCMLevel
        {
            /// <summary>
            /// MSM3 messages.
            /// </summary>
            Lite = 3,

            /// <summary>
            /// MSM4 messages.
            /// </summary>
            Basic = 4,

            /// <summary>
            /// MSM7 messages.
            /// </summary>
            Full = 7,
        }

        /// <summary>
        /// Flags to choose what constellations to output RTCM messages for.
        /// </summary>
        [Flags]
        public enum RTCMSignals
        {
            /// <summary>
            /// Output RTCM messages for no constellation.
            /// </summary>
            None =    0b_0000_0000,

            /// <summary>
            /// Output RTCM messages for the GPS constellation.
            /// </summary>
            Gps =     0b_0000_0001,

            /// <summary>
            /// Output RTCM messages for the GLONASS constellation.
            /// </summary>
            Glonass = 0b_0000_0010,

            /// <summary>
            /// Output RTCM messages for the BeiDou constellation.
            /// </summary>
            Beidou =  0b_0000_0100,

            /// <summary>
            /// Output RTCM messages for the Galileo constellation.
            /// </summary>
            Galileo = 0b_0000_1000,
        }

        /// <summary>
        /// Configure the receiver connected on `receiverPort` as a base station.
        /// RTCMv3 is output on the detected port (plain RTCMv3), and appended on the other default ports so their existing streams are kept.
        /// </summary>
        /// <returns>All the ports that now output RTCMv3 (the detected port plus the other default ports, or the default port string if auto-detection falls back).</returns>
        /// <exception cref="FailedAckException" />
        /// <exception cref="IOException" />
        public static async Task<string> ConfigureBaseReceiver(ICommsSerial receiverPort)
        {
            await receiverPort.BaseStream.FlushAsync();

            receiverPort.BaudRate = 115200;
            receiverPort.ReadTimeout = 200;
            receiverPort.WriteTimeout = 200;

            string targetPorts = await ConfigureBaudAndDetectPort(receiverPort);

            bool fallback = string.Equals(targetPorts, DefaultPorts, StringComparison.OrdinalIgnoreCase);

            log.Info(fallback
                ? "Septentrio port not detected, falling back to the default ports"
                : $"Detected Septentrio port: {targetPorts}");

            await SendAck(receiverPort, "setPVTMode,Static,All,Auto\n");

            // On fallback the connected port is unknown, so RTCMv3 is appended on every default port
            string appendPorts = DefaultPorts;

            if (!fallback)
            {
                // Plain RTCMv3 on the detected port, so leftover SBF/NMEA streams stop using the link
                await SendAck(receiverPort, $"setDataInOut,{targetPorts},Auto,RTCMv3\n");
                // The other default ports keep their streams and gain RTCMv3, e.g. a telemetry radio on COM2
                string detected = targetPorts;
                appendPorts = string.Join("+", Array.FindAll(DefaultPorts.Split('+'), port => !port.Equals(detected, StringComparison.OrdinalIgnoreCase)));
                targetPorts = !string.IsNullOrEmpty(appendPorts) ? detected + "+" + appendPorts : detected;
            }

            if (!string.IsNullOrEmpty(appendPorts))
            {
                await SendAck(receiverPort, $"setDataInOut,{appendPorts},Auto,+RTCMv3\n");
            }
            log.Info($"Septentrio RTCMv3 output enabled on: {targetPorts}");

            // Every port that now outputs RTCMv3, so SetEnabledRTCM configures the same set
            return targetPorts;
        }

        /// <summary>
        /// Set the fixed base position for the receiver.
        /// </summary>
        /// <exception cref="FailedAckException" />
        public static async Task SetBasePosition(ICommsSerial receiverPort, float latitude, float longitude, float altitude)
        {
            await receiverPort.BaseStream.FlushAsync();

            await SendAck(receiverPort, "setStaticPosGeodetic,Geodetic1," + latitude.ToString("0.000000000", System.Globalization.CultureInfo.InvariantCulture) + "," + longitude.ToString("0.000000000", System.Globalization.CultureInfo.InvariantCulture) + "," + altitude.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + ",WGS84" + "\n");
            await SendAck(receiverPort, "setPVTMode,Static,,Geodetic1\n");
        }

        /// <summary>
        /// Set the base position for the receiver to be automatically calculated.
        /// </summary>
        /// <exception cref="FailedAckException" />
        public static async Task SetAutoBasePosition(ICommsSerial receiverPort)
        {
            await receiverPort.BaseStream.FlushAsync();

            await SendAck(receiverPort, "setPVTMode,Static,,auto\n");
        }

        /// <summary>
        /// Configure the baud rate of the serial port and detect the active port on the receiver side. In case the receiver is connected over serial, this automatically sets the correct baud rate.
        /// </summary>
        /// <returns>The detected active port name or the default port string if auto-detection falls back.</returns>
        /// <exception cref="FailedAckException" />
        /// <exception cref="IOException" />
        private static async Task<string> ConfigureBaudAndDetectPort(ICommsSerial receiverPort)
        {
            bool receiverAcknowledged = false;
            string detectedPort = null;

            // All the baud rates we expect the receiver could be running at
            var bauds = new[] { receiverPort.BaudRate, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800 };

            foreach (var baud in bauds)
            {
                receiverPort.BaudRate = baud;

                // Try to set the port settings on a best effort basis
                try
                {
                    // Detect active port directly on established connection
                    string detectedPortCandidate = await DetectPort(receiverPort);

                    if (string.IsNullOrWhiteSpace(detectedPortCandidate))
                    {
                        // Prompt not recognised at this baud, then target all default ports (legacy behaviour)
                        await SendAck(receiverPort, $"setCOMSettings,COM1+COM2,baud{DefaultBaudrate},bits8,No,bit1,none\n");
                        detectedPort = DefaultPorts;
                    }
                    else
                    {
                        // Only serial ports need their baud rate configured
                        if (detectedPortCandidate.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
                        {
                            await SendAck(receiverPort, $"setCOMSettings,{detectedPortCandidate},baud{DefaultBaudrate},bits8,No,bit1,none\n");
                        }
                        detectedPort = detectedPortCandidate;
                    }
                    receiverAcknowledged = true;
                    break;
                } catch { }
            }

            if (!receiverAcknowledged)
            {
                throw new FailedAckException();
            }

            receiverPort.BaudRate = DefaultBaudrate;
            return detectedPort;
        }

        /// <summary>
        /// Set the level of generated RTCM messages.
        /// </summary>
        /// <exception cref="FailedAckException" />
        public static Task SetEnabledRTCM(ICommsSerial receiverPort, RTCMLevel level, RTCMSignals signals, string targetPorts = null)
        {
            string ports = string.IsNullOrWhiteSpace(targetPorts) ? DefaultPorts : targetPorts;

            int messageLevel;
            string messages = "RTCM1006+RTCM1033+RTCM1230";
            
            switch (level)
            {
                case RTCMLevel.Lite:
                    messageLevel = 3;
                    break;
                case RTCMLevel.Basic:
                    messageLevel = 4;
                    break;
                case RTCMLevel.Full:
                default:
                    messageLevel = 7;
                    break;
            }

            if ((signals & RTCMSignals.Gps) == RTCMSignals.Gps)
                messages += "+RTCM107" + messageLevel;
            if ((signals & RTCMSignals.Glonass) == RTCMSignals.Glonass)
                messages += "+RTCM108" + messageLevel;
            if ((signals & RTCMSignals.Galileo) == RTCMSignals.Galileo)
                messages += "+RTCM109" + messageLevel;
            if ((signals & RTCMSignals.Beidou) == RTCMSignals.Beidou)
                messages += "+RTCM112" + messageLevel;

            return SendAck(receiverPort, $"setRTCMv3Output,{ports},{messages}\n");
        }

        /// <summary>
        /// Detect the active port on the receiver side. 
        /// </summary>
        /// <returns>The detected active port name or null if auto-detection falls back.</returns>
        /// <exception cref="IOException" />
        public static async Task<string> DetectPort(ICommsSerial receiverPort)
        {
            // Clear any stale unread incoming bytes
            if (receiverPort.BytesToRead > 0)
            {
                receiverPort.DiscardInBuffer();
            }

            await receiverPort.BaseStream.FlushAsync();

            // Send ping command (gecm / getEchoMessage)
            byte[] pingBytes = Encoding.ASCII.GetBytes("gecm\n");
            await receiverPort.BaseStream.WriteAsync(pingBytes, 0, pingBytes.Length);

            Stopwatch sw = Stopwatch.StartNew();
            StringBuilder buffer = new StringBuilder();
            // 256 bytes should be enough to read the prompt and the active port name
            byte[] readBuf = new byte[256];

            while (sw.ElapsedMilliseconds < AckTimeout)
            {
                if (receiverPort.BytesToRead > 0)
                {
                    int bytesRead = await receiverPort.BaseStream.ReadAsync(readBuf, 0, readBuf.Length);
                    if (bytesRead > 0)
                    {
                        buffer.Append(Encoding.ASCII.GetString(readBuf, 0, bytesRead));
                        // Keep only the last 32 chars, the prompt is short and always at the end of the received data
                        // Trimming at 64 (twice the kept size) avoids cutting on every read
                        if (buffer.Length > 64)
                        {
                            buffer.Remove(0, buffer.Length - 32);
                        }

                        // Match a connection descriptor (e.g., COM1, USB1, IP10, IPS1, or BT01) on a new line, followed by '>'
                        var match = Regex.Match(buffer.ToString(), @"[\r\n]\s*\b([A-Z]{2,4}\d{1,2})>", RegexOptions.IgnoreCase);
                        if (match.Success)
                        {
                            return match.Groups[1].Value;
                        }
                    }
                }
                // Prevent busy-waiting and wait for serial data 
                await Task.Delay(20);
            }

            return null;
        }

        /// <summary>
        /// Set the interval of generated RTCM messages.
        /// </summary>
        /// <exception cref="FailedAckException" />
        public static Task SetRTCMInterval(ICommsSerial receiverPort, float interval)
        {
            return SendAck(receiverPort, "setRTCMv3Interval,MSM3+MSM4+MSM7+RTCM1005|6+RTCM1033+RTCM1230," + interval.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "\n");
        }

        /// <summary>
        /// Send a command to the receiver on `receiverPort` and confirm its acknowledgement.
        /// </summary>
        /// <exception cref="FailedAckException" />
        private static async Task SendAck(ICommsSerial receiverPort, String command)
        {
            Stopwatch sw = new Stopwatch();
            string line;
            StreamReader reader = new StreamReader(receiverPort.BaseStream, System.Text.Encoding.ASCII);

            await receiverPort.BaseStream.FlushAsync();
            await receiverPort.BaseStream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(command), 0, command.Length);

            // From https://stackoverflow.com/questions/45756279/how-to-set-a-timeout-for-a-streamreader-operation-that-reads-a-file
            sw.Start();
            while (((line = await reader.ReadLineAsync()) != null))
            {
                if (line.Contains(command.Remove(command.Length - 1)))
                {
                    return;
                }

                // If the receiver never properly acknowledges the command, we need to manually time out
                if (sw.ElapsedMilliseconds > AckTimeout)
                {
                    log.Error("Waiting for command acknowledgement timed out");
                    break;
                }
            }

            throw new FailedAckException();
        }

        private static readonly ILog log = LogManager.GetLogger(typeof(Septentrio));

        /// <summary>
        /// The maximum time to wait for the receiver to acknowledge a message.
        /// If the receiver didn't acknowledge a message in this time, we assume it wasn't received correctly.
        /// </summary>
        private const int AckTimeout = 1000;

        /// <summary>
        /// The default baud rate for Septentrio receivers.
        /// </summary>
        public const int DefaultBaudrate = 115200;
    }
}
