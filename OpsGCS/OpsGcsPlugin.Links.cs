using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MissionPlanner.Comms;
using MissionPlanner.Controls;
using MissionPlanner.OpsGCS.Core;
using MissionPlanner.OpsGCS.UI;
using MissionPlanner.Utilities;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS
{
    /// <summary>
    /// Several MAVLink links at once from the web UI. Mission Planner already reads every link in
    /// MainV2.Comports and drops one whose stream closes; this adds opening links without its pop-up
    /// prompts, closing them, and per-link status for the page.
    /// </summary>
    public partial class OpsGcsPlugin
    {
        // Mission Planner's UDP and TCP streams ask for the port in a pop-up and reuse the last saved value;
        // links from the web UI carry their own settings, so both are answered here.
        private sealed class QuietUdpSerial : UdpSerial
        {
            protected override inputboxreturn OnInputBoxShow(string title, string prompttext, ref string text)
            {
                return inputboxreturn.OK;
            }

            protected override string OnSettings(string name, string value, bool set = false)
            {
                return value;
            }
        }

        private sealed class QuietTcpSerial : TcpSerial
        {
            protected override inputboxreturn OnInputBoxShow(string title, string prompttext, ref string text)
            {
                return inputboxreturn.OK;
            }

            protected override string OnSettings(string name, string value, bool set = false)
            {
                return value;
            }
        }

        private sealed class QuietUdpClient : UdpSerialConnect
        {
            protected override string OnSettings(string name, string value, bool set = false)
            {
                return value;
            }
        }

        private class LinkTag
        {
            public string Id;
        }

        private class PendingLink
        {
            public string Id;
            public LinkSpec Spec;
            public volatile string Status;
            public volatile bool Cancel;
            public volatile ICommsSerial Stream;
        }

        private const int UdpWaitSec = 30;

        private static readonly ConditionalWeakTable<MAVLinkInterface, LinkTag> LinkTags = new ConditionalWeakTable<MAVLinkInterface, LinkTag>();
        private static int _linkSeq;
        private readonly List<PendingLink> _pendingLinks = new List<PendingLink>();

        private static string LinkId(MAVLinkInterface p)
        {
            return LinkTags.GetValue(p, _ => new LinkTag { Id = "L" + Interlocked.Increment(ref _linkSeq) }).Id;
        }

        private bool HandleLinkMessage(string type, JObject m)
        {
            switch (type)
            {
                case "linkAdd":
                    LinkAdd(m);
                    return true;
                case "linkClose":
                    LinkClose((string)m["id"]);
                    return true;
                case "linkCancel":
                    LinkCancel((string)m["id"]);
                    return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ naming

        internal static string LinkName(MAVLinkInterface p)
        {
            var s = p != null ? p.BaseStream : null;
            if (s == null)
                return "--";
            try
            {
                if (s is UdpSerialConnect)
                {
                    var c = (UdpSerialConnect)s;
                    return c.hostEndPoint != null ? "UDP → " + c.hostEndPoint : "UDP → :" + c.Port;
                }

                if (s is UdpSerial)
                    return "UDP :" + ((UdpSerial)s).Port;
                if (s is TcpSerial)
                {
                    var t = (TcpSerial)s;
                    return "TCP " + (string.IsNullOrEmpty(t.Host) ? "" : t.Host) + ":" + t.Port;
                }

                if (s is SerialPort)
                    return s.PortName + " · " + s.BaudRate;
                return s.PortName ?? s.GetType().Name;
            }
            catch
            {
                return s.GetType().Name;
            }
        }

        private static string LinkKindOf(ICommsSerial s)
        {
            if (s is UdpSerialConnect) return "udpclient";
            if (s is UdpSerial) return "udp";
            if (s is TcpSerial) return "tcp";
            if (s is SerialPort) return "serial";
            return "other";
        }

        private static string LinkKey(ICommsSerial s)
        {
            try
            {
                int port;
                if (s is UdpSerialConnect)
                {
                    var c = (UdpSerialConnect)s;
                    int.TryParse(c.Port, out port);
                    return LinkSpec.MakeKey(Core.LinkKind.UdpClient, null, c.hostEndPoint != null ? c.hostEndPoint.Address.ToString() : "", port);
                }

                if (s is UdpSerial)
                {
                    int.TryParse(((UdpSerial)s).Port, out port);
                    return LinkSpec.MakeKey(Core.LinkKind.UdpListen, null, null, port);
                }

                if (s is TcpSerial)
                {
                    var t = (TcpSerial)s;
                    int.TryParse(t.Port, out port);
                    return LinkSpec.MakeKey(Core.LinkKind.Tcp, null, t.Host, port);
                }

                if (s is SerialPort)
                    return LinkSpec.MakeKey(Core.LinkKind.Serial, s.PortName, null, 0);
            }
            catch
            {
                // stream being torn down
            }

            return null;
        }

        private static bool IsOpen(MAVLinkInterface p)
        {
            try
            {
                return p != null && p.BaseStream != null && p.BaseStream.IsOpen;
            }
            catch
            {
                return false;
            }
        }

        // ------------------------------------------------------------------ state for the page

        private JArray LinksJson(List<FleetRow> rows)
        {
            var arr = new JArray();
            var active = MainV2.comPort;
            foreach (var p in OpenPorts())
            {
                if (!IsOpen(p))
                    continue;
                DateTime last = DateTime.MinValue;
                try
                {
                    foreach (var mav in p.MAVlist.ToArray())
                        if (mav != null && mav.lastvalidpacket > last)
                            last = mav.lastvalidpacket;
                }
                catch
                {
                    // list changing
                }

                arr.Add(new JObject
                {
                    ["id"] = LinkId(p),
                    ["name"] = LinkName(p),
                    ["kind"] = LinkKindOf(p.BaseStream),
                    ["active"] = p == active,
                    ["vehicles"] = new JArray(rows.Where(r => r.Port == p).Select(r => r.Name)),
                    ["lastRx"] = last == DateTime.MinValue ? (JToken)null : Math.Round((DateTime.UtcNow - last).TotalSeconds, 1)
                });
            }

            lock (_pendingLinks)
            {
                foreach (var pl in _pendingLinks)
                    arr.Add(new JObject
                    {
                        ["id"] = pl.Id,
                        ["name"] = pl.Spec.Name,
                        ["kind"] = pl.Spec.Kind.ToString().ToLowerInvariant(),
                        ["connecting"] = true,
                        ["status"] = pl.Status
                    });
            }

            return arr;
        }

        private void LinkResult(bool ok, string text)
        {
            MainV2.instance.BeginInvokeIfRequired(() =>
            {
                _alerts.Add("GCS", ok ? HealthLevel.Ok : HealthLevel.Caution, text);
                if (_web != null)
                    _web.Post(new JObject { ["type"] = "linkResult", ["ok"] = ok, ["text"] = text });
            });
        }

        // ------------------------------------------------------------------ add

        private void LinkAdd(JObject m)
        {
            LinkSpec spec;
            string err;
            if (!LinkSpec.TryCreate((string)m["kind"], (string)m["port"], (string)m["host"], (string)m["baud"], out spec, out err))
            {
                LinkResult(false, "Link not added: " + err);
                return;
            }

            var key = spec.Key;
            if (OpenPorts().Any(p => IsOpen(p) && LinkKey(p.BaseStream) == key))
            {
                LinkResult(false, spec.Name + " is already open");
                return;
            }

            var pl = new PendingLink { Id = "P" + Interlocked.Increment(ref _linkSeq), Spec = spec, Status = "Opening" };
            lock (_pendingLinks)
            {
                if (_pendingLinks.Any(x => x.Spec.Key == key))
                {
                    LinkResult(false, spec.Name + " is already being opened");
                    return;
                }

                _pendingLinks.Add(pl);
            }

            Task.Run(() => OpenLink(pl));
        }

        private void OpenLink(PendingLink pl)
        {
            var spec = pl.Spec;
            var inv = CultureInfo.InvariantCulture;
            MAVLinkInterface mav = null;
            ICommsSerial stream = null;
            try
            {
                switch (spec.Kind)
                {
                    case Core.LinkKind.Serial:
                        stream = new SerialPort { PortName = spec.SerialPort, BaudRate = spec.Baud };
                        pl.Stream = stream;
                        stream.Open();
                        break;

                    case Core.LinkKind.UdpListen:
                        var u = new QuietUdpSerial { Port = spec.Port.ToString(inv) };
                        stream = u;
                        pl.Stream = u;
                        pl.Status = "Waiting for data on UDP " + spec.Port;
                        // UdpSerial.Open blocks until the first datagram; give up after a while
                        using (new Timer(_ => u.CancelConnect = true, null, UdpWaitSec * 1000, Timeout.Infinite))
                            u.Open();
                        if (!u.IsOpen)
                            throw new Exception(pl.Cancel ? "cancelled" : "no data on UDP " + spec.Port + " within " + UdpWaitSec + " s");
                        break;

                    case Core.LinkKind.UdpClient:
                        var c = new QuietUdpClient();
                        stream = c;
                        pl.Stream = c;
                        c.Open(spec.Host, spec.Port.ToString(inv));
                        break;

                    default:
                        var t = new QuietTcpSerial { Host = spec.Host, Port = spec.Port.ToString(inv) };
                        stream = t;
                        pl.Stream = t;
                        pl.Status = "Connecting to " + spec.Host + ":" + spec.Port;
                        t.Open();
                        break;
                }

                if (pl.Cancel)
                    throw new Exception("cancelled");

                mav = new MAVLinkInterface { BaseStream = stream };
                OpenLinkLogs(mav, spec);
                pl.Status = "Waiting for heartbeat";
                // no UI: Mission Planner's own heartbeat wait, which closes the stream if none come
                mav.Open(false, true, false);
                if (!IsOpen(mav))
                    throw new Exception(pl.Cancel ? "cancelled" : "no MAVLink heartbeat (check baud rate, port and SYSID)");

                LinkId(mav);
                var added = mav;
                MainV2.instance.Invoke((Action)(() =>
                {
                    // the reader thread picks it up from here; add on the UI thread like Connection Options does
                    MainV2.Comports.Add(added);
                    try
                    {
                        MainV2._connectionControl.UpdateSysIDS();
                    }
                    catch
                    {
                        // cosmetic
                    }
                }));

                var heard = string.Join(", ", added.MAVlist.ToArray().Where(v => v != null && VehicleTypes.Contains(v.aptype))
                    .Select(v => ShortType(v.aptype) + "-" + v.sysid));
                LinkResult(true, "Link " + spec.Name + " open" + (heard.Length > 0 ? ": " + heard : ""));

                // parameters in the background; slow links take a while and nothing waits on them
                Task.Run(() =>
                {
                    try
                    {
                        added.getParamList();
                    }
                    catch (Exception ex)
                    {
                        log.Info("OpsGCS link " + spec.Name + " params: " + ex.Message);
                    }
                });
            }
            catch (Exception ex)
            {
                var why = (ex.InnerException ?? ex).Message;
                log.Info("OpsGCS link " + spec.Name + ": " + why);
                try
                {
                    if (mav != null)
                        mav.Close();
                    else if (stream != null && stream.IsOpen)
                        stream.Close();
                }
                catch
                {
                    // already closed
                }

                LinkResult(false, "Link " + spec.Name + " not opened: " + why);
            }
            finally
            {
                lock (_pendingLinks)
                    _pendingLinks.Remove(pl);
            }
        }

        /// <summary>A telemetry log per link, beside Mission Planner's own, named after the link.</summary>
        private static void OpenLinkLogs(MAVLinkInterface mav, LinkSpec spec)
        {
            try
            {
                Directory.CreateDirectory(Settings.Instance.LogDir);
                var safe = new string(spec.Name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
                var stem = Path.Combine(Settings.Instance.LogDir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + " " + safe);
                var tlog = stem + ".tlog";
                for (int a = 1; File.Exists(tlog); a++)
                    tlog = stem + "-" + a + ".tlog";
                mav.logfile = new BufferedStream(File.Open(tlog, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None));
                mav.rawlogfile = new BufferedStream(File.Open(Path.ChangeExtension(tlog, ".rlog"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None));
            }
            catch (Exception ex)
            {
                log.Info("OpsGCS link log: " + ex.Message); // logging is best effort, the link still opens
            }
        }

        // ------------------------------------------------------------------ close / cancel

        private void LinkClose(string id)
        {
            var port = OpenPorts().FirstOrDefault(p => IsOpen(p) && LinkId(p) == id);
            if (port == null)
            {
                LinkResult(false, "Link already closed");
                return;
            }

            var name = LinkName(port);
            if (port == MainV2.comPort)
            {
                var other = OpenPorts().FirstOrDefault(p => p != port && IsOpen(p));
                if (other == null)
                {
                    // the only link: Mission Planner's own disconnect keeps its state consistent
                    WebConnect(null, null);
                    return;
                }

                // move the selection to a vehicle on another link before this one goes
                var row = BuildRows().FirstOrDefault(r => r.Port == other);
                if (row != null)
                    SelectVehicle(row);
                else
                    MainV2.comPort = other;
            }

            Task.Run(() =>
            {
                try
                {
                    // Mission Planner's reader drops and disposes a link whose stream is closed
                    port.BaseStream.Close();
                    LinkResult(true, "Link " + name + " closed");
                }
                catch (Exception ex)
                {
                    LinkResult(false, "Link " + name + " close failed: " + ex.Message);
                }
            });
        }

        private void LinkCancel(string id)
        {
            PendingLink pl;
            lock (_pendingLinks)
                pl = _pendingLinks.FirstOrDefault(x => x.Id == id);
            if (pl == null)
                return;
            pl.Cancel = true;
            pl.Status = "Cancelling";
            var s = pl.Stream;
            try
            {
                var u = s as UdpSerial;
                if (u != null)
                    u.CancelConnect = true;
                else if (s != null && s.IsOpen)
                    s.Close();
            }
            catch
            {
                // closing anyway
            }
        }
    }
}
