namespace MissionPlanner.Utilities.nfz
{
    using System;
    using System.IO;
    using System.Linq;
    using Flurl.Http;
    using GeoJSON.Net.Feature;
    using log4net;
    using Newtonsoft.Json;

    /// <summary>
    /// US FAA Temporary Flight Restrictions (TFRs) as GeoJSON polygons.
    /// The old tfr.faa.gov XML list this planner used went away on 2020-09-30, which left the
    /// "Show TFRs" option (showtfr) doing nothing. This reads the same FAA data from a public
    /// GeoJSON build of tfr.faa.gov that is refreshed every hour.
    /// </summary>
    public class USTFR
    {
        private static readonly ILog log =
            LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        static string filecache = Path.Combine(Settings.GetDataDirectory(), "ustfr.geojson");

        // FAA TFRs (tfr.faa.gov) as GeoJSON, rebuilt hourly; CC BY 4.0, FAA data is public domain.
        public static string url = "https://raw.githubusercontent.com/Mattbusel/faa-tfr-geojson/data/tfr.geojson";

        // TFRs only exist over the US and its territories.
        static readonly string[] countries = { "US", "PR", "GU", "VI", "AS", "MP" };

        // the existing Config > Planner "Show TFRs" checkbox
        public static bool show
        {
            get { return Settings.Instance.GetBoolean("showtfr", true); }
        }

        // load them outside the US too (testing, or planning a US flight from elsewhere)
        public static bool forceshow
        {
            get { return Settings.Instance.GetBoolean("ustfrforceshow"); }
        }

        public static async System.Threading.Tasks.Task<FeatureCollection> LoadTFR()
        {
            if (!show)
                return null;

            if (!forceshow)
            {
                var trace = await "https://www.cloudflare.com/cdn-cgi/trace".GetStringAsync();
                if (!countries.Any(c => trace.Contains("loc=" + c + "\n")))
                    return null;
            }

            // TFRs are issued and cancelled through the day: keep the cache to an hour
            if (File.Exists(filecache) && new FileInfo(filecache).LastWriteTimeUtc.AddHours(1) > DateTime.UtcNow)
            {
                try
                {
                    return JsonConvert.DeserializeObject<FeatureCollection>(File.ReadAllText(filecache));
                }
                catch (Exception ex)
                {
                    log.Error(ex);
                }
            }

            var json = await url.GetStringAsync();
            var tfrs = JsonConvert.DeserializeObject<FeatureCollection>(json);
            try
            {
                File.WriteAllText(filecache, json);
            }
            catch
            {
            }

            return tfrs;
        }
    }
}
