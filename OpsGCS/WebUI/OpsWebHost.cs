using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using GMap.NET;
using GMap.NET.MapProviders;
using log4net;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Newtonsoft.Json.Linq;

namespace MissionPlanner.OpsGCS.WebUI
{
    /// <summary>
    /// Hosts the operator web UI (opsgcs-web/index.html) in WebView2 over the Flight Data view.
    /// Pages are served from a virtual host mapped to the install folder; map tiles are served from
    /// Mission Planner's own GMap provider and cache through a second virtual host.
    /// Messages: page -> host as JSON objects with "type"; host -> page "state" snapshots.
    /// </summary>
    public class OpsWebHost
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        public const string PageHost = "opsgcs.local";
        public const string TileHost = "tiles.opsgcs.local";

        private readonly Control _parent;
        private readonly Func<GMapProvider> _provider;
        private WebView2 _view;
        private bool _ready;

        /// <summary>Raised on the UI thread for every message from the page.</summary>
        public event Action<JObject> MessageReceived;

        /// <summary>Raised on the UI thread once, with null on success or the failure reason.</summary>
        public event Action<string> Initialized;

        private readonly bool _visualHosting;

        /// <summary>WebView2's documented switch for hosting mode; read once, when the environment is created.</summary>
        public const string HostingModeVariable = "COREWEBVIEW2_FORCED_HOSTING_MODE";
        public const string WindowToVisual = "COREWEBVIEW2_HOSTING_MODE_WINDOW_TO_VISUAL";

        public OpsWebHost(Control parent, Func<GMapProvider> provider, bool visualHosting = true)
        {
            _parent = parent;
            _provider = provider;
            _visualHosting = visualHosting;
        }

        /// <summary>
        /// Picks the hosting mode before the WebView2 environment exists. A value already set outside the
        /// process (for example by a technician testing) is left alone.
        /// </summary>
        private void ApplyHostingMode()
        {
            var preset = Environment.GetEnvironmentVariable(HostingModeVariable);
            if (!string.IsNullOrEmpty(preset))
            {
                log.Info("OpsGCS web: hosting mode preset outside OpsGCS: " + preset);
                return;
            }

            if (_visualHosting)
                Environment.SetEnvironmentVariable(HostingModeVariable, WindowToVisual);
            log.Info("OpsGCS web: hosting mode " + (_visualHosting ? "window-to-visual" : "windowed"));
        }

        public bool Ready
        {
            get { return _ready; }
        }

        public Control View
        {
            get { return _view; }
        }

        public static string WebFolder
        {
            get { return Path.Combine(MissionPlanner.Utilities.Settings.GetRunningDirectory(), "opsgcs-web"); }
        }

        public async void Start()
        {
            try
            {
                if (!File.Exists(Path.Combine(WebFolder, "index.html")))
                {
                    Fail("opsgcs-web/index.html missing from the install folder");
                    return;
                }

                _view = new WebView2 { Dock = DockStyle.Fill, Visible = false };
                _parent.Controls.Add(_view);
                _view.BringToFront();

                var dataDir = Path.Combine(MissionPlanner.Utilities.Settings.GetUserDataDirectory(), "opsgcs-webview2");
                ApplyHostingMode();
                var env = await CoreWebView2Environment.CreateAsync(null, dataDir, null);
                await _view.EnsureCoreWebView2Async(env);

                var core = _view.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreDevToolsEnabled = true; // F12 for diagnostics on test benches
                core.SetVirtualHostNameToFolderMapping(PageHost, WebFolder, CoreWebView2HostResourceAccessKind.Deny);
                core.AddWebResourceRequestedFilter("https://" + TileHost + "/*", CoreWebView2WebResourceContext.All);
                core.WebResourceRequested += OnWebResourceRequested;
                core.WebMessageReceived += OnWebMessage;
                core.NavigationStarting += (s, e) =>
                {
                    // the page never navigates away; keep external links out of the GCS window
                    if (!e.Uri.StartsWith("https://" + PageHost + "/", StringComparison.OrdinalIgnoreCase))
                        e.Cancel = true;
                };
                core.NewWindowRequested += (s, e) => e.Handled = true;
                core.Navigate("https://" + PageHost + "/index.html");

                _ready = true;
                if (Initialized != null)
                    Initialized(null);
            }
            catch (Exception ex)
            {
                log.Error("OpsGCS web UI", ex);
                Fail(ex is WebView2RuntimeNotFoundException
                    ? "WebView2 runtime not installed"
                    : ex.GetType().Name + ": " + ex.Message);
            }
        }

        private void Fail(string why)
        {
            _ready = false;
            if (_view != null)
                _view.Visible = false;
            if (Initialized != null)
                Initialized(why);
        }

        public void Show(bool visible)
        {
            if (_view == null || !_ready)
                return;
            _view.Visible = visible;
            if (visible)
                _view.BringToFront();
        }

        public bool Visible
        {
            get { return _view != null && _ready && _view.Visible; }
        }

        /// <summary>UI thread only.</summary>
        public void Post(JObject message)
        {
            if (!_ready || _view == null || _view.CoreWebView2 == null)
                return;
            try
            {
                _view.CoreWebView2.PostWebMessageAsJson(message.ToString(Newtonsoft.Json.Formatting.None));
            }
            catch (Exception ex)
            {
                log.Debug("OpsGCS web post", ex);
            }
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                var msg = JObject.Parse(e.WebMessageAsJson);
                if (MessageReceived != null)
                    MessageReceived(msg);
            }
            catch (Exception ex)
            {
                log.Warn("OpsGCS web message", ex);
            }
        }

        // ------------------------------------------------------------------ map tiles

        private void OnWebResourceRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            int z, x, y;
            string src;
            if (!TileUrl.TryParse(e.Request.Uri, TileHost, out src, out z, out x, out y) || !Basemaps.IsKnown(src))
            {
                e.Response = _view.CoreWebView2.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
                return;
            }

            var deferral = e.GetDeferral();
            var provider = Basemaps.Resolve(src, _provider != null ? _provider() : null);
            FetchTileAsync(provider, src, z, x, y).ContinueWith(t =>
            {
                var data = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                _parent.BeginInvoke((Action)(() =>
                {
                    try
                    {
                        var env = _view.CoreWebView2.Environment;
                        e.Response = data != null
                            ? env.CreateWebResourceResponse(new MemoryStream(data), 200, "OK",
                                "Content-Type: " + TileUrl.SniffImageType(data) + "\r\nCache-Control: max-age=86400")
                            : env.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store");
                    }
                    catch (Exception ex)
                    {
                        log.Debug("OpsGCS tile response", ex);
                    }
                    finally
                    {
                        deferral.Complete();
                    }
                }));
            });
        }

        private const int TileTimeoutMs = 12000;
        private const int TilesInFlightPerSource = 6;

        // per basemap, so a slow server never holds up another basemap
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> TileSlots = new ConcurrentDictionary<string, SemaphoreSlim>();
        private static readonly ConcurrentDictionary<int, Task> ProviderInit = new ConcurrentDictionary<int, Task>();
        private readonly ConcurrentDictionary<string, TileHealth> _tileHealth = new ConcurrentDictionary<string, TileHealth>();

        private class TileHealth
        {
            public int Ok, Failed;
            public long LastReportTicks;
            public bool Failing;
        }

        /// <summary>
        /// GMap providers such as Bing and Google fetch their tile version or session key in OnInitialized,
        /// which Mission Planner only runs for the provider shown on its own map. Run it once, off the UI thread.
        /// </summary>
        private static Task EnsureInitialized(GMapProvider p)
        {
            if (p.IsInitialized)
                return Task.FromResult(0);
            return ProviderInit.GetOrAdd(p.DbId, _ => Task.Run(() =>
            {
                try
                {
                    // IsInitialized has an internal setter; our dictionary makes this once per provider, and
                    // the providers that do work here (Bing, Google) guard against a second call themselves
                    p.OnInitialized();
                }
                catch (Exception ex)
                {
                    log.Info("OpsGCS tile provider init " + p.Name + ": " + ex.Message);
                }
            }));
        }

        /// <summary>
        /// At most a few fetches per basemap at a time, so blocking provider calls cannot starve the thread
        /// pool, and a hard timeout so a slow server fails visibly instead of leaving the map blank.
        /// </summary>
        private async Task<byte[]> FetchTileAsync(GMapProvider provider, string src, int z, int x, int y)
        {
            if (provider == null)
                return null;
            await EnsureInitialized(provider).ConfigureAwait(false);
            var slots = TileSlots.GetOrAdd(src, _ => new SemaphoreSlim(TilesInFlightPerSource));
            if (!await slots.WaitAsync(TileTimeoutMs).ConfigureAwait(false))
            {
                ReportTile(src, "server too slow: tiles queued for more than 12 s");
                return null;
            }

            var work = Task.Run(() =>
            {
                try
                {
                    Exception err;
                    var img = GMaps.Instance.GetImageFrom(provider, new GPoint(x, y), z, out err);
                    if (img != null && img.Data != null)
                        return Tuple.Create(img.Data.ToArray(), (string)null);
                    return Tuple.Create((byte[])null, err != null ? (err.InnerException ?? err).Message : "no tile returned");
                }
                catch (Exception ex)
                {
                    return Tuple.Create((byte[])null, (ex.InnerException ?? ex).Message);
                }
                finally
                {
                    slots.Release(); // only when the fetch really ends
                }
            });

            var done = await Task.WhenAny(work, Task.Delay(TileTimeoutMs)).ConfigureAwait(false);
            var r = done == work ? work.Result : Tuple.Create((byte[])null, "no answer within 12 s");
            ReportTile(src, r.Item2);
            return r.Item1;
        }

        /// <summary>Tells the page when a basemap starts or stops failing (at most every 10 s per basemap).</summary>
        private void ReportTile(string src, string error)
        {
            var h = _tileHealth.GetOrAdd(src, _ => new TileHealth());
            JObject msg = null;
            lock (h)
            {
                var now = DateTime.UtcNow.Ticks;
                if (error == null)
                {
                    h.Ok++;
                    if (h.Failing)
                    {
                        h.Failing = false;
                        msg = new JObject { ["type"] = "tileStatus", ["src"] = src, ["ok"] = true };
                    }
                }
                else
                {
                    h.Failed++;
                    if (!h.Failing || now - h.LastReportTicks > TimeSpan.TicksPerSecond * 10)
                    {
                        h.Failing = true;
                        h.LastReportTicks = now;
                        msg = new JObject
                        {
                            ["type"] = "tileStatus", ["src"] = src, ["ok"] = false, ["error"] = error,
                            ["failed"] = h.Failed, ["loaded"] = h.Ok
                        };
                        log.Info("OpsGCS tiles " + src + ": " + error);
                    }
                }
            }

            if (msg != null)
                _parent.BeginInvoke((Action)(() => Post(msg)));
        }
    }
}
