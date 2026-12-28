namespace MissionPlanner.Log
{
    partial class LogIndex
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.dataGridView1 = new System.Windows.Forms.DataGridView();
            this.colImage = new System.Windows.Forms.DataGridViewImageColumn();
            this.colDate = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colDirectory = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colFrame = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colAircraft = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colDuration = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colName = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colSize = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colHome = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colTimeInAir = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colDistTraveled = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.colCamMSG = new System.Windows.Forms.DataGridViewTextBoxColumn();
            this.BUT_changedir = new MissionPlanner.Controls.MyButton();
            this.btnDeleteLog = new MissionPlanner.Controls.MyButton();
            this.lbStats = new MissionPlanner.Controls.MyLabel();
            this.but_defaultlogdir = new MissionPlanner.Controls.MyButton();
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView1)).BeginInit();
            this.SuspendLayout();
            //
            // dataGridView1
            //
            this.dataGridView1.AllowUserToAddRows = false;
            this.dataGridView1.AllowUserToDeleteRows = false;
            this.dataGridView1.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom)
            | System.Windows.Forms.AnchorStyles.Left)
            | System.Windows.Forms.AnchorStyles.Right)));
            this.dataGridView1.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            this.dataGridView1.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] {
            this.colImage,
            this.colDate,
            this.colDirectory,
            this.colFrame,
            this.colAircraft,
            this.colDuration,
            this.colName,
            this.colSize,
            this.colHome,
            this.colTimeInAir,
            this.colDistTraveled,
            this.colCamMSG});
            this.dataGridView1.Location = new System.Drawing.Point(12, 42);
            this.dataGridView1.Name = "dataGridView1";
            this.dataGridView1.ReadOnly = true;
            this.dataGridView1.RowHeadersVisible = false;
            this.dataGridView1.RowTemplate.Height = 150;
            this.dataGridView1.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dataGridView1.Size = new System.Drawing.Size(1153, 460);
            this.dataGridView1.TabIndex = 0;
            this.dataGridView1.CellFormatting += new System.Windows.Forms.DataGridViewCellFormattingEventHandler(this.dataGridView1_CellFormatting);
            this.dataGridView1.SelectionChanged += new System.EventHandler(this.dataGridView1_SelectionChanged);
            //
            // colImage
            //
            this.colImage.DefaultCellStyle.NullValue = null;
            this.colImage.HeaderText = "";
            this.colImage.ImageLayout = System.Windows.Forms.DataGridViewImageCellLayout.Zoom;
            this.colImage.Name = "colImage";
            this.colImage.ReadOnly = true;
            this.colImage.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable;
            this.colImage.Width = 150;
            //
            // colDate
            //
            this.colDate.DefaultCellStyle.Format = "yyyy/MM/dd hh\\:mm";
            this.colDate.HeaderText = "Date";
            this.colDate.Name = "colDate";
            this.colDate.ReadOnly = true;
            //
            // colDirectory
            //
            this.colDirectory.HeaderText = "Directory";
            this.colDirectory.Name = "colDirectory";
            this.colDirectory.ReadOnly = true;
            this.colDirectory.Width = 258;
            //
            // colFrame
            //
            this.colFrame.HeaderText = "Frame";
            this.colFrame.Name = "colFrame";
            this.colFrame.ReadOnly = true;
            this.colFrame.Width = 60;
            //
            // colAircraft
            //
            this.colAircraft.HeaderText = "Aircraft";
            this.colAircraft.Name = "colAircraft";
            this.colAircraft.ReadOnly = true;
            this.colAircraft.Width = 60;
            //
            // colDuration
            //
            this.colDuration.HeaderText = "Duration";
            this.colDuration.Name = "colDuration";
            this.colDuration.ReadOnly = true;
            //
            // colName
            //
            this.colName.HeaderText = "FileName";
            this.colName.Name = "colName";
            this.colName.ReadOnly = true;
            this.colName.Width = 178;
            //
            // colSize
            //
            this.colSize.HeaderText = "Size";
            this.colSize.Name = "colSize";
            this.colSize.ReadOnly = true;
            this.colSize.Width = 60;
            //
            // colHome
            //
            this.colHome.HeaderText = "Home";
            this.colHome.Name = "colHome";
            this.colHome.ReadOnly = true;
            this.colHome.Width = 60;
            //
            // colTimeInAir
            //
            this.colTimeInAir.HeaderText = "TimeInAir, sec";
            this.colTimeInAir.Name = "colTimeInAir";
            this.colTimeInAir.ReadOnly = true;
            this.colTimeInAir.Width = 60;
            //
            // colDistTraveled
            //
            this.colDistTraveled.HeaderText = "DistTraveled, m";
            this.colDistTraveled.Name = "colDistTraveled";
            this.colDistTraveled.ReadOnly = true;
            this.colDistTraveled.Width = 60;
            //
            // colCamMSG
            //
            this.colCamMSG.HeaderText = "CamMSG";
            this.colCamMSG.Name = "colCamMSG";
            this.colCamMSG.ReadOnly = true;
            this.colCamMSG.Width = 60;
            //
            // BUT_changedir
            //
            this.BUT_changedir.AutoSize = true;
            this.BUT_changedir.Location = new System.Drawing.Point(117, 13);
            this.BUT_changedir.Name = "BUT_changedir";
            this.BUT_changedir.Size = new System.Drawing.Size(99, 23);
            this.BUT_changedir.TabIndex = 1;
            this.BUT_changedir.Text = "Custom Directory";
            this.BUT_changedir.TextColorNotEnabled = System.Drawing.Color.FromArgb(((int)(((byte)(64)))), ((int)(((byte)(87)))), ((int)(((byte)(4)))));
            this.BUT_changedir.UseVisualStyleBackColor = true;
            this.BUT_changedir.Click += new System.EventHandler(this.BUT_changedir_Click);
            //
            // btnDeleteLog
            //
            this.btnDeleteLog.Enabled = false;
            this.btnDeleteLog.Location = new System.Drawing.Point(1061, 13);
            this.btnDeleteLog.Name = "btnDeleteLog";
            this.btnDeleteLog.Size = new System.Drawing.Size(104, 23);
            this.btnDeleteLog.TabIndex = 2;
            this.btnDeleteLog.Text = "Delete selected";
            this.btnDeleteLog.TextColorNotEnabled = System.Drawing.Color.FromArgb(((int)(((byte)(64)))), ((int)(((byte)(87)))), ((int)(((byte)(4)))));
            this.btnDeleteLog.UseVisualStyleBackColor = true;
            this.btnDeleteLog.Click += new System.EventHandler(this.btnDeleteLog_Click);
            //
            // lbStats
            //
            this.lbStats.Location = new System.Drawing.Point(683, 12);
            this.lbStats.Name = "lbStats";
            this.lbStats.resize = false;
            this.lbStats.Size = new System.Drawing.Size(372, 23);
            this.lbStats.TabIndex = 3;
            this.lbStats.Text = "Selected: 0";
            //
            // but_defaultlogdir
            //
            this.but_defaultlogdir.AutoSize = true;
            this.but_defaultlogdir.Location = new System.Drawing.Point(12, 13);
            this.but_defaultlogdir.Name = "but_defaultlogdir";
            this.but_defaultlogdir.Size = new System.Drawing.Size(99, 23);
            this.but_defaultlogdir.TabIndex = 4;
            this.but_defaultlogdir.Text = "Default Log Dir";
            this.but_defaultlogdir.TextColorNotEnabled = System.Drawing.Color.FromArgb(((int)(((byte)(64)))), ((int)(((byte)(87)))), ((int)(((byte)(4)))));
            this.but_defaultlogdir.UseVisualStyleBackColor = true;
            this.but_defaultlogdir.Click += new System.EventHandler(this.but_defaultlogdir_Click);
            //
            // LogIndex
            //
            this.ClientSize = new System.Drawing.Size(1177, 514);
            this.Controls.Add(this.but_defaultlogdir);
            this.Controls.Add(this.lbStats);
            this.Controls.Add(this.btnDeleteLog);
            this.Controls.Add(this.BUT_changedir);
            this.Controls.Add(this.dataGridView1);
            this.Name = "LogIndex";
            this.Text = "LogIndex";
            this.Load += new System.EventHandler(this.LogIndex_Load);
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView1)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.DataGridView dataGridView1;
        private System.Windows.Forms.DataGridViewImageColumn colImage;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDate;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDirectory;
        private System.Windows.Forms.DataGridViewTextBoxColumn colFrame;
        private System.Windows.Forms.DataGridViewTextBoxColumn colAircraft;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDuration;
        private System.Windows.Forms.DataGridViewTextBoxColumn colName;
        private System.Windows.Forms.DataGridViewTextBoxColumn colSize;
        private System.Windows.Forms.DataGridViewTextBoxColumn colHome;
        private System.Windows.Forms.DataGridViewTextBoxColumn colTimeInAir;
        private System.Windows.Forms.DataGridViewTextBoxColumn colDistTraveled;
        private System.Windows.Forms.DataGridViewTextBoxColumn colCamMSG;
        private Controls.MyButton BUT_changedir;
        private Controls.MyButton btnDeleteLog;
        private Controls.MyLabel lbStats;
        private Controls.MyButton but_defaultlogdir;
    }
}