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
        /// The single-URL form the old prompt took, and the NTRIP_url setting holds:
        /// http://user:pass@host:port/mount, with the username and password as typed.
        /// </summary>
        public string ToUrl()
        {
            var url = UseTls ? "https://" : "http://";
            if (!string.IsNullOrEmpty(Username) || !string.IsNullOrEmpty(Password))
                url += Username + ":" + Password + "@";
            return url + Host + ":" + Port.ToString(CultureInfo.InvariantCulture) + "/" + MountPoint;
        }

        /// <summary>
        /// Read the single-URL form: [http:// | https:// | ntrip://][user[:pass]@]host[:port][/mount].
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

            var portSeparator = text.LastIndexOf(':');
            if (portSeparator >= 0)
            {
                int port;
                if (int.TryParse(text.Substring(portSeparator + 1).Trim(), NumberStyles.None,
                        CultureInfo.InvariantCulture, out port) && port >= 1 && port <= 65535)
                {
                    caster.Port = port;
                    portGiven = true;
                }

                text = text.Substring(0, portSeparator);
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

                return Sorted(list.Where(a => a != null && !string.IsNullOrWhiteSpace(a.Name) &&
                                              !string.IsNullOrWhiteSpace(a.Host)));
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
