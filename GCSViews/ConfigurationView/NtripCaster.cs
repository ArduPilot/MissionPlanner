using log4net;
using MissionPlanner.Utilities;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MissionPlanner.GCSViews.ConfigurationView
{
    /// <summary>
    /// A saved NTRIP caster and mount point for the RTK/GPS Inject screen.
    /// </summary>
    public class NtripCaster
    {
        public const int DefaultPort = 2101;
        public const int DefaultTlsPort = 443;

        public string Name { get; set; } = "";
        public string Host { get; set; } = "";
        public int Port { get; set; } = DefaultPort;
        public string MountPoint { get; set; } = "";
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public bool SendGGA { get; set; } = true;
        public bool NtripV1 { get; set; }
        public bool UseTls { get; set; }

        /// <summary>
        /// The name used when none is typed.
        /// </summary>
        [JsonIgnore]
        public string DefaultName
        {
            get { return MountPoint + " @ " + Host; }
        }

        public NtripCaster Clone()
        {
            return (NtripCaster) MemberwiseClone();
        }

        /// <summary>
        /// Saved casters are matched by name, ignoring case and surrounding spaces.
        /// </summary>
        public static bool SameName(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.CurrentCultureIgnoreCase);
        }

        /// <summary>
        /// Read the single-URL form: [http:// | https:// | ntrip://][user[:pass]@]host[:port][/mount].
        /// An IPv6 host is written in brackets when a port follows it: [2001:db8::1]:2101.
        /// Without a port it uses 2101, or the scheme's own port when a scheme is given (as the old
        /// prompt did). Returns null when there's no host in it.
        /// </summary>
        public static NtripCaster FromUrl(string url)
        {
            bool portGiven, schemeGiven;
            return Parse(url, out portGiven, out schemeGiven);
        }

        /// <summary>
        /// As <see cref="FromUrl"/>, also saying whether the text named a port and a scheme,
        /// so a caller can leave fields alone that the text didn't mention.
        /// </summary>
        public static NtripCaster Parse(string url, out bool portGiven, out bool schemeGiven)
        {
            portGiven = false;
            schemeGiven = false;

            if (string.IsNullOrWhiteSpace(url))
                return null;

            var text = url.Trim();
            var caster = new NtripCaster();

            var scheme = text.IndexOf("://", StringComparison.Ordinal);
            if (scheme >= 0)
            {
                schemeGiven = true;
                caster.UseTls = text.Substring(0, scheme).Equals("https", StringComparison.OrdinalIgnoreCase);
                text = text.Substring(scheme + 3);
            }

            // the username and password end at the last @, so an email address as the username still works
            var at = text.LastIndexOf('@');
            if (at >= 0)
            {
                var credentials = text.Substring(0, at);
                text = text.Substring(at + 1);

                var colon = credentials.IndexOf(':');
                caster.Username = colon >= 0 ? credentials.Substring(0, colon) : credentials;
                caster.Password = colon >= 0 ? credentials.Substring(colon + 1) : "";
            }

            var slash = text.IndexOf('/');
            if (slash >= 0)
            {
                caster.MountPoint = text.Substring(slash + 1).Trim().Trim('/');
                text = text.Substring(0, slash);
            }

            if (!schemeGiven)
                caster.Port = DefaultPort;
            else
                caster.Port = caster.UseTls ? DefaultTlsPort : 80;

            // an IPv6 address has colons of its own, so a port can only follow one that is in brackets
            string portText = null;
            var close = text.IndexOf(']');
            if (text.StartsWith("[", StringComparison.Ordinal) && close > 0)
            {
                if (text.Length > close + 1 && text[close + 1] == ':')
                    portText = text.Substring(close + 2);
                text = text.Substring(1, close - 1);
            }
            else if (text.IndexOf(':') >= 0 && text.IndexOf(':') == text.LastIndexOf(':'))
            {
                portText = text.Substring(text.IndexOf(':') + 1);
                text = text.Substring(0, text.IndexOf(':'));
            }

            int port;
            if (portText != null && int.TryParse(portText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                    out port) && port >= 1 && port <= 65535)
            {
                caster.Port = port;
                portGiven = true;
            }

            caster.Host = text.Trim();
            if (caster.Host == "")
                return null;

            return caster;
        }
    }

    /// <summary>
    /// Keeps the saved casters in ntripcasters.json in the Mission Planner data folder.
    /// </summary>
    public static class NtripCasterStore
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(NtripCasterStore));

        public static string FileName
        {
            get { return Path.Combine(Settings.GetUserDataDirectory(), "ntripcasters.json"); }
        }

        /// <summary>
        /// Load the saved casters. If the file can't be read, a copy of it is kept as
        /// ntripcasters.json.bad (so a later save can't lose it) and <paramref name="error"/> says so.
        /// </summary>
        public static List<NtripCaster> Load(out string error)
        {
            error = null;
            var file = FileName;

            if (!File.Exists(file))
                return new List<NtripCaster>();

            try
            {
                var list = JsonConvert.DeserializeObject<List<NtripCaster>>(File.ReadAllText(file)) ??
                           new List<NtripCaster>();

                return Sorted(KeepAll(list));
            }
            catch (Exception ex)
            {
                log.Error("Failed to read " + file, ex);
                error = "Couldn't read the saved NTRIP casters in " + file + "\n" + ex.Message;

                try
                {
                    File.Copy(file, file + ".bad", true);
                    error += "\n\nA copy of the file was kept as " + Path.GetFileName(file) + ".bad";
                }
                catch (Exception ex2)
                {
                    log.Error("Failed to keep a copy of " + file, ex2);
                }

                return new List<NtripCaster>();
            }
        }

        /// <summary>
        /// Keep every entry of a hand-edited file, so the next save can't drop one: an entry without a
        /// name gets one, and a repeated name gets a number, as casters are saved and replaced by name.
        /// An entry without a host stays too, and is refused only if it is used to connect.
        /// </summary>
        private static List<NtripCaster> KeepAll(IEnumerable<NtripCaster> list)
        {
            var kept = new List<NtripCaster>();
            foreach (var caster in list.Where(a => a != null))
            {
                caster.Host = (caster.Host ?? "").Trim();
                caster.MountPoint = (caster.MountPoint ?? "").Trim();
                caster.Username = caster.Username ?? "";
                caster.Password = caster.Password ?? "";

                var name = (caster.Name ?? "").Trim();
                if (name == "")
                    name = caster.Host != "" && caster.MountPoint != "" ? caster.DefaultName : "(unnamed)";

                var unique = name;
                for (var n = 2; kept.Any(a => NtripCaster.SameName(a.Name, unique)); n++)
                    unique = name + " (" + n + ")";

                caster.Name = unique;
                kept.Add(caster);
            }

            return kept;
        }

        /// <summary>
        /// Save the casters, sorted by name. Throws if the file can't be written.
        /// </summary>
        public static void Save(IEnumerable<NtripCaster> casters)
        {
            var file = FileName;
            var json = JsonConvert.SerializeObject(Sorted(casters), Formatting.Indented);

            Directory.CreateDirectory(Path.GetDirectoryName(file));

            // write a new file first, so a failed write can't leave a half-written list behind
            var temp = file + ".tmp";
            File.WriteAllText(temp, json);

            if (File.Exists(file))
                File.Replace(temp, file, null);
            else
                File.Move(temp, file);
        }

        public static List<NtripCaster> Sorted(IEnumerable<NtripCaster> casters)
        {
            return casters.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
