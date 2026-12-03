using log4net;
using MissionPlanner.Comms;
using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace MissionPlanner.GCSViews.ConfigurationView
{
    /// <summary>
    /// Pick, edit and save NTRIP casters, then connect to one from the RTK/GPS Inject screen.
    /// </summary>
    public class NtripCasterForm : Form
    {
        private static readonly ILog log = LogManager.GetLogger(typeof(NtripCasterForm));

        /// <summary>
        /// Settings key holding the name of the caster last connected to.
        /// </summary>
        private const string LastUsedSetting = "SerialInjectGPS_NTRIPLast";

        private const string NewCasterItem = "(new caster)";

        private readonly ComboBox cmb_saved = new ComboBox();
        private readonly MyButton but_delete = new MyButton();
        private readonly TextBox txt_name = new TextBox();
        private readonly TextBox txt_host = new TextBox();
        private readonly TextBox txt_port = new TextBox();
        private readonly TextBox txt_mount = new TextBox();
        private readonly TextBox txt_username = new TextBox();
        private readonly TextBox txt_password = new TextBox();
        private readonly CheckBox chk_showpassword = new CheckBox();
        private readonly CheckBox chk_sendgga = new CheckBox();
        private readonly CheckBox chk_ntripv1 = new CheckBox();
        private readonly CheckBox chk_tls = new CheckBox();
        private readonly MyButton but_save = new MyButton();
        private readonly MyButton but_connect = new MyButton();
        private readonly MyButton but_cancel = new MyButton();
        private readonly ToolTip toolTip = new ToolTip();

        private readonly bool defaultSendGga;
        private readonly bool defaultNtripV1;

        private List<NtripCaster> casters;
        private readonly string loadError;
        private int tabIndex;

        /// <summary>
        /// The caster picked with Connect.
        /// </summary>
        public NtripCaster Caster { get; private set; }

        /// <summary>
        /// Show the dialog. Returns the caster to connect to, or null if it was cancelled.
        /// </summary>
        /// <param name="sendGga">GGA setting for a caster that isn't saved yet</param>
        /// <param name="ntripV1">NTRIP v1.0 setting for a caster that isn't saved yet</param>
        public static NtripCaster Choose(IWin32Window owner, bool sendGga, bool ntripV1)
        {
            using (var form = new NtripCasterForm(sendGga, ntripV1))
            {
                if (form.loadError != null)
                    CustomMessageBox.Show(form.loadError, Strings.ERROR);

                var result = owner == null ? form.ShowDialog() : form.ShowDialog(owner);
                return result == DialogResult.OK ? form.Caster : null;
            }
        }

        public NtripCasterForm(bool sendGga, bool ntripV1)
        {
            defaultSendGga = sendGga;
            defaultNtripV1 = ntripV1;

            BuildLayout();

            casters = NtripCasterStore.Load(out loadError);

            var last = casters.FirstOrDefault(a => SameName(a.Name, Settings.Instance[LastUsedSetting])) ??
                       casters.FirstOrDefault();

            if (last != null)
            {
                RefreshSavedList(last.Name);
            }
            else
            {
                RefreshSavedList(null);

                // nothing saved yet: start from the URL the old prompt last used
                var old = NtripCaster.FromUrl(Settings.Instance["NTRIP_url"]);
                if (old != null)
                {
                    old.SendGGA = defaultSendGga;
                    old.NtripV1 = defaultNtripV1;
                    ShowCaster(old);
                }
            }

            ThemeManager.ApplyThemeTo(this);
        }

        private void BuildLayout()
        {
            SuspendLayout();

            Name = "NtripCasterForm";
            Text = "NTRIP Caster";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 259);

            const int fieldX = 100;
            const int fieldWidth = 328;

            AddLabel("Saved:", 12);
            cmb_saved.DropDownStyle = ComboBoxStyle.DropDownList;
            cmb_saved.Location = new Point(fieldX, 12);
            cmb_saved.Width = 247;
            cmb_saved.SelectedIndexChanged += (sender, e) => SavedSelectionChanged();
            Add(cmb_saved, "cmb_saved", "Casters you have saved. Pick one to fill in the fields below.");

            but_delete.Text = "Delete";
            but_delete.Location = new Point(353, 11);
            but_delete.Size = new Size(75, 23);
            but_delete.Click += (sender, e) => DeleteSelected();
            Add(but_delete, "but_delete", "Delete the selected saved caster");

            AddLabel("Name:", 48);
            txt_name.Location = new Point(fieldX, 48);
            txt_name.Width = fieldWidth;
            Add(txt_name, "txt_name",
                "The name this caster is saved under. Left empty, it is saved as \"mount point @ host\".\n" +
                "Change the name to save a copy instead of replacing the saved one.");

            AddLabel("Host:", 75);
            txt_host.Location = new Point(fieldX, 75);
            txt_host.Width = 224;
            txt_host.Leave += (sender, e) => ApplyUrlInHost();
            Add(txt_host, "txt_host",
                "Caster address, for example rtk2go.com.\n" +
                "You can also paste a whole URL (http://user:pass@host:port/mount) here to fill in every field.");

            AddLabel("Port:", 75, 332);
            txt_port.Location = new Point(368, 75);
            txt_port.Width = 60;
            txt_port.MaxLength = 5;
            txt_port.KeyPress += (sender, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };
            Add(txt_port, "txt_port", "Caster port, usually 2101");

            AddLabel("Mount point:", 102);
            txt_mount.Location = new Point(fieldX, 102);
            txt_mount.Width = fieldWidth;
            Add(txt_mount, "txt_mount", "The mount point (correction stream) on the caster");

            AddLabel("Username:", 129);
            txt_username.Location = new Point(fieldX, 129);
            txt_username.Width = fieldWidth;
            Add(txt_username, "txt_username", "Leave empty if the caster doesn't need a login");

            AddLabel("Password:", 156);
            txt_password.Location = new Point(fieldX, 156);
            txt_password.Width = 262;
            txt_password.UseSystemPasswordChar = true;
            Add(txt_password, "txt_password", "Saved as plain text, as Mission Planner already saves the NTRIP URL");

            chk_showpassword.Text = "Show";
            chk_showpassword.AutoSize = true;
            chk_showpassword.Location = new Point(370, 158);
            chk_showpassword.CheckedChanged += (sender, e) =>
                txt_password.UseSystemPasswordChar = !chk_showpassword.Checked;
            Add(chk_showpassword, "chk_showpassword", null);

            chk_sendgga.Text = "Send GGA (VRS/Smart)";
            chk_sendgga.AutoSize = true;
            chk_sendgga.Location = new Point(fieldX, 189);
            Add(chk_sendgga, "chk_sendgga",
                "Send a GGA position to the caster, which VRS and nearest-base mount points need.\n" +
                "It uses the vehicle's GPS position, or the planned home location until the vehicle has a 3D fix.");

            chk_ntripv1.Text = "NTRIP v1.0";
            chk_ntripv1.AutoSize = true;
            chk_ntripv1.Location = new Point(250, 189);
            Add(chk_ntripv1, "chk_ntripv1",
                "Some older casters, such as RTKLIB, don't accept NTRIP v2.0. Tick this to use NTRIP v1.0.");

            chk_tls.Text = "TLS (https)";
            chk_tls.AutoSize = true;
            chk_tls.Location = new Point(340, 189);
            Add(chk_tls, "chk_tls", "Connect with TLS. Port 443 always uses TLS.");

            but_save.Text = "Save";
            but_save.Location = new Point(191, 224);
            but_save.Size = new Size(75, 23);
            but_save.Click += (sender, e) => SaveClicked();
            Add(but_save, "but_save", "Save this caster without connecting");

            but_connect.Text = Strings.Connect;
            but_connect.Location = new Point(272, 224);
            but_connect.Size = new Size(75, 23);
            but_connect.Click += (sender, e) => ConnectClicked();
            Add(but_connect, "but_connect", "Save this caster under its name and connect to it");

            but_cancel.Text = Strings.Cancel;
            but_cancel.Location = new Point(353, 224);
            but_cancel.Size = new Size(75, 23);
            but_cancel.DialogResult = DialogResult.Cancel;
            Add(but_cancel, "but_cancel", null);

            AcceptButton = but_connect;
            CancelButton = but_cancel;

            ResumeLayout(false);
            PerformLayout();
        }

        private void AddLabel(string text, int fieldY, int x = 12)
        {
            Controls.Add(new Label
            {
                Text = text,
                AutoSize = true,
                Location = new Point(x, fieldY + 3),
                TabIndex = tabIndex++
            });
        }

        private void Add(Control control, string name, string tip)
        {
            control.Name = name;
            control.TabIndex = tabIndex++;
            Controls.Add(control);
            if (tip != null)
                toolTip.SetToolTip(control, tip);
        }

        private static bool SameName(string a, string b)
        {
            return NtripCaster.SameName(a, b);
        }

        private NtripCaster SelectedSaved()
        {
            var index = cmb_saved.SelectedIndex - 1;
            return index >= 0 && index < casters.Count ? casters[index] : null;
        }

        /// <summary>
        /// Fill the saved list and select the caster with this name, or "(new caster)" when null.
        /// </summary>
        private void RefreshSavedList(string select)
        {
            cmb_saved.BeginUpdate();
            cmb_saved.Items.Clear();
            cmb_saved.Items.Add(NewCasterItem);
            foreach (var caster in casters)
                cmb_saved.Items.Add(caster.Name);
            cmb_saved.EndUpdate();

            var index = select == null ? -1 : casters.FindIndex(a => SameName(a.Name, select));
            cmb_saved.SelectedIndex = index + 1;
        }

        private void SavedSelectionChanged()
        {
            var caster = SelectedSaved();
            but_delete.Enabled = caster != null;

            ShowCaster(caster ?? new NtripCaster { SendGGA = defaultSendGga, NtripV1 = defaultNtripV1 });
        }

        private void ShowCaster(NtripCaster caster)
        {
            txt_name.Text = caster.Name;
            txt_host.Text = caster.Host;
            txt_port.Text = caster.Port.ToString(CultureInfo.InvariantCulture);
            txt_mount.Text = caster.MountPoint;
            txt_username.Text = caster.Username;
            txt_password.Text = caster.Password;
            chk_sendgga.Checked = caster.SendGGA;
            chk_ntripv1.Checked = caster.NtripV1;
            chk_tls.Checked = caster.UseTls;
        }

        /// <summary>
        /// When a URL has been typed or pasted into the host box, spread it over the fields.
        /// Fields the URL doesn't mention are left as they are.
        /// </summary>
        private void ApplyUrlInHost()
        {
            var text = txt_host.Text.Trim();
            if (text.IndexOf("://", StringComparison.Ordinal) < 0 && text.IndexOfAny(new[] {'@', '/', ':'}) < 0)
                return;

            bool portGiven, schemeGiven;
            var parsed = NtripCaster.Parse(text, out portGiven, out schemeGiven);
            if (parsed == null)
                return;

            txt_host.Text = parsed.Host;
            if (portGiven || schemeGiven)
                txt_port.Text = parsed.Port.ToString(CultureInfo.InvariantCulture);
            if (schemeGiven)
                chk_tls.Checked = parsed.UseTls;
            if (parsed.MountPoint != "")
                txt_mount.Text = parsed.MountPoint;
            if (parsed.Username != "" || parsed.Password != "")
            {
                txt_username.Text = parsed.Username;
                txt_password.Text = parsed.Password;
            }
        }

        /// <summary>
        /// Read and check the fields. Returns null, after saying what's wrong, if they can't be used.
        /// </summary>
        private NtripCaster ReadFields()
        {
            ApplyUrlInHost();

            var caster = new NtripCaster
            {
                Name = txt_name.Text.Trim(),
                Host = txt_host.Text.Trim(),
                MountPoint = txt_mount.Text.Trim().Trim('/'),
                Username = txt_username.Text.Trim(),
                Password = txt_password.Text,
                SendGGA = chk_sendgga.Checked,
                NtripV1 = chk_ntripv1.Checked,
                UseTls = chk_tls.Checked
            };

            if (caster.Host == "")
                return Invalid("Enter the caster's host name or IP address.", txt_host);

            int port;
            if (!int.TryParse(txt_port.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) ||
                port < 1 || port > 65535)
                return Invalid("The port must be a number from 1 to 65535.", txt_port);
            caster.Port = port;

            if (caster.MountPoint == "")
                return Invalid("Enter the mount point to connect to.", txt_mount);

            try
            {
                CommsNTRIP.BuildCasterUri(caster.Host, caster.Port, caster.MountPoint, caster.Username,
                    caster.Password, caster.UseTls);
            }
            catch (ArgumentException ex)
            {
                return Invalid(ex.Message, txt_host);
            }

            if (caster.Name == "")
                caster.Name = caster.DefaultName;

            return caster;
        }

        private NtripCaster Invalid(string message, Control field)
        {
            CustomMessageBox.Show(message, "NTRIP Caster");
            field.Focus();
            return null;
        }

        /// <summary>
        /// Save the caster, replacing a saved one with the same name. Returns false if it couldn't be written.
        /// </summary>
        private bool Store(NtripCaster caster)
        {
            var list = casters.Where(a => !SameName(a.Name, caster.Name)).ToList();
            list.Add(caster);

            try
            {
                NtripCasterStore.Save(list);
            }
            catch (Exception ex)
            {
                log.Error(ex);
                CustomMessageBox.Show(
                    "Couldn't save the caster to " + NtripCasterStore.FileName + "\n" + ex.Message, Strings.ERROR);
                return false;
            }

            casters = NtripCasterStore.Sorted(list);
            RefreshSavedList(caster.Name);
            return true;
        }

        private void SaveClicked()
        {
            var caster = ReadFields();
            if (caster != null)
                Store(caster);
        }

        private void ConnectClicked()
        {
            var caster = ReadFields();
            if (caster == null)
                return;

            // connect even if saving failed; the error has been shown
            Store(caster);

            // NTRIP_url is left to the old URL prompt: its parser can't carry every character a
            // username or password may hold, so it is only read here, for the first open
            Settings.Instance[LastUsedSetting] = caster.Name;

            Caster = caster.Clone();
            DialogResult = DialogResult.OK;
        }

        private void DeleteSelected()
        {
            var caster = SelectedSaved();
            if (caster == null)
                return;

            if (CustomMessageBox.Show("Delete the saved caster \"" + caster.Name + "\"?", "NTRIP Caster",
                    MessageBoxButtons.YesNo) != (int) DialogResult.Yes)
                return;

            var list = casters.Where(a => a != caster).ToList();

            try
            {
                NtripCasterStore.Save(list);
            }
            catch (Exception ex)
            {
                log.Error(ex);
                CustomMessageBox.Show(
                    "Couldn't save the caster list to " + NtripCasterStore.FileName + "\n" + ex.Message,
                    Strings.ERROR);
                return;
            }

            casters = list;
            if (SameName(Settings.Instance[LastUsedSetting], caster.Name))
                Settings.Instance.Remove(LastUsedSetting);

            RefreshSavedList(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                toolTip.Dispose();
            base.Dispose(disposing);
        }
    }
}
