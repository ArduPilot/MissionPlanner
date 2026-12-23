using log4net;
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MissionPlanner.Log
{
    public partial class LogIndex : Form
    {
        private static readonly ILog log =
            LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public LogIndex()
        {
            InitializeComponent();
        }

        private void LogIndex_Load(object sender, EventArgs e)
        {
        }

        private List<string> GetFiles(string path, string pattern)
        {
            var files = new List<string>();
            var directories = new string[] { };

            try
            {
                files.AddRange(Directory.GetFiles(path, pattern, SearchOption.TopDirectoryOnly));
                directories = Directory.GetDirectories(path);
            }
            catch (UnauthorizedAccessException) { }

            foreach (var directory in directories)
                try
                {
                    files.AddRange(GetFiles(directory, pattern));
                }
                catch (UnauthorizedAccessException) { }

            return files;
        }

        List<string> files = new List<string>();

        void createFileList(object directory)
        {
            Loading.ShowLoading("Scanning for files", this);

            var files1 = GetFiles(directory.ToString(), "*.tlog");
            var files2 = GetFiles(directory.ToString(), "*.bin");
            var files3 = GetFiles(directory.ToString(), "*.log");

            lock (files)
            {
                files.Clear();

                files.AddRange(files1);
                files.AddRange(files2);
                files.AddRange(files3);
            }
        }

        private void StartScan(string directory)
        {
            // queueRunner holds the lock on files for the whole scan: a second click would block the UI on it
            but_defaultlogdir.Enabled = BUT_changedir.Enabled = false;
            try
            {
                createFileList(directory);
                System.Threading.ThreadPool.QueueUserWorkItem(queueRunner);
            }
            catch
            {
                Loading.Close();
                but_defaultlogdir.Enabled = BUT_changedir.Enabled = true;
                throw;
            }
        }

        private void queueRunner(object nothing)
        {
            a = 0;
            lock (files)
                // Parallel.ForEach does not wait for an async lambda, so the list used to be filled before the
                // tlogs were read
                Parallel.ForEach(files, file => ProcessFile(file).GetAwaiter().GetResult());

            Loading.ShowLoading("Populating Data", this);

            this.BeginInvokeIfRequired(a =>
            {
                try
                {
                    List<loginfo> toshow;
                    lock (logs)
                    {
                        toshow = logs.ToList();
                        logs.Clear();
                    }
                    foreach (var info in toshow)
                        ShowLog(info);
                }
                finally
                {
                    but_defaultlogdir.Enabled = BUT_changedir.Enabled = true;
                }
            });

            Loading.Close();
        }

        private async Task ProcessFile(string file)
        {
            try
            {
                if (File.Exists(file))
                    await processbg(file).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // one unreadable log must not end the scan
                log.Error(file, ex);
            }
        }

        // read by the running scan, not in the grid yet
        List<loginfo> logs = new List<loginfo>();
        // the grid row of each log by its path: scanning a folder again updates the rows
        Dictionary<string, DataGridViewRow> rows =
            new Dictionary<string, DataGridViewRow>(StringComparer.OrdinalIgnoreCase);
        int a = 0;
        async Task processbg(string file)
        {
            a++;
            Loading.ShowLoading(a + "/" + files.Count + " " + file, this);

            if (!File.Exists(file + ".jpg"))
            {
                LogMap.MapLogs(new string[] { file });
            }

            var loginfo = new loginfo();

            loginfo.fullname = file;

            try
            {
                // file not found exception even though it passes the exists check above.
                loginfo.Size = new FileInfo(file).Length;
            }
            catch
            {

            }

            if (File.Exists(file + ".jpg"))
            {
                loginfo.imgfile = file + ".jpg";
            }

            if (file.ToLower().EndsWith(".tlog"))
            {
                using (MAVLinkInterface mine = new MAVLinkInterface())
                {
                    try
                    {
                        mine.logplaybackfile =
                            new BinaryReader(new BufferedStream(
                                File.Open(file, FileMode.Open, FileAccess.Read, FileShare.Read), 1024 * 1024 * 5));
                    }
                    catch (Exception ex)
                    {
                        log.Debug(ex.ToString());
                        CustomMessageBox.Show("Log Can not be opened. Are you still connected?");
                        return;
                    }
                    mine.logreadmode = true;
                    mine.speechenabled = false;

                    // file is to small
                    if (mine.logplaybackfile.BaseStream.Length < 1024 * 4)
                        return;

                    mine.getHeartBeat();

                    loginfo.Date = mine.lastlogread;
                    loginfo.Aircraft = mine.sysidcurrent;

                    loginfo.Frame = mine.MAV.aptype.ToString();

                    var start = mine.lastlogread;

                    try
                    {
                        mine.logplaybackfile.BaseStream.Seek(0, SeekOrigin.Begin);
                    }
                    catch
                    {
                    }

                    var end = mine.lastlogread;

                    var length = mine.logplaybackfile.BaseStream.Length;

                    var a = 0;
                    var gpssec = 0;
                    var updates = 0;

                    // abandon last 100 bytes
                    while (mine.logplaybackfile.BaseStream.Position < (length - 100))
                    {
                        var packet = await mine.readPacketAsync().ConfigureAwait(false);

                        // gcs
                        if (packet.sysid == 255)
                            continue;

                        if (packet.msgid == (uint)MAVLink.MAVLINK_MSG_ID.CAMERA_FEEDBACK)
                            loginfo.CamMSG++;

                        if (a % 200 == 0 || mine.MAV.cs.gpstime.Second != gpssec)
                        {
                            updates++;
                            gpssec = mine.MAV.cs.gpstime.Second;
                            mine.MAV.cs.UpdateCurrentSettings(null, true, mine);
                        }

                        a++;

                        if (mine.lastlogread > end)
                            end = mine.lastlogread;
                    }

                    log.Info("Finished reading " + file + " with " + a + " packets and " + updates + " updates");

                    loginfo.Home = mine.MAV.cs.Location;

                    loginfo.TimeInAir = mine.MAV.cs.timeInAir;

                    loginfo.DistTraveled = mine.MAV.cs.distTraveled;

                    loginfo.Duration = (end - start).ToString();
                }
            }
            else if (file.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            {
                using (DFLogBuffer colbuf = new DFLogBuffer(file))
                {
                    PointLatLngAlt lastpos = null;
                    DateTime start = DateTime.MinValue;
                    DateTime end = DateTime.MinValue;
                    DateTime tia = DateTime.MinValue;
                    // set time in air/home/distancetraveled
                    foreach (var dfItem in colbuf.GetEnumeratorType("GPS"))
                    {
                        if (dfItem["Status"] != null)
                        {
                            var status = int.Parse(dfItem["Status"]);
                            if (status >= 3)
                            {
                                var pos = new PointLatLngAlt(
                                    double.Parse(dfItem["Lat"], CultureInfo.InvariantCulture),
                                    double.Parse(dfItem["Lng"], CultureInfo.InvariantCulture),
                                    double.Parse(dfItem["Alt"], CultureInfo.InvariantCulture));

                                if (lastpos == null)
                                    lastpos = pos;

                                if (start == DateTime.MinValue)
                                {
                                    loginfo.Date = dfItem.time;
                                    start = dfItem.time;
                                }

                                end = dfItem.time;

                                // set home
                                if (loginfo.Home == null)
                                    loginfo.Home = pos;

                                if (dfItem.time > tia.AddSeconds(1))
                                {
                                    // add distance
                                    loginfo.DistTraveled += (float)lastpos.GetDistance(pos);
                                    lastpos = pos;

                                    // ground speed  > 0.2 or  alt > homelat+2
                                    if (double.Parse(dfItem["Spd"], CultureInfo.InvariantCulture) > 0.2 ||
                                        pos.Alt > (loginfo.Home.Alt + 2))
                                    {
                                        loginfo.TimeInAir++;
                                    }
                                    tia = dfItem.time;
                                }
                            }
                        }
                    }

                    loginfo.Duration = (end - start).ToString();

                    loginfo.CamMSG = colbuf.GetEnumeratorType("CAM").Count();

                    loginfo.Aircraft = 0;//colbuf.dflog.param[""];

                    loginfo.Frame = "DFLog Unknown";//mine.MAV.aptype.ToString();
                }
            }

            lock (logs)
                logs.Add(loginfo);
            log.Info("Finished " + file);
        }

        static object locker = new object();

        public class loginfo
        {
            public string fullname { get; set; }

            public string Name
            {
                get { return Path.GetFileName(fullname); }
            }

            public string Directory
            {
                get { return Path.GetDirectoryName(fullname); }
            }

            internal string imgfile { get; set; }
            private Bitmap image = null;
            public Image img
            {
                get
                {
                    lock (this)
                    {
                        if (image == null && !String.IsNullOrEmpty(imgfile))
                        {
                            try
                            {
                                image = GetBitmap(imgfile);
                            }
                            catch (Exception ex)
                            {
                                // a truncated or locked picture: an empty cell, not an error on every repaint
                                log.Error(imgfile, ex);
                                imgfile = null;
                            }
                        }

                        return image;
                    }
                }
            }
            public string Duration { get; set; }
            public DateTime Date { get; set; }
            public uint Aircraft { get; set; }
            public long Size { get; set; }
            public PointLatLngAlt Home { get; set; }

            public string Frame { get; set; }

            public float TimeInAir { get; set; }

            public float DistTraveled { get; set; }

            public int CamMSG { get; set; }

            public loginfo()
            {
            }
        }

        private static Bitmap GetBitmap(string imgFile)
        {
            using (var file = File.Open(imgFile, FileMode.Open, FileAccess.Read))
            {
                // a 150x150 copy, the size the grid shows: the map pictures of many logs stay small in memory
                using (var full = new Bitmap(file))
                    return new Bitmap(full, 150, 150);
            }
        }

        private void ShowLog(loginfo info)
        {
            if (rows.TryGetValue(info.fullname, out var shown))
            {
                shown.Tag = info;
                FillRow(shown, info);
                dataGridView1.InvalidateRow(shown.Index);
                return;
            }

            // a copy of RowTemplate has its 150 px height; Tag and values are set before the grid sees the row
            var row = (DataGridViewRow)dataGridView1.RowTemplate.Clone();
            row.CreateCells(dataGridView1);
            row.Tag = info;
            FillRow(row, info);
            dataGridView1.Rows.Add(row);
            rows[info.fullname] = row;
        }

        // the cells hold the values themselves, so a click on a column header sorts by them
        private void FillRow(DataGridViewRow row, loginfo info)
        {
            row.Cells[colDate.Index].Value = info.Date;
            row.Cells[colDirectory.Index].Value = info.Directory;
            row.Cells[colFrame.Index].Value = info.Frame;
            row.Cells[colAircraft.Index].Value = info.Aircraft;
            row.Cells[colDuration.Index].Value = info.Duration;
            row.Cells[colName.Index].Value = info.Name;
            row.Cells[colSize.Index].Value = info.Size;
            row.Cells[colHome.Index].Value = info.Home?.ToString();
            row.Cells[colTimeInAir.Index].Value = info.TimeInAir;
            row.Cells[colDistTraveled.Index].Value = info.DistTraveled;
            row.Cells[colCamMSG.Index].Value = info.CamMSG;
        }

        private void dataGridView1_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            // the map picture is loaded when its row is shown, not for every log at once
            if (e.ColumnIndex != colImage.Index || e.RowIndex < 0)
                return;

            var info = dataGridView1.Rows[e.RowIndex].Tag as loginfo;
            e.Value = info?.img;
            e.FormattingApplied = true;
        }

        private void BUT_changedir_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog fbd = new FolderBrowserDialog();

            if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                StartScan(fbd.SelectedPath);
            }
        }

        private void btnDeleteLog_Click(object sender, EventArgs e)
        {
            if (CustomMessageBox.Show(string.Format("Do you really want to delete {0} logs?", dataGridView1.SelectedRows.Count), MessageBoxButtons: CustomMessageBox.MessageBoxButtons.YesNo) == CustomMessageBox.DialogResult.Yes)
            {
                foreach (DataGridViewRow row in dataGridView1.SelectedRows)
                {
                    if (!(row.Tag is LogIndex.loginfo log) || log.fullname == "--- DELETED ---")
                        continue;

                    var files = Directory.GetFiles(Path.GetDirectoryName(log.fullname), Path.GetFileName(log.fullname) + ".*").ToList();
                    if (Path.GetExtension(log.fullname).Equals(".TLOG", StringComparison.InvariantCultureIgnoreCase))
                        files.Add(Path.ChangeExtension(log.fullname, "rlog"));

                    foreach (var file in files)
                    {
                        try
                        {
                            if (File.Exists(file))
                                File.Delete(file);
                        }
                        catch (Exception ex)
                        {
                            CustomMessageBox.Show(string.Format("Error has been occured when trying to delete {0}\r\n{1}", log.fullname, ex.Message));
                        }
                    }

                    rows.Remove(log.fullname);
                    log.fullname = "--- DELETED ---";
                    log.imgfile = null;
                    log.TimeInAir = 0;
                    log.DistTraveled = 0;
                    log.Duration = "";
                    FillRow(row, log);
                }

                dataGridView1.Invalidate();
            }
        }

        private void dataGridView1_SelectionChanged(object sender, EventArgs e)
        {
            btnDeleteLog.Enabled = dataGridView1.SelectedRows.Count > 0;

            float timeInAir = 0;
            float distTraveled = 0;
            foreach (DataGridViewRow row in dataGridView1.SelectedRows)
            {
                if (!(row.Tag is LogIndex.loginfo log))
                    continue;

                timeInAir += log.TimeInAir;
                distTraveled += log.DistTraveled;

            }

            lbStats.Text = string.Format("Selected: {2}; TimeInAir: {0}; DistTraveled: {1}m", ToHours(timeInAir), (int)distTraveled, dataGridView1.SelectedRows.Count);
        }

        private static string ToHours(float seconds)
        {
            var hours = (int)Math.Floor(seconds / 3600);
            var minutes = (int)Math.Floor((seconds % 3600) / 60);
            var sec = (int)(seconds % 60);

            return (hours < 10 ? "0" : "") + hours + ":" + minutes.ToString("D2") + ":" + sec.ToString("D2");
        }

        private void but_defaultlogdir_Click(object sender, EventArgs e)
        {
            StartScan(Settings.Instance.LogDir);
        }
    }
}