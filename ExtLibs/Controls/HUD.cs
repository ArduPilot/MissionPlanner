using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Data;
using System.Text;
using System.Windows.Forms;
using System.IO;
using System.Drawing.Imaging;
using System.Collections;
using System.Threading;
using System.Drawing.Drawing2D;
using log4net;
using OpenTK;
using OpenTK.Graphics;
using OpenTK.Graphics.OpenGL;
using System.Linq;
using System.Runtime.InteropServices;
using MissionPlanner.Utilities;
#if !LIB
using SvgNet.SvgGdi;
#endif
using MathHelper = MissionPlanner.Utilities.MathHelper;
using PixelFormat = OpenTK.Graphics.OpenGL.PixelFormat;
using SkiaSharp.Views.Desktop;
using SkiaSharp;


// Control written by Michael Oborne 2011
// dual opengl and GDI+

namespace MissionPlanner.Controls
{
    public class HUD2 : HUD
    {
        public HUD2() : base()
        {
            started = true;
            opengl = false;
            InitializeComponent();
        }

        private Bitmap bitmap;

        public Bitmap Bitmap
        {
            get
            {
                return bitmap;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            opengl = false;

            // get the bitmap
            var info = CreateBitmap();

            if (info.Width == 0 || info.Height == 0)
                return;

            var data = Bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, Bitmap.PixelFormat);

            // create the surface
            using (var surface = SKSurface.Create(info, data.Scan0, data.Stride))
            {
                // start drawing
                //OnPaintSurface(new SKPaintSurfaceEventArgs(surface, info));

                graphicsObjectGDIP = new SkiaGraphics(surface);
                doPaint();

                surface.Canvas.Flush();
            }

            // write the bitmap to the graphics
            Bitmap.UnlockBits(data);


        }

        private SKImageInfo CreateBitmap()
        {
            var info = new SKImageInfo(Width, Height, SKImageInfo.PlatformColorType, SKAlphaType.Premul);

            if (Bitmap == null || Bitmap.Width != info.Width || Bitmap.Height != info.Height)
            {
                FreeBitmap();

                if (info.Width != 0 && info.Height != 0)
                    bitmap = new Bitmap(info.Width, info.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }

            return info;
        }

        private void FreeBitmap()
        {
            if (Bitmap != null)
            {
                Bitmap.Dispose();
                bitmap = null;
            }
        }

        private void InitializeComponent()
        {
            this.SuspendLayout();
            // 
            // HUD2
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.hudcolor = System.Drawing.Color.LightGray;
            this.Name = "HUD2";
            this.Size = new System.Drawing.Size(466, 354);
            this.VSync = false;
            this.ResumeLayout(false);

        }
    }

    public class HUD : GLControl
    {
        private static readonly ILog log =
            LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        private object paintlock = new object();
        private object streamlock = new object();

        private MemoryStream _streamjpg = new MemoryStream();

        [System.ComponentModel.Browsable(false)]
        [EditorBrowsable(EditorBrowsableState.Never)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public MemoryStream streamjpg
        {
            get
            {
                lock (streamlock)
                {
                    return _streamjpg;
                }
            }
            set
            {
                lock (streamlock)
                {
                    _streamjpg = value;
                }
            }
        }

        private DateTime textureResetDateTime = DateTime.Now;

        /// <summary>
        /// this is to reduce cpu usage
        /// </summary>
        public bool streamjpgenable = false;

        public bool HoldInvalidation = false;

        public bool Russian { get; set; }

        private class character
        {
            public GraphicsPath pth;
            public Bitmap bitmap;
            public int gltextureid;
            public int width;
            public int size;

            // placement in the GL glyph atlas, valid while atlasGen matches the HUD's
            public float u0, v0, u1, v1;
            public int atlasGen;

            // GL image textures: height of the allocated texture and the bgimage version last uploaded
            public int texHeight;
            public int version;
        }

        private Dictionary<int, character> charDict = new Dictionary<int, character>();

        public int huddrawtime = 0;

        [DefaultValue(true)] public bool opengl { get; set; }

        [Browsable(false)] public bool npotSupported { get; private set; }

        public bool SixteenXNine = false;

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayheading { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayspeed { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayalt { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayconninfo { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayxtrack { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayrollpitch { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displaygps { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayicons { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool bgon { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool hudon { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool batteryon { get; set; }
        public bool batteryon2 { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayekf { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayvibe { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayprearm { get; set; }

        /// <summary>
        /// Gets or sets a custom renderer that replaces the default EKF icon.
        /// </summary>
        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public IHudIconRenderer CustomEkfRenderer { get; set; }

        /// <summary>
        /// Gets or sets a custom renderer that replaces the default VIBE icon.
        /// </summary>
        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public IHudIconRenderer CustomVibeRenderer { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayAOASSA { get; set; }

        [System.ComponentModel.Browsable(true), DefaultValue(true)]
        public bool displayCellVoltage { get; set; }

        private static ImageCodecInfo ici = GetImageCodec("image/jpeg");
        private static EncoderParameters eps = new EncoderParameters(1);

        internal bool started = false;

        /// <summary>
        /// Custom paint events that will be called after the default paint.
        /// </summary>
        public event Action<HUD> OnCustomPaint;

        static HUD()
        {
            log.Info("Static HUD ctor");
        }

        public HUD()
        {
            log.Info("Instance HUD ctor");
            opengl =
                displayvibe =
                    displayekf =
                        displayprearm =
                            displayheading =
                                displayspeed =
                                    displayalt =
                                        displayconninfo =
                                            displayxtrack =
                                                displayrollpitch = displaygps = bgon = hudon = batteryon = batteryon2 = true;

            displayAOASSA = false;

            this.Name = "Hud";

            try
            {
                eps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 50L);
                // or whatever other quality value you want
            }
            catch
            {

            }

            objBitmap.MakeTransparent();

            graphicsObject = this;
            graphicsObjectGDIP = new GdiGraphics(Graphics.FromImage(objBitmap));
        }

        protected override void Dispose(bool disposing)
        {
            log.Info("HUD Dispose");

            if (opengl)
            {
                foreach (character texid in _texture)
                {
                    if (texid != null && texid.gltextureid != 0)
                        GL.DeleteTexture(texid.gltextureid);
                }

                this._texture = new character[_texture.Length];

                foreach (character texid in charDict.Values)
                {
                    if (texid.gltextureid != 0)
                        GL.DeleteTexture(texid.gltextureid);
                }

                try
                {
                    DeleteGlResources();
                }
                catch
                {
                }
            }

            foreach (var icon in iconCache.Values)
                icon.Dispose();
            iconCache.Clear();

            base.Dispose(disposing);
        }

        private float _roll = 0;
        private float _navroll = 0;
        private float _pitch = 0;
        private float _navpitch = 0;
        private float _heading = 0;
        private float _targetheading = 0;
        private float _alt = 0;
        private float _targetalt = 0;
        private float _groundspeed = 0;
        private float _airspeed = 0;
        private bool _lowgroundspeed = false;
        private bool _lowairspeed = false;
        private float _targetspeed = 0;
        private float _batterylevel = 0;
        private int _batterycellcount = 0;
        private float _current = 0;
        private float _batteryremaining = 0;
        private float _gpsfix = 0;
        private float _gpshdop = 0;
        private float _gpsfix2 = 0;
        private float _gpshdop2 = 0;
        private float _disttowp = 0;
        private float _groundcourse = 0;
        private float _xtrack_error = 0;
        private float _turnrate = 0;
        private float _verticalspeed = 0;
        private float _linkqualitygcs = 0;
        private DateTime _datetime;
        private string _mode = "Manual";
        private DateTime _modechanged = DateTime.MinValue;
        private int _wpno = 0;

        float _AOA = 0;
        float _SSA = 0;
        float _critAOA = 25;
        float _critSSA = 30;
        float _redSSAp = 90;
        float _yellowSSAp = 60;
        float _greenSSAp = 10;

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float roll
        {
            get { return _roll; }
            set
            {
                if (_roll != value)
                {
                    _roll = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float navroll
        {
            get { return _navroll; }
            set
            {
                if (_navroll != value)
                {
                    _navroll = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float pitch
        {
            get { return _pitch; }
            set
            {
                if (_pitch != value)
                {
                    _pitch = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float navpitch
        {
            get { return _navpitch; }
            set
            {
                if (_navpitch != value)
                {
                    _navpitch = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float heading
        {
            get { return _heading; }
            set
            {
                if (_heading != value)
                {
                    _heading = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float targetheading
        {
            get { return _targetheading; }
            set
            {
                if (_targetheading != value)
                {
                    _targetheading = value;
                    this.Invalidate();
                }
            }
        }

        public string distunit { get; set; } = "";

        public string speedunit { get; set; } = "";

        public string altunit { get; set; } = "";

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float load
        {
            get { return _load; }
            set
            {
                if (_load != value)
                {
                    _load = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float alt
        {
            get { return _alt; }
            set
            {
                if (_alt != value)
                {
                    _alt = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float targetalt
        {
            get { return _targetalt; }
            set
            {
                if (_targetalt != value)
                {
                    _targetalt = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float groundspeed
        {
            get { return _groundspeed; }
            set
            {
                if (_groundspeed != value)
                {
                    _groundspeed = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float airspeed
        {
            get { return _airspeed; }
            set
            {
                if (_airspeed != value)
                {
                    _airspeed = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool lowgroundspeed
        {
            get { return _lowgroundspeed; }
            set
            {
                if (_lowgroundspeed != value)
                {
                    _lowgroundspeed = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool lowairspeed
        {
            get { return _lowairspeed; }
            set
            {
                if (_lowairspeed != value)
                {
                    _lowairspeed = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float targetspeed
        {
            get { return _targetspeed; }
            set
            {
                if (_targetspeed != value)
                {
                    _targetspeed = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float batterylevel
        {
            get { return _batterylevel; }
            set
            {
                if (_batterylevel != value)
                {
                    _batterylevel = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float batterylevel2
        {
            get { return _batterylevel2; }
            set
            {
                if (_batterylevel2 != value)
                {
                    _batterylevel2 = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float batteryremaining2
        {
            get { return _batteryremaining2; }
            set
            {
                if (_batteryremaining2 != value)
                {
                    _batteryremaining2 = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float current2
        {
            get { return _current2; }
            set
            {
                if (_current2 != value)
                {
                    _current2 = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public int batterycellcount
        {
            get { return _batterycellcount; }
            set
            {
                if (_batterycellcount != value)
                {
                    _batterycellcount = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float batteryremaining
        {
            get { return _batteryremaining; }
            set
            {
                if (_batteryremaining != value)
                {
                    _batteryremaining = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float current
        {
            get { return _current; }
            set
            {
                if (_current != value)
                {
                    _current = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float gpsfix
        {
            get { return _gpsfix; }
            set
            {
                if (_gpsfix != value)
                {
                    _gpsfix = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float gpshdop
        {
            get { return _gpshdop; }
            set
            {
                if (_gpshdop != value)
                {
                    _gpshdop = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float gpsfix2
        {
            get { return _gpsfix2; }
            set
            {
                if (_gpsfix2 != value)
                {
                    _gpsfix2 = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float gpshdop2
        {
            get { return _gpshdop2; }
            set
            {
                if (_gpshdop2 != value)
                {
                    _gpshdop2 = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float disttowp
        {
            get { return _disttowp; }
            set
            {
                if (_disttowp != value)
                {
                    _disttowp = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public string mode
        {
            get { return _mode; }
            set
            {
                if (_mode != value)
                {
                    _mode = value;
                    _modechanged = datetime;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public int wpno
        {
            get { return _wpno; }
            set
            {
                if (_wpno != value)
                {
                    _wpno = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float groundcourse
        {
            get { return _groundcourse; }
            set
            {
                if (_groundcourse != value)
                {
                    _groundcourse = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float xtrack_error
        {
            get { return _xtrack_error; }
            set
            {
                if (_xtrack_error != value)
                {
                    _xtrack_error = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float turnrate
        {
            get { return _turnrate; }
            set
            {
                if (_turnrate != value)
                {
                    _turnrate = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float verticalspeed
        {
            get { return _verticalspeed; }
            set
            {
                if (_verticalspeed != Math.Round(value, 1))
                {
                    _verticalspeed = (float) Math.Round(value, 1);
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float linkqualitygcs
        {
            get { return _linkqualitygcs; }
            set
            {
                if (_linkqualitygcs != value)
                {
                    _linkqualitygcs = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public DateTime datetime
        {
            get { return _datetime; }
            set
            {
                if (_datetime.Hour == value.Hour && _datetime.Minute == value.Minute &&
                    _datetime.Second == value.Second)
                    return;
                if (_datetime != value)
                {
                    _datetime = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool failsafe { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool safetyactive { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool lowvoltagealert { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool criticalvoltagealert { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool connected { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float groundalt { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool status { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public string message { get; set; } = "";

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public MAVLink.MAV_SEVERITY messageSeverity { get; set; } = MAVLink.MAV_SEVERITY.EMERGENCY;

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float vibex { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float vibey { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float vibez { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float ekfstatus { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public bool prearmstatus { get; set; }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float AOA
        {
            get { return _AOA; }
            set
            {
                if (_AOA != value)
                {
                    _AOA = value;
                    displayAOASSA = true;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float critAOA
        {
            get { return _critAOA; }
            set
            {
                if (_critAOA != value)
                {
                    _critAOA = value;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float SSA
        {
            get { return _SSA; }
            set
            {
                if (_SSA != value)
                {
                    _SSA = value;
                    displayAOASSA = true;
                    this.Invalidate();
                }
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public float critSSA
        {
            get { return _critSSA; }
            set
            {
                if (_critSSA != value)
                {
                    _critSSA = value;
                    this.Invalidate();
                }
            }
        }

        private bool statuslast = false;
        private DateTime armedtimer = DateTime.MinValue;

        public struct Custom
        {
            //public Point Position;
            //public float FontSize;
            public string Header;

            public System.Reflection.PropertyInfo Item;

            public double GetValue
            {
                get
                {
                    return Convert.ToDouble(Item.GetValue(src, null));
                }
            }

            public static object src { get; set; }
        }

        public Hashtable CustomItems = new Hashtable();

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public Color hudcolor
        {
            get { return this._whitePen.Color; }
            set
            {
                _hudcolor = value;
                this._whitePen = new Pen(value, 2);
            }
        }

        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public Color skyColor1
        {
            get { return _skyColor1; }
            set { _skyColor1 = value; }
        }
        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values")]
        public Color skyColor2
        {
            get { return _skyColor2; }
            set { _skyColor2 = value; }
        }
        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values"), DefaultValue(typeof(Color), "0x9bb824")]
        public Color groundColor1
        {
            get { return _groundColor1; }
            set { _groundColor1 = value; }
        }
        [System.ComponentModel.Browsable(true), System.ComponentModel.Category("Values"), DefaultValue(typeof(Color), "0x414f07")]
        public Color groundColor2
        {
            get { return _groundColor2; }
            set { _groundColor2 = value; }
        }

        private Color _skyColor1 = Color.Blue;
        private Color _skyColor2 = Color.LightBlue;
        private Color _groundColor1 = Color.FromArgb(0x9b, 0xb8, 0x24);
        private Color _groundColor2 = Color.FromArgb(0x41, 0x4f, 0x07);

        private Color _hudcolor = Color.White;
        private Pen _whitePen = new Pen(Color.White, 2);
        private readonly SolidBrush _whiteBrush = new SolidBrush(Color.White);
        private readonly SolidBrush _redBrush = new SolidBrush(Color.Red);
        private readonly SolidBrush _orangeBrush = new SolidBrush(Color.Orange);

        private static readonly SolidBrush SolidBrush = new SolidBrush(Color.FromArgb(0x55, 0xff, 0xff, 0xff));

        private static readonly SolidBrush SlightlyTransparentWhiteBrush =
            new SolidBrush(Color.FromArgb(220, 255, 255, 255));

        private static readonly SolidBrush AltGroundBrush = new SolidBrush(Color.FromArgb(100, Color.BurlyWood));

        private readonly object _bgimagelock = new object();

        public Image bgimage
        {
            set
            {
                lock (this._bgimagelock)
                {
                    try
                    {
                        _bgimage = (Image) value;
                        _bgVersion++;
                    }
                    catch
                    {
                        _bgimage = null;
                    }

                    this.Invalidate();
                }
            }
            get { return _bgimage; }
        }

        private Image _bgimage;

        // move these global as they rarely change - reduce GC
        private Font font = new Font(HUDT.Font, 10);

        public Bitmap objBitmap = new Bitmap(1024, 1024, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        private int count = 0;
        private DateTime countdate = DateTime.Now;
        // the first draw-time window holds the one-off setup of the first frame (0.3 to 2+ s on a
        // software renderer), so it is not used to decide that OpenGL is too slow
        private bool firstDrawWindow = true;
        private HUD graphicsObject;
        internal IGraphics graphicsObjectGDIP;

        // set while doPaint draws straight into the paint Graphics instead of objBitmap (LIB only)
        bool directPaint;

        private DateTime starttime = DateTime.MinValue;

        private System.ComponentModel.ComponentResourceManager resources =
            new System.ComponentModel.ComponentResourceManager(typeof(HUD));



        public override void Refresh()
        {
            if (!ThisReallyVisible())
            {
                //  return;
            }

            if (!Enabled)
                return;
            if (Disposing)
                return;

            //base.Refresh();
            using (Graphics gg = this.CreateGraphics())
            {
                OnPaint(new PaintEventArgs(gg, this.ClientRectangle));
            }
        }

        DateTime lastinvalidate = DateTime.MinValue;

        /// <summary>
        /// Override to prevent offscreen drawing the control - mono mac
        /// </summary>
        public new void Invalidate()
        {
            if (HoldInvalidation)
                return;

            if (!ThisReallyVisible())
            {
                //  return;
            }

            lastinvalidate = DateTime.Now;

            base.Invalidate();
        }

        /// <summary>
        /// this is to fix a mono off screen drawing issue
        /// </summary>
        /// <returns></returns>
        public bool ThisReallyVisible()
        {
            //Control ctl = Control.FromHandle(this.Handle);
            return this.Visible;
        }

        protected override void OnLoad(EventArgs e)
        {
            log.Info("OnLoad Start");

            if (opengl && !DesignMode)
            {
                try
                {

                    OpenTK.Graphics.GraphicsMode test = base.GraphicsMode;
                    // log.Info(test.ToString());
                    log.Info("Vendor: " + GL.GetString(StringName.Vendor));
                    log.Info("Version: " + GL.GetString(StringName.Version));
                    log.Info("Device: " + GL.GetString(StringName.Renderer));
                    //Console.WriteLine("Extensions: " + GL.GetString(StringName.Extensions));

                    int[] viewPort = new int[4];

                    log.Debug("GetInteger");
                    GL.GetInteger(GetPName.Viewport, viewPort);
                    log.Debug("MatrixMode");
                    GL.MatrixMode(MatrixMode.Projection);
                    log.Debug("LoadIdentity");
                    GL.LoadIdentity();
                    log.Debug("Ortho");
                    GL.Ortho(0, Width, Height, 0, -1, 1);
                    log.Debug("MatrixMode");
                    GL.MatrixMode(MatrixMode.Modelview);
                    log.Debug("LoadIdentity");
                    GL.LoadIdentity();

                    log.Debug("PushAttrib");
                    GL.PushAttrib(AttribMask.DepthBufferBit);
                    log.Debug("Disable");
                    GL.Disable(EnableCap.DepthTest);
                    log.Debug("BlendFunc");
                    GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                    log.Debug("Enable");
                    GL.Enable(EnableCap.Blend);

                    string versionString = GL.GetString(StringName.Version);
                    string majorString = versionString.Split(' ')[0];
                    var v = new Version(majorString);
                    npotSupported = v.Major >= 2;
                }
                catch (Exception ex)
                {
                    log.Error("HUD opengl onload 1 ", ex);
                }

                try
                {
                    log.Debug("Hint");
                    GL.Hint(HintTarget.PerspectiveCorrectionHint, HintMode.Nicest);

                    GL.Hint(HintTarget.LineSmoothHint, HintMode.Nicest);
                    GL.Hint(HintTarget.PolygonSmoothHint, HintMode.Nicest);
                    GL.Hint(HintTarget.PointSmoothHint, HintMode.Nicest);

                    GL.Hint(HintTarget.TextureCompressionHint, HintMode.Nicest);
                }
                catch (Exception ex)
                {
                    log.Error("HUD opengl onload 2 ", ex);
                }

                try
                {
                    log.Debug("Enable");
                    GL.Enable(EnableCap.LineSmooth);
                    GL.Enable(EnableCap.PointSmooth);
                    GL.Disable(EnableCap.PolygonSmooth);

                }
                catch (Exception ex)
                {
                    log.Error("HUD opengl onload 3 ", ex);
                }
            }

            log.Info("OnLoad Done");

            started = true;
        }

        public event EventHandler ekfclick;
        public event EventHandler vibeclick;
        public event EventHandler prearmclick;

        Rectangle ekfhitzone = new Rectangle();
        Rectangle vibehitzone = new Rectangle();
        Rectangle prearmhitzone = new Rectangle();

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);

            if (ekfhitzone.IntersectsWith(new Rectangle(e.X, e.Y, 5, 5)))
            {
                if (CustomEkfRenderer != null)
                    try { CustomEkfRenderer.OnClick(); } catch { }
                else if (ekfclick != null)
                    ekfclick(this, null);
            }

            if (vibehitzone.IntersectsWith(new Rectangle(e.X, e.Y, 5, 5)))
            {
                if (CustomVibeRenderer != null)
                    try { CustomVibeRenderer.OnClick(); } catch { }
                else if (vibeclick != null)
                    vibeclick(this, null);
            }

            if (prearmhitzone.IntersectsWith(new Rectangle(e.X, e.Y, 5, 5)) && !status) // Only when not armed
            {
                if (prearmclick != null)
                    prearmclick(this, null);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (ekfhitzone.IntersectsWith(new Rectangle(e.X, e.Y, 5, 5)))
            {
                if (CustomEkfRenderer == null || CustomEkfRenderer.ShowHandCursor)
                    Cursor.Current = Cursors.Hand;
            }
            else if (vibehitzone.IntersectsWith(new Rectangle(e.X, e.Y, 5, 5)))
            {
                if (CustomVibeRenderer == null || CustomVibeRenderer.ShowHandCursor)
                    Cursor.Current = Cursors.Hand;
            }
            else if (prearmhitzone.IntersectsWith(new Rectangle(e.X, e.Y, 5, 5)) && !status) // Only when not armed
            {
                Cursor.Current = Cursors.Hand;
            }
            else
            {
                Cursor.Current = DefaultCursor;
            }
        }

        bool inOnPaint = false;
        string otherthread = "";


        protected override void OnPaint(PaintEventArgs e)
        {
            //GL.Enable(EnableCap.AlphaTest)

            // Console.WriteLine("hud paint");

            // Console.WriteLine("hud ms " + (DateTime.Now.Millisecond));

            if (this.DesignMode)
            {
                e.Graphics.Clear(this.BackColor);
                e.Graphics.Flush();
                opengl = false;
                doPaint();
                e.Graphics.DrawImageUnscaled(objBitmap, 0, 0);
                opengl = true;
                return;
            }

            if (!started)
                return;

            if ((DateTime.Now - starttime).TotalMilliseconds < 30 && (_bgimage == null))
            {
                //Console.WriteLine("ms "+(DateTime.Now - starttime).TotalMilliseconds);
                //e.Graphics.DrawImageUnscaled(objBitmap, 0, 0);
                return;
            }

            // force texture reset
            if (textureResetDateTime.Hour != DateTime.Now.Hour)
            {
                textureResetDateTime = DateTime.Now;
                doResize();
            }

            lock (this)
            {

                if (inOnPaint)
                {
                    log.Info("Was in onpaint Hud th:" + System.Threading.Thread.CurrentThread.Name + " in " +
                             otherthread);
                    return;
                }

                otherthread = System.Threading.Thread.CurrentThread.Name;

                inOnPaint = true;

            }

            starttime = DateTime.Now;

            try
            {

                if (opengl)
                {
                    // make this gl window and thread current
                    if (!base.Context.IsCurrent || DateTime.Now.Second % 5 == 0)
                        MakeCurrent();

                    GL.Clear(ClearBufferMask.ColorBufferBit);

                }

#if LIB
                // The Skia WinForms driver paints each window into its own retained surface and only
                // shows it once the paint has finished, so draw straight into it instead of rendering
                // into objBitmap and copying the whole frame. objBitmap is still used while it feeds
                // the MJPEG stream (and for the first frame, which initialises streamjpg).
                var direct = !opengl && !streamjpgenable && streamjpg != null;
                IGraphics buffered = graphicsObjectGDIP;
                if (direct)
                {
                    graphicsObjectGDIP = e.Graphics;
                    directPaint = true;
                }

                try
                {
                    doPaint();
                }
                finally
                {
                    if (direct)
                    {
                        graphicsObjectGDIP = buffered;
                        directPaint = false;
                    }
                }

                if (!opengl && !direct)
#else
                doPaint();

                if (!opengl)
#endif
                {
                    e.Graphics.DrawImageUnscaled(objBitmap, 0, 0);

                    //File.WriteAllText("hud.svg", graphicsObjectGDIP.WriteSVGString());
                }
                else if (opengl)
                {
                    FlushBatch();

                    this.SwapBuffers();

                    // free from this thread
                    Context.MakeCurrent(null);
                }

            }
            catch (Exception ex)
            {
                log.Info(ex.ToString());
            }

            count++;

            huddrawtime += (int) (DateTime.Now - starttime).TotalMilliseconds;

            if (DateTime.Now.Second != countdate.Second)
            {
                countdate = DateTime.Now;
                Console.WriteLine("HUD " + count + " hz drawtime " + (huddrawtime / count) + " gl " + opengl);
                if ((huddrawtime / count) > 1000 && !firstDrawWindow)
                    opengl = false;
                firstDrawWindow = false;

                count = 0;
                huddrawtime = 0;
            }

            lock (this)
            {
                inOnPaint = false;
            }
        }

        void Clear(Color color)
        {
            if (opengl)
            {
                GL.ClearColor(color);

            }
            else
            {
                graphicsObjectGDIP.Clear(color);
            }
        }

        const double rad2deg = (180 / Math.PI);
        const double deg2rad = (1.0 / rad2deg);

        // ---- GL 1.5 batched drawing ----
        // Every GL primitive is written into one interleaved vertex array (position, texcoord, packed colour) and
        // drawn from a streamed VBO (client arrays on a pre-1.5 driver). Consecutive lines of one width and
        // consecutive strings are merged into a single draw call; anything else flushes the pending batch first,
        // so draw order is unchanged.
        [StructLayout(LayoutKind.Sequential)]
        struct GlVertex
        {
            public float X, Y, U, V;
            public uint Color;
        }

        const int GlVertexSize = 20;

        enum GlBatch
        {
            None,
            Lines,
            Text
        }

        GlVertex[] _verts = new GlVertex[2048];
        int _vertCount;
        GlBatch _batch = GlBatch.None;
        float _batchWidth;

        int _vbo;
        int _vboSize;
        bool _vboChecked;
        bool _vboOk;

        const int AtlasSize = 1024;
        int _atlasTex;
        int _atlasGen = 1;
        int _atlasX, _atlasY, _atlasRowH;

        static uint PackColor(Color c)
        {
            return ((uint) c.A << 24) | ((uint) c.B << 16) | ((uint) c.G << 8) | c.R;
        }

        void AddVertex(float x, float y, float u, float v, uint color)
        {
            if (_vertCount == _verts.Length)
                Array.Resize(ref _verts, _verts.Length * 2);

            _verts[_vertCount].X = x;
            _verts[_vertCount].Y = y;
            _verts[_vertCount].U = u;
            _verts[_vertCount].V = v;
            _verts[_vertCount].Color = color;
            _vertCount++;
        }

        void ResetBatch()
        {
            _vertCount = 0;
            _batch = GlBatch.None;
        }

        // start an immediate shape: whatever is pending is drawn first
        void BeginShape()
        {
            FlushBatch();
            _vertCount = 0;
        }

        bool UseVbo()
        {
            if (!_vboChecked)
            {
                _vboChecked = true;
                try
                {
                    var version = GL.GetString(StringName.Version);
                    var parts = version.Split(' ')[0].Split('.');
                    var ver = int.Parse(parts[0]) * 100 + int.Parse(parts[1]);
                    if (ver >= 105)
                    {
                        _vbo = GL.GenBuffer();
                        _vboOk = _vbo != 0;
                    }
                }
                catch (Exception ex)
                {
                    log.Error("HUD vbo", ex);
                }
            }

            return _vboOk;
        }

        // draw the vertices collected so far
        void DrawVerts(PrimitiveType mode, bool textured)
        {
            if (_vertCount == 0)
                return;

            int bytes = _vertCount * GlVertexSize;
            GCHandle pin = default(GCHandle);
            IntPtr basePtr = IntPtr.Zero;

            if (UseVbo())
            {
                GL.BindBuffer(BufferTarget.ArrayBuffer, _vbo);
                if (bytes > _vboSize)
                    _vboSize = Math.Max(bytes, _verts.Length * GlVertexSize);

                // (re)allocating the storage each time orphans the old one, so the driver
                // does not stall on a frame still in flight
                GL.BufferData(BufferTarget.ArrayBuffer, (IntPtr) _vboSize, IntPtr.Zero,
                    BufferUsageHint.StreamDraw);
                GL.BufferSubData(BufferTarget.ArrayBuffer, IntPtr.Zero, (IntPtr) bytes, _verts);
            }
            else
            {
                pin = GCHandle.Alloc(_verts, GCHandleType.Pinned);
                basePtr = pin.AddrOfPinnedObject();
            }

            try
            {
                GL.EnableClientState(ArrayCap.VertexArray);
                GL.VertexPointer(2, VertexPointerType.Float, GlVertexSize, basePtr);
                GL.EnableClientState(ArrayCap.ColorArray);
                GL.ColorPointer(4, ColorPointerType.UnsignedByte, GlVertexSize, IntPtr.Add(basePtr, 16));
                if (textured)
                {
                    GL.EnableClientState(ArrayCap.TextureCoordArray);
                    GL.TexCoordPointer(2, TexCoordPointerType.Float, GlVertexSize, IntPtr.Add(basePtr, 8));
                }

                GL.DrawArrays(mode, 0, _vertCount);

                if (textured)
                    GL.DisableClientState(ArrayCap.TextureCoordArray);
                GL.DisableClientState(ArrayCap.ColorArray);
                GL.DisableClientState(ArrayCap.VertexArray);
            }
            finally
            {
                if (pin.IsAllocated)
                    pin.Free();
                else
                    GL.BindBuffer(BufferTarget.ArrayBuffer, 0);
            }
        }

        // draw the pending line/text batch
        void FlushBatch()
        {
            var batch = _batch;
            _batch = GlBatch.None;

            if (batch == GlBatch.None || _vertCount == 0)
            {
                _vertCount = 0;
                return;
            }

            if (batch == GlBatch.Lines)
            {
                GL.LineWidth(_batchWidth);
                DrawVerts(PrimitiveType.Lines, false);
            }
            else
            {
                GL.Enable(EnableCap.Texture2D);
                GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
                GL.TexEnv(TextureEnvTarget.TextureEnv, TextureEnvParameter.TextureEnvMode,
                    (float) TextureEnvMode.Modulate);
                GL.BindTexture(TextureTarget.Texture2D, _atlasTex);
                DrawVerts(PrimitiveType.Triangles, true);
                GL.BindTexture(TextureTarget.Texture2D, 0);
                GL.Disable(EnableCap.Texture2D);
            }

            _vertCount = 0;
        }

        void DeleteGlResources()
        {
            foreach (var tex in _iconTextures.Values)
            {
                if (tex.gltextureid != 0)
                    GL.DeleteTexture(tex.gltextureid);
            }

            _iconTextures.Clear();

            if (_atlasTex != 0)
                GL.DeleteTexture(_atlasTex);
            _atlasTex = 0;
            _atlasGen++;
            _atlasX = _atlasY = _atlasRowH = 0;

            if (_vbo != 0)
                GL.DeleteBuffer(_vbo);
            _vbo = 0;
            _vboSize = 0;
            _vboChecked = false;
            _vboOk = false;

            ResetBatch();
        }

        public void DrawArc(Pen penn, RectangleF rect, float start, float degrees)
        {
            if (opengl)
            {
                BeginShape();

                uint color = PackColor(penn.Color);

                start = 360 - start;
                start -= 30;

                for (int i = 0; i <= degrees; i++)
                {
                    float x = (float) Math.Sin((start + i) * deg2rad) * rect.Width / 2;
                    float y = (float) Math.Cos((start + i) * deg2rad) * rect.Height / 2;
                    AddVertex(x + rect.X + rect.Width / 2, y + rect.Y + rect.Height / 2, 0, 0, color);
                }

                GL.LineWidth(penn.Width);
                DrawVerts(PrimitiveType.LineStrip, false);
                _vertCount = 0;
            }
            else
            {
                graphicsObjectGDIP.DrawArc(penn, rect, start, degrees);
            }
        }

        public void DrawEllipse(Pen penn, Rectangle rect)
        {
            if (opengl)
            {
                BeginShape();

                uint color = PackColor(penn.Color);

                for (int i = 0; i < 360; i++)
                {
                    float x = (float) Math.Sin(i * deg2rad) * rect.Width / 2;
                    float y = (float) Math.Cos(i * deg2rad) * rect.Height / 2;
                    AddVertex(x + rect.X + rect.Width / 2, y + rect.Y + rect.Height / 2, 0, 0, color);
                }

                GL.LineWidth(penn.Width);
                DrawVerts(PrimitiveType.LineLoop, false);
                _vertCount = 0;
            }
            else
            {
                graphicsObjectGDIP.DrawEllipse(penn, rect);
            }
        }

        public static Bitmap ResizeImage(Image image, int width, int height)
        {
            var destRect = new Rectangle(0, 0, width, height);
            var destImage = new Bitmap(width, height);

            using (var graphics = Graphics.FromImage(destImage))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.CompositingQuality = CompositingQuality.HighSpeed;
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.SmoothingMode = SmoothingMode.HighSpeed;
                graphics.PixelOffsetMode = PixelOffsetMode.HighSpeed;

                using (var wrapMode = new ImageAttributes())
                {
                    wrapMode.ClearOutputChannelColorProfile();
                    wrapMode.SetWrapMode(WrapMode.TileFlipXY);
                    graphics.DrawImage(image, destRect, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, wrapMode);
                }
            }

            return destImage;
        }

        private character[] _texture = new character[2];
        private float _batterylevel2;
        private float _batteryremaining2;
        private float _current2;

        /// <summary>
        /// Draws text on the HUD at the specified screen-pixel coordinates.
        /// </summary>
        public void DrawString(string text, float fontsize, SolidBrush brush, float x, float y)
        {
            drawstring(text, font, fontsize, brush, x, y);
        }

        // HUDT's image getters go through ResourceManager.GetObject, which decodes the PNG resource into a new
        // Bitmap on every call. The HUD asks for its status icons several times a frame, so each icon is decoded
        // once per HUD and kept in a copy made by new Bitmap(Image), which renders into a 32bpp ARGB bitmap,
        // the format DrawImage locks it in
        private readonly Dictionary<string, Bitmap> iconCache = new Dictionary<string, Bitmap>();

        private Bitmap GetIcon(string name)
        {
            Bitmap icon;
            if (!iconCache.TryGetValue(name, out icon))
            {
                using (var loaded = (Image) HUDT.ResourceManager.GetObject(name, HUDT.Culture))
                    icon = new Bitmap(loaded);
                iconCache[name] = icon;
            }

            return icon;
        }

        // texture slot for the video behind the HUD; the other slot and the icon textures are kept apart from
        // it so alternating images never re-allocate each other's texture
        const int BgTextureSlot = 1;

        // bumped for every bgimage set; the video texture is only uploaded when it has moved on
        private int _bgVersion;

        // GL textures of the cached status icons, uploaded once
        private readonly Dictionary<Image, character> _iconTextures = new Dictionary<Image, character>();

        private bool IsCachedIcon(Image img)
        {
            foreach (var icon in iconCache.Values)
            {
                if (ReferenceEquals(icon, img))
                    return true;
            }

            return false;
        }

        // put the image's pixels into tex, creating or re-allocating the GL texture as needed
        private void UploadTexture(character tex, Image img)
        {
            // If the image is already a bitmap and we support NPOT textures then simply use it.
            // Otherwise we have to resize img to be POT.
            Bitmap src = npotSupported && img is Bitmap ? (Bitmap) img : ResizeImage(img, 512, 512);

            try
            {
                if (tex.gltextureid == 0)
                {
                    GL.GenTextures(1, out tex.gltextureid);
                    GL.BindTexture(TextureTarget.Texture2D, tex.gltextureid);

                    GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter,
                        (int) TextureMinFilter.Linear);
                    GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter,
                        (int) TextureMagFilter.Linear);
                    GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS,
                        (int) TextureWrapMode.ClampToEdge);
                    GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT,
                        (int) TextureWrapMode.ClampToEdge);
                }
                else
                {
                    GL.BindTexture(TextureTarget.Texture2D, tex.gltextureid);
                }

                BitmapData data = src.LockBits(new Rectangle(0, 0, src.Width, src.Height),
                    ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    if (tex.width != data.Width || tex.texHeight != data.Height)
                    {
                        GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, data.Width,
                            data.Height, 0, OpenTK.Graphics.OpenGL.PixelFormat.Bgra, PixelType.UnsignedByte,
                            data.Scan0);

                        tex.width = data.Width;
                        tex.texHeight = data.Height;
                    }
                    else
                    {
                        GL.TexSubImage2D(TextureTarget.Texture2D, 0, 0, 0, data.Width, data.Height,
                            OpenTK.Graphics.OpenGL.PixelFormat.Bgra, PixelType.UnsignedByte, data.Scan0);
                    }
                }
                finally
                {
                    src.UnlockBits(data);
                }
            }
            finally
            {
                if (!ReferenceEquals(src, img))
                    src.Dispose();
            }
        }

        public void DrawImage(Image img, int x, int y, int width, int height, int textureno = 0)
        {
            if (opengl)
            {
                if (img == null)
                    return;

                FlushBatch();

                character tex;

                if (textureno == BgTextureSlot)
                {
                    // the video: upload only when bgimage was set since the last upload
                    tex = _texture[textureno] ?? (_texture[textureno] = new character());

                    if (tex.gltextureid == 0 || tex.version != _bgVersion)
                    {
                        UploadTexture(tex, img);
                        tex.version = _bgVersion;
                    }
                }
                else if (IsCachedIcon(img))
                {
                    // a cached icon never changes, so it keeps its own texture
                    if (!_iconTextures.TryGetValue(img, out tex))
                    {
                        tex = new character();
                        UploadTexture(tex, img);
                        _iconTextures[img] = tex;
                    }
                }
                else
                {
                    // anything else may have changed since the last call
                    tex = _texture[textureno] ?? (_texture[textureno] = new character());
                    UploadTexture(tex, img);
                }

                bool polySmoothEnabled = GL.IsEnabled(EnableCap.PolygonSmooth);
                if (polySmoothEnabled)
                    GL.Disable(EnableCap.PolygonSmooth);

                GL.Enable(EnableCap.Texture2D);

                GL.BindTexture(TextureTarget.Texture2D, tex.gltextureid);

                GL.TexEnv(TextureEnvTarget.TextureEnv, TextureEnvParameter.TextureEnvMode,
                    (float) TextureEnvMode.Modulate);

                _vertCount = 0;
                AddVertex(x, y, 0.0f, 0.0f, 0xFFFFFFFF);
                AddVertex(x, y + height, 0.0f, 1.0f, 0xFFFFFFFF);
                AddVertex(x + width, y, 1.0f, 0.0f, 0xFFFFFFFF);
                AddVertex(x + width, y + height, 1.0f, 1.0f, 0xFFFFFFFF);
                DrawVerts(PrimitiveType.TriangleStrip, true);
                _vertCount = 0;

                GL.Disable(EnableCap.Texture2D);

                GL.BindTexture(TextureTarget.Texture2D, 0);

                if (polySmoothEnabled)
                    GL.Enable(EnableCap.PolygonSmooth);
            }
            else
            {
                graphicsObjectGDIP.DrawImage(img, x, y, width, height);
            }
        }

        public void DrawPath(Pen penn, GraphicsPath gp)
        {
            try
            {
                List<PointF> list = new List<PointF>();
                for (int i = 0; i < gp.PointCount; i++)
                {
                    var pnt = gp.PathPoints[i];
                    var type = gp.PathTypes[i];

                    if (type == 0)
                    {
                        if (list.Count != 0)
                            DrawPolygon(penn, list.ToArray());
                        list.Clear();
                        list.Add(pnt);
                    }

                    if (type <= 3)
                        list.Add(pnt);

                    if ((type & 0x80) > 0)
                    {
                        list.Add(pnt);
                        list.Add(list[0]);
                        DrawPolygon(penn, list.ToArray());
                        list.Clear();
                    }
                }
            }
            catch
            {
            }
        }

        public void FillPath(Brush brushh, GraphicsPath gp)
        {
            try
            {
                if (opengl)
                {
                    var list = gp.PathPoints;
                    uint color = PackColor(((SolidBrush) brushh).Color);

                    BeginShape();
                    AddVertex(0, 0, 0, 0, color);
                    foreach (var pnt in list)
                        AddVertex(pnt.X, pnt.Y, 0, 0, color);

                    GL.Enable(EnableCap.StencilTest);
                    GL.Disable(EnableCap.CullFace);
                    GL.ClearStencil(0);

                    GL.ColorMask(false, false, false, false);
                    GL.Clear(ClearBufferMask.StencilBufferBit);
                    GL.DepthMask(false);
                    GL.StencilFunc(StencilFunction.Always, 0, 0xff);
                    GL.StencilOp(StencilOp.Invert, StencilOp.Invert, StencilOp.Invert);

                    DrawVerts(PrimitiveType.TriangleFan, false);

                    GL.ColorMask(true, true, true, true);
                    GL.DepthMask(true);

                    GL.StencilFunc(StencilFunction.Equal, 1, 1);
                    GL.StencilOp(StencilOp.Keep, StencilOp.Keep, StencilOp.Keep);

                    DrawVerts(PrimitiveType.TriangleFan, false);
                    _vertCount = 0;

                    GL.Disable(EnableCap.StencilTest);
                }
                else
                    graphicsObjectGDIP.FillPath(brushh, gp);
            }
            catch
            {
            }
        }

        public void SetClip(Rectangle rect)
        {

        }

        public void ResetClip()
        {

        }

        public void ResetTransform()
        {
            if (opengl)
            {
                FlushBatch();
                GL.LoadIdentity();
            }
            else
            {
                graphicsObjectGDIP.ResetTransform();
            }
        }

        public void RotateTransform(float angle)
        {
            if (opengl)
            {
                FlushBatch();
                GL.Rotate(angle, 0, 0, 1);
            }
            else
            {
                graphicsObjectGDIP.RotateTransform(angle);
            }
        }

        public void TranslateTransform(float x, float y)
        {
            if (opengl)
            {
                FlushBatch();
                GL.Translate(x, y, 0f);
            }
            else
            {
                graphicsObjectGDIP.TranslateTransform(x, y);
            }
        }

        void FillFan(Brush brushh, int count, Func<int, PointF> point)
        {
            BeginShape();
            uint color = PackColor(((SolidBrush) brushh).Color);
            for (int i = 0; i < count; i++)
            {
                var pnt = point(i);
                AddVertex(pnt.X, pnt.Y, 0, 0, color);
            }

            DrawVerts(PrimitiveType.TriangleFan, false);
            _vertCount = 0;
        }

        public void FillPolygon(Brush brushh, Point[] list)
        {
            if (opengl)
            {
                FillFan(brushh, list.Length, i => list[i]);
            }
            else
            {
                graphicsObjectGDIP.FillPolygon(brushh, list);
            }
        }

        public void FillPolygon(Brush brushh, PointF[] list)
        {
            if (opengl)
            {
                FillFan(brushh, list.Length, i => list[i]);
            }
            else
            {
                graphicsObjectGDIP.FillPolygon(brushh, list);
            }
        }

        void DrawLoop(Pen penn, int count, Func<int, PointF> point)
        {
            BeginShape();
            uint color = PackColor(penn.Color);
            for (int i = 0; i < count; i++)
            {
                var pnt = point(i);
                AddVertex(pnt.X, pnt.Y, 0, 0, color);
            }

            GL.LineWidth(penn.Width);
            DrawVerts(PrimitiveType.LineLoop, false);
            _vertCount = 0;
        }

        public void DrawPolygon(Pen penn, Point[] list)
        {
            if (opengl)
            {
                DrawLoop(penn, list.Length, i => list[i]);
            }
            else
            {
                graphicsObjectGDIP.DrawPolygon(penn, list);
            }
        }

        public void DrawPolygon(Pen penn, PointF[] list)
        {
            if (opengl)
            {
                DrawLoop(penn, list.Length, i => list[i]);
            }
            else
            {
                graphicsObjectGDIP.DrawPolygon(penn, list);
            }
        }


        public void FillRectangle(Brush brushh, RectangleF rectf)
        {
            if (opengl)
            {
                float x1 = rectf.X;
                float y1 = rectf.Y;

                float width = rectf.Width;
                float height = rectf.Height;

                uint top, bottom;
                var gradient = brushh as LinearGradientBrush;
                if (gradient != null)
                {
                    top = PackColor(gradient.LinearColors[0]);
                    bottom = PackColor(gradient.LinearColors[1]);
                }
                else
                {
                    top = bottom = PackColor(((SolidBrush) brushh).Color);
                }

                BeginShape();
                AddVertex(x1, y1, 0, 0, top);
                AddVertex(x1 + width, y1, 0, 0, top);
                AddVertex(x1 + width, y1 + height, 0, 0, bottom);
                AddVertex(x1, y1 + height, 0, 0, bottom);
                DrawVerts(PrimitiveType.TriangleFan, false);
                _vertCount = 0;
            }
            else
            {
                graphicsObjectGDIP.FillRectangle(brushh, rectf);
            }
        }

        public void DrawRectangle(Pen penn, RectangleF rect)
        {
            DrawRectangle(penn, rect.X, rect.Y, rect.Width, rect.Height);
        }

        public void DrawRectangle(Pen penn, float x1, float y1, float width, float height)
        {

            if (opengl)
            {
                BeginShape();
                uint color = PackColor(penn.Color);
                AddVertex(x1, y1, 0, 0, color);
                AddVertex(x1 + width, y1, 0, 0, color);
                AddVertex(x1 + width, y1 + height, 0, 0, color);
                AddVertex(x1, y1 + height, 0, 0, color);
                GL.LineWidth(penn.Width);
                DrawVerts(PrimitiveType.LineLoop, false);
                _vertCount = 0;
            }
            else
            {
                graphicsObjectGDIP.DrawRectangle(penn, (float) x1, (float) y1, (float) width, (float) height);
            }
        }

        public void DrawLine(Pen penn, float x1, float y1, float x2, float y2)
        {

            if (opengl)
            {
                // consecutive lines of one width share a draw call
                if (_batch != GlBatch.Lines || _batchWidth != penn.Width)
                {
                    FlushBatch();
                    _batch = GlBatch.Lines;
                    _batchWidth = penn.Width;
                }

                uint color = PackColor(penn.Color);
                AddVertex(x1, y1, 0, 0, color);
                AddVertex(x2, y2, 0, 0, color);
            }
            else
            {
                graphicsObjectGDIP.DrawLine(penn, (float)x1, (float)y1, (float)x2, (float)y2);
            }
        }

        static readonly int[] RollTicks = {-60, -45, -30, -20, -10, 0, 10, 20, 30, 45, 60};
        readonly Point[] _rollNeedle = new Point[3];
        readonly Point[] _arrow = new Point[5];

        private Font _prearmFont;

        private Font GetPrearmFont(float size)
        {
            if (_prearmFont == null || _prearmFont.Size != size)
            {
                _prearmFont?.Dispose();
                _prearmFont = new Font(HUDT.Font, size);
            }

            return _prearmFont;
        }

        private readonly Pen _blackPen = new Pen(Color.Black, 2);
        private readonly Pen _greenPen = new Pen(Color.Green, 2);
        private readonly Pen _redPen = new Pen(Color.Red, 2);
        private readonly Pen _wingsPen = new Pen(Color.FromArgb(200, Color.Red), 4.0f);

        internal void doPaint()
        {
            //Console.WriteLine("hud paint "+DateTime.Now.Millisecond);
            ResetBatch();
            bool isNaN = false;
            try
            {
                if (graphicsObjectGDIP == null || !opengl && !directPaint &&
                    (objBitmap.Width != this.Width || objBitmap.Height != this.Height))
                {
                    objBitmap = new Bitmap(this.Width, this.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    objBitmap.MakeTransparent();
                    graphicsObjectGDIP = new GdiGraphics(Graphics.FromImage(objBitmap));

                    graphicsObjectGDIP.SmoothingMode = SmoothingMode.HighSpeed;
                    graphicsObjectGDIP.InterpolationMode = InterpolationMode.NearestNeighbor;
                    graphicsObjectGDIP.CompositingMode = CompositingMode.SourceOver;
                    graphicsObjectGDIP.CompositingQuality = CompositingQuality.HighSpeed;
                    graphicsObjectGDIP.PixelOffsetMode = PixelOffsetMode.HighSpeed;
                    graphicsObjectGDIP.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SystemDefault;
                }

                graphicsObjectGDIP.InterpolationMode = InterpolationMode.Bilinear;

                try
                {
                    graphicsObject.Clear(Color.Transparent);
                }
                catch
                {
                    // this is the first posible opengl call
                    // in vmware fusion on mac, this fails, so switch back to legacy
                    opengl = false;
                }

                if (_bgimage != null)
                {
                    bgon = false;
                    lock (this._bgimagelock)
                    lock (_bgimage)
                    {
                        try
                        {
                            graphicsObject.DrawImage(_bgimage, 0, 0, this.Width, this.Height, BgTextureSlot);
                        }
                        catch (Exception ex)
                        {
                            log.Error(ex);
                            _bgimage = null;
                        }
                    }

                    if (hudon == false)
                    {
                        return;
                    }
                }
                else
                {
                    bgon = true;
                }

                // localize it
                float _roll = this._roll;

                if (float.IsNaN(_roll) || float.IsNaN(_pitch) || float.IsNaN(_heading))
                {
                    isNaN = true;

                    _roll = 0;
                    _pitch = 0;
                    _heading = 0;
                }

                graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2);

                if (!Russian)
                {
                    // horizon
                    graphicsObject.RotateTransform(-_roll);
                }
                else
                {
                    _roll *= -1;
                }


                int fontsize = this.Height / 30; // = 10
                int fontoffset = fontsize - 10;

                float every5deg = -this.Height / 65;

                float pitchoffset = -_pitch * every5deg;

                int halfwidth = this.Width / 2;
                int halfheight = this.Height / 2;

                this._whiteBrush.Color = this._whitePen.Color;

                // Reset pens
                this._blackPen.Width = 2;
                this._greenPen.Width = 2;
                this._redPen.Width = 2;

                if (!connected)
                {
                    this._whiteBrush.Color = Color.LightGray;
                    this._whitePen.Color = Color.LightGray;
                }
                else
                {
                    this._whitePen.Color = _hudcolor;
                }

                // draw sky
                if (bgon == true)
                {
                    RectangleF bg = new RectangleF(-halfwidth * 2, -halfheight * 2, this.Width * 2,
                        halfheight * 2 + pitchoffset);

                    if (bg.Height != 0)
                    {
                        using (LinearGradientBrush linearBrush = new LinearGradientBrush(
                            bg, _skyColor1, _skyColor2, LinearGradientMode.Vertical))
                        {
                            graphicsObject.FillRectangle(linearBrush, bg);
                        }
                    }
                    // draw ground

                    bg = new RectangleF(-halfwidth * 2, pitchoffset, this.Width * 2, halfheight * 2 - pitchoffset);

                    if (bg.Height != 0)
                    {
                        using (
                            LinearGradientBrush linearBrush = new LinearGradientBrush(
                                bg, _groundColor1, _groundColor2,
                                LinearGradientMode.Vertical))
                        {
                            graphicsObject.FillRectangle(linearBrush, bg);
                        }
                    }

                    //draw centerline
                    graphicsObject.DrawLine(this._whitePen, -halfwidth * 2, pitchoffset + 0, halfwidth * 2,
                        pitchoffset + 0);
                }

                graphicsObject.ResetTransform();

                if (displayrollpitch)
                {
                    graphicsObject.SetClip(new Rectangle(0, this.Height / 14, this.Width,
                        this.Height - this.Height / 14));

                    graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2);

                    graphicsObject.RotateTransform(-_roll);

                    //draw pitch

                    int lengthshort = this.Width / 14;
                    int lengthlong = this.Width / 10;

                    for (int a = -90; a <= 90; a += 5)
                    {
                        // limit to 40 degrees
                        if (a >= _pitch - 29 && a <= _pitch + 20)
                        {
                            if (a % 10 == 0)
                            {
                                if (a == 0)
                                {
                                    graphicsObject.DrawLine(this._greenPen, this.Width / 2 - lengthlong - halfwidth,
                                        pitchoffset + a * every5deg, this.Width / 2 + lengthlong - halfwidth,
                                        pitchoffset + a * every5deg);
                                }
                                else
                                {
                                    graphicsObject.DrawLine(this._whitePen, this.Width / 2 - lengthlong - halfwidth,
                                        pitchoffset + a * every5deg, this.Width / 2 + lengthlong - halfwidth,
                                        pitchoffset + a * every5deg);
                                }

                                drawstring(a.ToString(), font, fontsize + 2, _whiteBrush,
                                    this.Width / 2 - lengthlong - 30 - halfwidth - (int) (fontoffset * 1.7),
                                    pitchoffset + a * every5deg - 8 - fontoffset);
                            }
                            else
                            {
                                graphicsObject.DrawLine(this._whitePen, this.Width / 2 - lengthshort - halfwidth,
                                    pitchoffset + a * every5deg, this.Width / 2 + lengthshort - halfwidth,
                                    pitchoffset + a * every5deg);
                                //drawstring(e,a.ToString(), new Font("Arial", 10), whiteBrush, this.Width / 2 - lengthshort - 20 - halfwidth, this.Height / 2 + pitchoffset + a * every5deg - 8);
                            }
                        }
                    }

                    graphicsObject.ResetTransform();

                    // draw roll ind needle

                    graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2);

                    lengthlong = this.Height / 66;

                    int extra = (int) (this.Height / 15.0 * 4.9f);

                    int lengthlongex = lengthlong + 2;

                    var pointlist = _rollNeedle;
                    pointlist[0] = new Point(0, -lengthlongex * 2 - extra);
                    pointlist[1] = new Point(-lengthlongex, -lengthlongex - extra);
                    pointlist[2] = new Point(lengthlongex, -lengthlongex - extra);

                    this._redPen.Width = 2;

                    if (Math.Abs(_roll) > 45)
                    {
                        this._redPen.Width = 4;
                    }

                    graphicsObject.DrawPolygon(this._redPen, pointlist);

                    this._redPen.Width = 2;

                    var array = RollTicks;

                    foreach (int a in array)
                    {
                        graphicsObject.ResetTransform();
                        graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2);
                        graphicsObject.RotateTransform(a - _roll);
                        drawstring(String.Format("{0,2}", Math.Abs(a)), font, fontsize, _whiteBrush,
                            0 - 6 - fontoffset, -lengthlong * 8 - extra);
                        graphicsObject.DrawLine(this._whitePen, 0, -lengthlong * 3 - extra, 0,
                            -lengthlong * 3 - extra - lengthlong);
                    }

                    graphicsObject.ResetTransform();
                    graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2);

                    // draw roll ind
                    RectangleF arcrect = new RectangleF(-lengthlong * 3 - extra, -lengthlong * 3 - extra,
                        (extra + lengthlong * 3) * 2f, (extra + lengthlong * 3) * 2f);

                    //DrawRectangle(Pens.Beige, arcrect);

                    graphicsObject.DrawArc(this._whitePen, arcrect, 180 + 30 + -_roll, 120); // 120

                    graphicsObject.ResetTransform();

                    //draw centre / current att

                    graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2); //  +this.Height / 14);

                    // plane wings
                    if (Russian)
                        graphicsObject.RotateTransform(-_roll);

                    Rectangle centercircle = new Rectangle(-halfwidth / 2, -halfwidth / 2, halfwidth, halfwidth);

                    //  graphicsObject.DrawEllipse(redPen, centercircle);
                    var redtemp = _wingsPen;
                    {
                        // left
                        graphicsObject.DrawLine(redtemp, centercircle.Left - halfwidth / 5, 0, centercircle.Left, 0);
                        // right
                        graphicsObject.DrawLine(redtemp, centercircle.Right, 0, centercircle.Right + halfwidth / 5, 0);
                        // center point
                        graphicsObject.DrawLine(redtemp, 0 - 1, 0, centercircle.Right - halfwidth / 3,
                            0 + halfheight / 10);
                        graphicsObject.DrawLine(redtemp, 0 + 1, 0, centercircle.Left + halfwidth / 3,
                            0 + halfheight / 10);
                    }
                }

                // Flight Path vector
                if (displayAOASSA)
                {
                    graphicsObject.DrawEllipse(this._redPen,
                        new Rectangle((int) (-halfwidth / 40 - _SSA * every5deg),
                            (int) (-halfwidth / 40 - _AOA * every5deg), halfwidth / 20, halfwidth / 20));
                    graphicsObject.DrawLine(this._redPen, -halfwidth / 20 - _SSA * every5deg, 0 - _AOA * every5deg,
                        -halfwidth / 40 - _SSA * every5deg, 0 - _AOA * every5deg);
                    graphicsObject.DrawLine(this._redPen, halfwidth / 20 - _SSA * every5deg, 0 - _AOA * every5deg,
                        halfwidth / 40 - _SSA * every5deg, 0 - _AOA * every5deg);
                    graphicsObject.DrawLine(this._redPen, 0 - _SSA * every5deg, -halfwidth / 20 - _AOA * every5deg,
                        0 - _SSA * every5deg, -halfwidth / 40 - _AOA * every5deg);

                }

                //draw heading ind
                Rectangle headbg = new Rectangle(0, 0, this.Width - 0, this.Height / 14);

                graphicsObject.ResetTransform();
                graphicsObject.ResetClip();

                if (displayheading)
                {
                    graphicsObject.DrawRectangle(this._blackPen, headbg);


                    graphicsObject.FillRectangle(SolidBrush, headbg);

                    // center
                    //   graphicsObject.DrawLine(redPen, headbg.Width / 2, headbg.Bottom, headbg.Width / 2, headbg.Top);

                    //bottom line
                    graphicsObject.DrawLine(this._whitePen, headbg.Left + 5, headbg.Bottom - 5, headbg.Width - 5,
                        headbg.Bottom - 5);

                    float space = (headbg.Width - 10) / 120.0f;
                    int start = (int) Math.Round((_heading - 60), 1);

                    // draw for outside the 60 deg
                    if (_targetheading < start)
                    {
                        this._greenPen.Width = 6;
                        graphicsObject.DrawLine(this._greenPen, headbg.Left + 5 + space * 0, headbg.Bottom,
                            headbg.Left + 5 + space * (0), headbg.Top);
                    }

                    if (_targetheading > _heading + 60)
                    {
                        this._greenPen.Width = 6;
                        graphicsObject.DrawLine(this._greenPen, headbg.Left + 5 + space * 60, headbg.Bottom,
                            headbg.Left + 5 + space * (60), headbg.Top);
                    }

                    for (int a = start; a <= _heading + 60; a += 1)
                    {
                        // nothing is drawn for a degree that is not a mark, the target or the ground course
                        if ((int) a % 5 != 0 && ((int) (a + 360) % 360) != (int) _targetheading &&
                            ((int) (a + 360) % 360) != (int) _groundcourse)
                            continue;

                        // target heading
                        if (((int) (a + 360) % 360) == (int) _targetheading)
                        {
                            this._greenPen.Width = 6;
                            graphicsObject.DrawLine(this._greenPen, headbg.Left + 5 + space * (a - start),
                                headbg.Bottom, headbg.Left + 5 + space * (a - start), headbg.Top);
                        }

                        if (((int) (a + 360) % 360) == (int) _groundcourse)
                        {
                            this._blackPen.Width = 6;
                            graphicsObject.DrawLine(this._blackPen, headbg.Left + 5 + space * (a - start),
                                headbg.Bottom, headbg.Left + 5 + space * (a - start), headbg.Top);
                            this._blackPen.Width = 2;
                        }

                        if ((int) a % 15 == 0)
                        {
                            //Console.WriteLine(a + " " + Math.Round(a, 1, MidpointRounding.AwayFromZero));
                            //Console.WriteLine(space +" " + a +" "+ (headbg.Left + 5 + space * (a - start)));
                            graphicsObject.DrawLine(this._whitePen, headbg.Left + 5 + space * (a - start),
                                headbg.Bottom - 5, headbg.Left + 5 + space * (a - start), headbg.Bottom - 10);
                            int disp = (int) a;
                            if (disp < 0)
                                disp += 360;
                            disp = disp % 360;
                            if (disp == 0)
                            {
                                drawstring(HUDT.N.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 45)
                            {
                                drawstring(HUDT.NE.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 90)
                            {
                                drawstring(HUDT.E.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 135)
                            {
                                drawstring(HUDT.SE.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 180)
                            {
                                drawstring(HUDT.S.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 225)
                            {
                                drawstring(HUDT.SW.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 270)
                            {
                                drawstring(HUDT.W.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else if (disp == 315)
                            {
                                drawstring(HUDT.NW.PadLeft(2), font, fontsize + 4, _whiteBrush,
                                    headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                            else
                            {
                                drawstring(String.Format("{0,3}", (int) (disp % 360)), font, fontsize,
                                    _whiteBrush, headbg.Left - 5 + space * (a - start) - fontoffset,
                                    headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                            }
                        }
                        else if ((int) a % 5 == 0)
                        {
                            graphicsObject.DrawLine(this._whitePen, headbg.Left + 5 + space * (a - start),
                                headbg.Bottom - 5, headbg.Left + 5 + space * (a - start), headbg.Bottom - 10);
                        }
                    }

                    RectangleF rect = new RectangleF(headbg.Width / 2 - (fontsize * 2.4f) / 2, 0, (fontsize * 2.4f),
                        headbg.Height);

                    //DrawRectangle(whitePen, rect);
                    FillRectangle(SlightlyTransparentWhiteBrush, rect);

                    if (Math.Abs(_heading - _targetheading) < 4)
                    {
                        drawstring(String.Format("{0,3}", (int) (heading % 360)), font, fontsize,
                            _whiteBrush, headbg.Width / 2 - (fontsize * 1f),
                            headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                    }
                    else
                    {
                        drawstring(String.Format("{0,3}", (int) (heading % 360)), font, fontsize,
                            _whiteBrush, headbg.Width / 2 - (fontsize * 1f),
                            headbg.Bottom - 24 - (int) (fontoffset * 1.7));
                    }

                }
                //                Console.WriteLine("HUD 0 " + (DateTime.Now - starttime).TotalMilliseconds + " " + DateTime.Now.Millisecond);

                // xtrack error
                // center

                if (displayxtrack)
                {
                    float xtspace = this.Width / 10.0f / 3.0f;
                    int pad = 10;

                    float myxtrack_error = _xtrack_error;

                    myxtrack_error = Math.Min(myxtrack_error, 40);
                    myxtrack_error = Math.Max(myxtrack_error, -40);

                    //  xtrack - distance scale - space
                    float loc = myxtrack_error / 20.0f * xtspace;

                    // current xtrack
                    if (Math.Abs(myxtrack_error) == 40)
                    {
                        this._greenPen.Color = Color.FromArgb(128, this._greenPen.Color);
                    }

                    graphicsObject.DrawLine(this._greenPen, this.Width / 10 + loc, headbg.Bottom + 5,
                        this.Width / 10 + loc, headbg.Bottom + this.Height / 10);

                    this._greenPen.Color = Color.FromArgb(255, this._greenPen.Color);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10, headbg.Bottom + 5, this.Width / 10,
                        headbg.Bottom + this.Height / 10);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 - xtspace, headbg.Bottom + 5 + pad,
                        this.Width / 10 - xtspace, headbg.Bottom + this.Height / 10 - pad);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 - xtspace * 2, headbg.Bottom + 5 + pad,
                        this.Width / 10 - xtspace * 2, headbg.Bottom + this.Height / 10 - pad);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 + xtspace, headbg.Bottom + 5 + pad,
                        this.Width / 10 + xtspace, headbg.Bottom + this.Height / 10 - pad);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 + xtspace * 2, headbg.Bottom + 5 + pad,
                        this.Width / 10 + xtspace * 2, headbg.Bottom + this.Height / 10 - pad);

                    // rate of turn

                    this._whitePen.Width = 4;
                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 - xtspace * 2 - xtspace / 2,
                        headbg.Bottom + this.Height / 10 + 10, this.Width / 10 - xtspace * 2 - xtspace / 2 + xtspace,
                        headbg.Bottom + this.Height / 10 + 10);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 - xtspace * 0 - xtspace / 2,
                        headbg.Bottom + this.Height / 10 + 10, this.Width / 10 - xtspace * 0 - xtspace / 2 + xtspace,
                        headbg.Bottom + this.Height / 10 + 10);

                    graphicsObject.DrawLine(this._whitePen, this.Width / 10 + xtspace * 2 - xtspace / 2,
                        headbg.Bottom + this.Height / 10 + 10, this.Width / 10 + xtspace * 2 - xtspace / 2 + xtspace,
                        headbg.Bottom + this.Height / 10 + 10);

                    float myturnrate = _turnrate;
                    float trwidth = (this.Width / 10 + xtspace * 2 - xtspace / 2) -
                                    (this.Width / 10 - xtspace * 2 - xtspace / 2);

                    float range = 12;

                    myturnrate = Math.Min(myturnrate, range / 2);
                    myturnrate = Math.Max(myturnrate, (range / 2) * -1.0f);

                    loc = myturnrate / range * trwidth;

                    this._greenPen.Width = 4;

                    if (Math.Abs(myturnrate) == (range / 2))
                    {
                        this._greenPen.Color = Color.FromArgb(128, this._greenPen.Color);
                    }

                    graphicsObject.DrawLine(this._greenPen, this.Width / 10 + loc - xtspace / 2,
                        headbg.Bottom + this.Height / 10 + 10 + 3, this.Width / 10 + loc + xtspace / 2,
                        headbg.Bottom + this.Height / 10 + 10 + 3);
                    graphicsObject.DrawLine(this._greenPen, this.Width / 10 + loc,
                        headbg.Bottom + this.Height / 10 + 10 + 3, this.Width / 10 + loc,
                        headbg.Bottom + this.Height / 10 + 10 + 10);

                    this._greenPen.Color = Color.FromArgb(255, this._greenPen.Color);

                    this._whitePen.Width = 2;
                }

                // left scroller
                Rectangle scrollbg = new Rectangle(0, halfheight - halfheight / 2, this.Width / 10, this.Height / 2);

                if (displayspeed)
                {
                    graphicsObject.DrawRectangle(this._whitePen, scrollbg);

                    graphicsObject.FillRectangle(SolidBrush, scrollbg);

                    var arrow = _arrow;

                    arrow[0] = new Point(0, -10);
                    arrow[1] = new Point(scrollbg.Width - 10, -10);
                    arrow[2] = new Point(scrollbg.Width - 5, 0);
                    arrow[3] = new Point(scrollbg.Width - 10, 10);
                    arrow[4] = new Point(0, 10);

                    graphicsObject.TranslateTransform(0, this.Height / 2);

                    float viewrange = 26;

                    float speed = _airspeed;
                    if (speed == 0)
                        speed = _groundspeed;

                    float space = (scrollbg.Height) / viewrange;
                    float start = (long) (speed - viewrange / 2);

                    if (start > _targetspeed)
                    {
                        this._greenPen.Color = Color.FromArgb(128, this._greenPen.Color);
                        this._greenPen.Width = 6;
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left, scrollbg.Top,
                            scrollbg.Left + scrollbg.Width, scrollbg.Top);
                        this._greenPen.Color = Color.FromArgb(255, this._greenPen.Color);
                    }

                    if ((speed + viewrange / 2) < _targetspeed)
                    {
                        this._greenPen.Color = Color.FromArgb(128, this._greenPen.Color);
                        this._greenPen.Width = 6;
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left, scrollbg.Top - space * viewrange,
                            scrollbg.Left + scrollbg.Width, scrollbg.Top - space * viewrange);
                        this._greenPen.Color = Color.FromArgb(255, this._greenPen.Color);
                    }

                    long end = (long) (speed + viewrange / 2);
                    for (long a = (long) start; a <= end; a += 1)
                    {
                        if (a == (long) _targetspeed && _targetspeed != 0)
                        {
                            this._greenPen.Width = 6;
                            graphicsObject.DrawLine(this._greenPen, scrollbg.Left, scrollbg.Top - space * (a - start),
                                scrollbg.Left + scrollbg.Width, scrollbg.Top - space * (a - start));
                        }

                        if (a % 5 == 0)
                        {
                            //Console.WriteLine(a + " " + scrollbg.Right + " " + (scrollbg.Top - space * (a - start)) + " " + (scrollbg.Right - 20) + " " + (scrollbg.Top - space * (a - start)));
                            graphicsObject.DrawLine(this._whitePen, scrollbg.Right, scrollbg.Top - space * (a - start),
                                scrollbg.Right - 10, scrollbg.Top - space * (a - start));
                            drawstring(String.Format("{0,5}", a), font, fontsize, _whiteBrush, 0,
                                (float) (scrollbg.Top - space * (a - start) - 6 - fontoffset));
                        }
                    }

                    graphicsObject.DrawPolygon(this._blackPen, arrow);
                    graphicsObject.FillPolygon(Brushes.Black, arrow);
                    drawstring((speed).ToString("0") + speedunit, font, 10, (SolidBrush) Brushes.AliceBlue, 0, -9);

                    graphicsObject.ResetTransform();

                    // extra text data

                    if (_lowairspeed)
                    {
                        drawstring(HUDT.AS + _airspeed.ToString("0.0") + speedunit, font, fontsize,
                            (SolidBrush) Brushes.Red, 1, scrollbg.Bottom + 5);
                    }
                    else
                    {
                        drawstring(HUDT.AS + _airspeed.ToString("0.0") + speedunit, font, fontsize, _whiteBrush, 1,
                            scrollbg.Bottom + 5);
                    }

                    if (_lowgroundspeed)
                    {
                        drawstring(HUDT.GS + _groundspeed.ToString("0.0") + speedunit, font, fontsize,
                            (SolidBrush) Brushes.Red, 1, scrollbg.Bottom + fontsize + 2 + 10);
                    }
                    else
                    {
                        drawstring(HUDT.GS + _groundspeed.ToString("0.0") + speedunit, font, fontsize, _whiteBrush,
                            1, scrollbg.Bottom + fontsize + 2 + 10);
                    }
                }

                //drawstring(e,, new Font("Arial", fontsize + 2), whiteBrush, 1, scrollbg.Bottom + fontsize + 2 + 10);

                // right scroller
                scrollbg = new Rectangle(this.Width - this.Width / 10, halfheight - halfheight / 2, this.Width / 10,
                    this.Height / 2);

                if (displayalt)
                {
                    graphicsObject.DrawRectangle(this._whitePen, scrollbg);

                    graphicsObject.FillRectangle(SolidBrush, scrollbg);

                    var arrow = _arrow;

                    arrow[0] = new Point(0, -10);
                    arrow[1] = new Point(scrollbg.Width - 10, -10);
                    arrow[2] = new Point(scrollbg.Width - 5, 0);
                    arrow[3] = new Point(scrollbg.Width - 10, 10);
                    arrow[4] = new Point(0, 10);

                    graphicsObject.TranslateTransform(0, this.Height / 2);

                    int viewrange = 26;

                    float space = (scrollbg.Height) / (float) viewrange;
                    long start = ((int) _alt - viewrange / 2);

                    if (start > _targetalt)
                    {
                        this._greenPen.Color = Color.FromArgb(128, this._greenPen.Color);
                        this._greenPen.Width = 6;
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left, scrollbg.Top,
                            scrollbg.Left + scrollbg.Width, scrollbg.Top);
                        this._greenPen.Color = Color.FromArgb(255, this._greenPen.Color);
                    }

                    if ((_alt + viewrange / 2) < _targetalt)
                    {
                        this._greenPen.Color = Color.FromArgb(128, this._greenPen.Color);
                        this._greenPen.Width = 6;
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left, scrollbg.Top - space * viewrange,
                            scrollbg.Left + scrollbg.Width, scrollbg.Top - space * viewrange);
                        this._greenPen.Color = Color.FromArgb(255, this._greenPen.Color);
                    }

                    bool ground = false;

                    for (long a = start; a <= (_alt + viewrange / 2); a += 1)
                    {
                        if (a == Math.Round(_targetalt) && _targetalt != 0)
                        {
                            this._greenPen.Width = 6;
                            graphicsObject.DrawLine(this._greenPen, scrollbg.Left, scrollbg.Top - space * (a - start),
                                scrollbg.Left + scrollbg.Width, scrollbg.Top - space * (a - start));
                        }


                        // ground doesn't appear if we are not in view or below ground level.
                        // home is 0 on the relative altitude tape; groundalt (HomeAlt) is the home altitude ASL,
                        // so it only tells whether home is set
                        if (a == 0 && groundalt != 0 && ground == false)
                        {
                            graphicsObject.FillRectangle(AltGroundBrush,
                                new RectangleF(scrollbg.Left, scrollbg.Top - space * (a - start), scrollbg.Width,
                                    (space * (a - start))));
                        }

                        if (a % 5 == 0)
                        {
                            //Console.WriteLine(a + " " + scrollbg.Left + " " + (scrollbg.Top - space * (a - start)) + " " + (scrollbg.Left + 20) + " " + (scrollbg.Top - space * (a - start)));
                            graphicsObject.DrawLine(this._whitePen, scrollbg.Left, scrollbg.Top - space * (a - start),
                                scrollbg.Left + 10, scrollbg.Top - space * (a - start));
                            drawstring(String.Format("{0,5}", a), font, fontsize, _whiteBrush,
                                scrollbg.Left + 0 + (int) (0 * fontoffset),
                                scrollbg.Top - space * (a - start) - 6 - fontoffset);
                        }

                    }

                    this._greenPen.Width = 4;

                    // vsi

                    graphicsObject.ResetTransform();

                    PointF[] poly = new PointF[4];

                    poly[0] = new PointF(scrollbg.Left, scrollbg.Top);
                    poly[1] = new PointF(scrollbg.Left - scrollbg.Width / 4, scrollbg.Top + scrollbg.Width / 4);
                    poly[2] = new PointF(scrollbg.Left - scrollbg.Width / 4, scrollbg.Bottom - scrollbg.Width / 4);
                    poly[3] = new PointF(scrollbg.Left, scrollbg.Bottom);

                    //verticalspeed

                    viewrange = 12;

                    _verticalspeed = Math.Min(viewrange / 2, _verticalspeed);
                    _verticalspeed = Math.Max(viewrange / -2, _verticalspeed);

                    float scaledvalue = _verticalspeed / -viewrange * (scrollbg.Bottom - scrollbg.Top);

                    float linespace = (float) 1 / -viewrange * (scrollbg.Bottom - scrollbg.Top);

                    PointF[] polyn = new PointF[4];

                    polyn[0] = new PointF(scrollbg.Left, scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2);
                    polyn[1] = new PointF(scrollbg.Left - scrollbg.Width / 4,
                        scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2);
                    polyn[2] = polyn[1];
                    float peak = 0;
                    if (scaledvalue > 0)
                    {
                        peak = -scrollbg.Width / 4;
                        if (scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2 + scaledvalue + peak <
                            scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2)
                            peak = -scaledvalue;
                    }
                    else if (scaledvalue < 0)
                    {
                        peak = +scrollbg.Width / 4;
                        if (scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2 + scaledvalue + peak >
                            scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2)
                            peak = -scaledvalue;
                    }

                    polyn[2] = new PointF(scrollbg.Left - scrollbg.Width / 4,
                        scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2 + scaledvalue + peak);
                    polyn[3] = new PointF(scrollbg.Left,
                        scrollbg.Top + (scrollbg.Bottom - scrollbg.Top) / 2 + scaledvalue);

                    //graphicsObject.DrawPolygon(redPen, poly);
                    graphicsObject.FillPolygon(Brushes.Blue, polyn);

                    // draw outsidebox
                    graphicsObject.DrawPolygon(this._whitePen, poly);

                    for (int a = 1; a < viewrange; a++)
                    {
                        graphicsObject.DrawLine(this._whitePen, scrollbg.Left - scrollbg.Width / 4,
                            scrollbg.Top - linespace * a, scrollbg.Left - scrollbg.Width / 8,
                            scrollbg.Top - linespace * a);
                    }

                    // draw arrow and text

                    graphicsObject.ResetTransform();
                    graphicsObject.TranslateTransform(this.Width, this.Height / 2);
                    graphicsObject.RotateTransform(180);

                    graphicsObject.DrawPolygon(this._blackPen, arrow);
                    graphicsObject.FillPolygon(Brushes.Black, arrow);
                    graphicsObject.ResetTransform();
                    graphicsObject.TranslateTransform(0, this.Height / 2);

                    drawstring(((int) _alt).ToString("0 ") + altunit, font, 10, (SolidBrush) Brushes.AliceBlue,
                        scrollbg.Left + 10, -9);
                    graphicsObject.ResetTransform();

                    // mode and wp dist and wp
                    if (_modechanged.AddSeconds(2) > datetime)
                    {
                        drawstring(_mode, font, fontsize, _redBrush, scrollbg.Left - 30,
                            scrollbg.Bottom + 5);
                    }
                    else
                    {
                        drawstring(_mode, font, fontsize, _whiteBrush, scrollbg.Left - 30,
                            scrollbg.Bottom + 5);
                    }

                    var newdist = _disttowp;
                    var newdistunit = distunit;
                    if (newdist >= 1000)
                    {
                        if (distunit == "m")
                        {
                            newdistunit = "k";
                            newdist = (float)Math.Round(newdist / 1000.0, 1);
                        }
                        else
                        {
                            newdistunit = "mi";
                            newdist = (float)Math.Round(newdist / 5280.0, 1);
                        }
                    }
                    else
                    {
                        newdist = (int) newdist;
                    }

                    drawstring(newdist + newdistunit + ">" + _wpno, font, fontsize, _whiteBrush,
                        scrollbg.Left - 30, scrollbg.Bottom + fontsize + 2 + 10);
                }

                if (displayconninfo)
                {
                    if (_linkqualitygcs > 80)
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left - 5,
                        scrollbg.Top - (int) (fontsize * 2.2) - 2 - 20, scrollbg.Left - 5,
                        scrollbg.Top - (int) (fontsize) - 2 - 20);
                    if (_linkqualitygcs > 50)
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left - 10,
                            scrollbg.Top - (int) (fontsize * 2.2) - 2 - 15, scrollbg.Left - 10,
                            scrollbg.Top - (int) (fontsize) - 2 - 20);
                    if (_linkqualitygcs > 20)
                        graphicsObject.DrawLine(this._greenPen, scrollbg.Left - 15,
                            scrollbg.Top - (int) (fontsize * 2.2) - 2 - 10, scrollbg.Left - 15,
                            scrollbg.Top - (int) (fontsize) - 2 - 20);

                    drawstring(_linkqualitygcs.ToString("0") + "%", font, fontsize, _whiteBrush,
                        scrollbg.Left, scrollbg.Top - (int) (fontsize * 2.2) - 2 - 20);
                    if (_linkqualitygcs == 0)
                    {
                        graphicsObject.DrawLine(this._redPen, scrollbg.Left,
                            scrollbg.Top - (int) (fontsize * 2.2) - 2 - 20, scrollbg.Left + 50,
                            scrollbg.Top - (int) (fontsize * 2.2) - 2);

                        graphicsObject.DrawLine(this._redPen, scrollbg.Left, scrollbg.Top - (int) (fontsize * 2.2) - 2,
                            scrollbg.Left + 50, scrollbg.Top - (int) (fontsize * 2.2) - 2 - 20);
                    }

                    drawstring(_datetime.ToString("HH:mm:ss"), font, fontsize, _whiteBrush,
                        scrollbg.Left - 30, scrollbg.Top - fontsize - 2 - 20);
                }

                // AOA
                if (displayAOASSA)
                {
                    scrollbg = new Rectangle((int) (this.Width - (double) this.Width / 6), halfheight + halfheight / 10,
                        this.Width / 25, this.Height / 5);

                    graphicsObject.ResetTransform();

                    graphicsObject.FillRectangle(Brushes.Red,
                        new RectangleF(scrollbg.Left, scrollbg.Top, scrollbg.Width,
                            scrollbg.Height * (100 - _redSSAp) / 100));
                    graphicsObject.FillRectangle(Brushes.Yellow,
                        new RectangleF(scrollbg.Left, scrollbg.Top + scrollbg.Height * (100 - _redSSAp) / 100,
                            scrollbg.Width, scrollbg.Height * (_redSSAp - _yellowSSAp) / 100));
                    graphicsObject.FillRectangle(Brushes.Green,
                        new RectangleF(scrollbg.Left, scrollbg.Top + scrollbg.Height * (100 - _yellowSSAp) / 100,
                            scrollbg.Width, scrollbg.Height * (_yellowSSAp - _greenSSAp) / 100));
                    graphicsObject.FillRectangle(Brushes.Blue,
                        new RectangleF(scrollbg.Left, scrollbg.Top + scrollbg.Height * (100 - _greenSSAp) / 100,
                            scrollbg.Width, scrollbg.Height * _greenSSAp / 100));

                    graphicsObject.DrawRectangle(this._whitePen, scrollbg);

                    float AOA_ind = scrollbg.Height * (100 - _greenSSAp) / 100 -
                                    (_AOA / _critAOA) * (scrollbg.Height * (_redSSAp - _greenSSAp) / 100);
                    if (AOA_ind < 0)
                        AOA_ind = 0;
                    if (AOA_ind > scrollbg.Height)
                        AOA_ind = scrollbg.Height;

                    PointF[] AOA_arrow = new PointF[3];
                    AOA_arrow[0] = new PointF(scrollbg.Left + scrollbg.Width / 5, scrollbg.Top + AOA_ind);
                    AOA_arrow[1] = new PointF(scrollbg.Left - scrollbg.Width / 2 + scrollbg.Width / 5,
                        scrollbg.Top + scrollbg.Width / 2 + AOA_ind);
                    AOA_arrow[2] = new PointF(scrollbg.Left - scrollbg.Width / 2 + scrollbg.Width / 5,
                        scrollbg.Top - scrollbg.Width / 2 + AOA_ind);

                    graphicsObject.FillPolygon(Brushes.Black, AOA_arrow);
                    graphicsObject.DrawPolygon(this._whitePen, AOA_arrow);
                }


                // Text line positions for all text at bottom of the screen
                int yBotOffset = (fontsize >= 8) ? (fontsize / 3) : 2; // this replaces fontoffset for bottom lines
                int yTextOffset = (fontsize + yBotOffset + 2); // creates a 25% font size space between multiple lines
                int xPos = fontsize; // spaces text off left 1 character
                Int32[] yPos = new Int32[] {this.Height - 2*yTextOffset - yBotOffset - 4,  //line upper
                                  this.Height - yTextOffset - yBotOffset - 4 };            //line lower
                
                //Console.WriteLine("HUD Height " + this.Height + " fontsize " + fontsize + " offset " + yBotOffset + " ypos0: " + yPos[0] + " ypos1: " + yPos[1]);

                // battery
                if (batteryon)
                {
                    graphicsObject.ResetTransform();

                    SolidBrush textcolor;
                    Image icon = null;
                    String text;

                    if (criticalvoltagealert)
                    {
                        textcolor = _redBrush;
                        if (displayicons)
                            icon = GetIcon(nameof(HUDT.batt_red));
                    }
                    else if (lowvoltagealert)
                    {
                        textcolor = _orangeBrush;
                        if (displayicons)
                            icon = GetIcon(nameof(HUDT.batt_yellow));
                    }
                    else
                    {
                        textcolor = _whiteBrush;
                        if (displayicons)
                        {
                            if (_batteryremaining > 75) icon = GetIcon(nameof(HUDT.batt_4));
                            else if (_batteryremaining > 50) icon = GetIcon(nameof(HUDT.batt_3));
                            else if (_batteryremaining > 25) icon = GetIcon(nameof(HUDT.batt_2));
                            else icon = GetIcon(nameof(HUDT.batt_1));
                        }
                    }

                    int textIdx = 0;

                    if (displayicons)
                    {
                        var bottomsize = ((fontsize + 2) * 3) + fontoffset - 2;
                        DrawImage(icon, 3, this.Height - bottomsize, bottomsize / 2, bottomsize);

                        text = _batterylevel.ToString("0.00v") + " " + _current.ToString("0.0 A") + " " + (_batteryremaining) + "%";
                        drawstring(text, font, fontsize + 1, textcolor, bottomsize / 2 + 6, yPos[1]);
                        if (displayCellVoltage & (_batterycellcount != 0))
                            drawstring((_batterylevel / _batterycellcount).ToString("0.00v"), font, fontsize, textcolor, bottomsize / 2 + 6, yPos[0]);

                    }
                    else
                    {

                        if (displayCellVoltage & (_batterycellcount != 0))
                            drawstring(HUDT.Cell + " " + (_batterylevel / _batterycellcount).ToString("0.00v"), font, fontsize + 2, textcolor, xPos, yPos[1]);
                        else if (_batterylevel2 > 0 && batteryon2)
                        {
                            text = HUDT.Bat + "2 " + _batterylevel2.ToString("0.00v") + " " + _current2.ToString("0.0 A") + " " +
                                   (_batteryremaining2) + "%";

                            drawstring(text, font, fontsize, textcolor, xPos, yPos[1]);
                        } else {
                            textIdx=1;
                        }

                       

                        text = HUDT.Bat + "1 " + _batterylevel.ToString("0.00v") + " " + _current.ToString("0.0 A") + " " + (_batteryremaining) + "%";
                        
                        drawstring(text, font, fontsize, textcolor, xPos, yPos[textIdx]);


                    }
                }

                // gps
                if (displaygps)
                {
                    string gps = "";
                    SolidBrush col = _whiteBrush;
                    Image icon = null;

                    int a = 0;
                    foreach (var _fix in new[] { _gpsfix, _gpsfix2 })
                    {
                        if (_fix == 0)
                        {
                            gps = (HUDT.GPS0);
                            col = (SolidBrush)Brushes.Red;
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT.nogps_wide));
                        }
                        else if (_fix == 1)
                        {
                            gps = (HUDT.GPS1);
                            col = (SolidBrush)Brushes.Red; 
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT.nofix_wide));
                        }
                        else if (_fix == 2)
                        {
                            gps = (HUDT.GPS2); 
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT._2dfix_wide));
                        }
                        else if (_fix == 3)
                        {
                            gps = (HUDT.GPS3);
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT._3dfix_wide));
                        }
                        else if (_fix == 4)
                        {
                            gps = (HUDT.GPS4); 
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT._3ddgps_wide));
                        }
                        else if (_fix == 5)
                        {
                            gps = (HUDT.GPS5); 
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT.rtkfloat_wide));
                        }
                        else if (_fix == 6)
                        {
                            gps = (HUDT.GPS6); 
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT.rtkfixed_wide));
                        }
                        else
                        {
                            gps = _fix.ToString();
                            if (displayicons)
                                icon = GetIcon(nameof(HUDT.unknown));
                        }

                        // gps2
                        if (a == 1) gps = gps.Replace("GPS:", "GPS2:");
                        // if nogps dont display
                        if (a >= 1 && _fix == 0)
                            continue;


                        int textIdx = (a == 0 && _gpsfix2 > 0) ? 0 : 1;


                        //If displayicons is true then we display image icons instead of text on GPS staus
                        if (displayicons)
                        {
                            //this position calculation is ugly but seems to work even when resizing the HUD
                            var hor_pos = 0;
                            if (a == 0 && _gpsfix2 == 0) hor_pos = this.Width - (((fontsize + 8) * 3)) - 3;
                            else hor_pos = this.Width - (((fontsize + 8) * 3) * 2) - 5;

                            if (a == 1) hor_pos = this.Width - (((fontsize + 8) * 3)) - 3;

                            //DrawImage(icon, hor_pos, this.Height - ((fontsize + 2) * 3) - fontoffset + 2, (fontsize + 8) * 3, fontsize + 8);
                            DrawImage(icon, hor_pos, this.Height - (fontsize + 13), (fontsize + 8) * 3, fontsize + 8);

                        }
                        else
                        {

                            drawstring(gps, font, fontsize, col, this.Width - 13 * fontsize, yPos[textIdx]);
                        }

                        a++;
                    }
                }

                //var bottomsize = ((fontsize + 2) * 3) + fontoffset - 2;

                //DrawRectangle((Pen)Pens.Black, 0, this.Height - bottomsize, this.Width, bottomsize);

                if (isNaN)
                    drawstring("NaN Error " + DateTime.Now, font, this.Height / 30 + 10,
                        (SolidBrush) Brushes.Red, 50, 50);

                // custom user items
                graphicsObject.ResetTransform();
                int height = this.Height - ((fontsize + 2) * 3) - fontoffset - fontsize - 8;
                foreach (string key in CustomItems.Keys)
                {
                    try
                    {
                        Custom item = (Custom) CustomItems[key];
                        if (item.Item == null)
                            continue;
                        if (item.Item.Name.Contains("lat") || item.Item.Name.Contains("lng"))
                        {
                            drawstring(item.Header + item.GetValue.ToString("0.#######"), font,
                                fontsize + 2, _whiteBrush, this.Width / 8, height);
                        }
                        else if (item.Item.Name == "battery_usedmah")
                        {
                            drawstring(item.Header + item.GetValue.ToString("0"), font, fontsize + 2,
                                _whiteBrush, this.Width / 8, height);
                        }
                        else if (item.Item.Name == "timeInAir")
                        {
                            double stime = item.GetValue;
                            int hrs = (int) (stime / (60 * 60));
                            //stime -= hrs * 60 * 60;
                            int mins = (int) (stime / (60)) % 60;
                            //stime = mins * 60;
                            int secs = (int) (stime % 60);
                            drawstring(
                                item.Header + hrs.ToString("00") + ":" + mins.ToString("00") + ":" +
                                secs.ToString("00"), font, fontsize + 2, _whiteBrush, this.Width / 8, height);
                        }
                        else if (item.Item.Name == "string")
                        {
                            drawstring(item.Header, font, fontsize + 2, _whiteBrush, this.Width / 8, height);
                        }
                        else
                        {
                            drawstring(item.Header + item.GetValue.ToString("0.##"), font, fontsize + 2,
                                _whiteBrush, this.Width / 8, height);
                        }

                        height -= fontsize + 5;
                    }
                    catch
                    {
                    }

                }




                graphicsObject.TranslateTransform(this.Width / 2, this.Height / 2);

                // draw armed

                if (status != statuslast)
                {
                    armedtimer = DateTime.Now;
                }

                if (status == false) // not armed
                {
                    //if ((armedtimer.AddSeconds(8) > DateTime.Now))
                    {

                        var size = calcsize(HUDT.DISARMED, fontsize + 10, (SolidBrush)Brushes.Red);

                        drawstring(HUDT.DISARMED, font, fontsize + 10, (SolidBrush) Brushes.Red, size.Width/ -2/* - 85*/,
                            halfheight / -3);
                        statuslast = status;
                    }
                }
                else if (status == true) // armed
                {
                    if ((armedtimer.AddSeconds(8) > DateTime.Now))
                    {
                        var size = calcsize(HUDT.ARMED, fontsize + 20, (SolidBrush)Brushes.Red);
                        drawstring(HUDT.ARMED, font, fontsize + 20, (SolidBrush) Brushes.Red, size.Width / -2/* - 70*/,
                            halfheight / -3);
                        statuslast = status;
                    }
                }
                
                if (safetyactive)
                {
                    var size = calcsize(HUDT.SAFE, fontsize + 10, (SolidBrush)Brushes.Red);
                    drawstring(HUDT.SAFE, font, fontsize + 10, (SolidBrush)Brushes.Red, size.Width / -2, halfheight / -6);
                    statuslast = status;
                }

                if (failsafe == true)
                {
                    drawstring(HUDT.FAILSAFE, font, fontsize + 20, (SolidBrush) Brushes.Red, -85,
                        halfheight / -HUDT.FailsafeH);
                    statuslast = status;
                }

                if (message != null && message != "")
                {
                    Brush brush;
                    if (messageSeverity <= MAVLink.MAV_SEVERITY.ERROR)
                        brush = Brushes.Red;
                    else if (messageSeverity <= MAVLink.MAV_SEVERITY.WARNING)
                        brush = Brushes.Yellow;
                    else
                        brush = Brushes.White;

                    var newfontsize = calcfontsize(message, font, fontsize + 10, (SolidBrush) brush, Width - 50 - 50);

                    var size = calcsize(message, newfontsize, (SolidBrush) brush);

                    drawstring(message, font, newfontsize, (SolidBrush) brush, size.Width / -2,
                        halfheight / 3);
                }

                graphicsObject.ResetTransform();

                if (displayvibe)
                {
                    if (displayicons)
                    {
                        var width = (fontsize + 8) * 3;
                        vibehitzone = new Rectangle(this.Width - (width * 4) + width / 2 - 5, this.Height - (fontsize + 13), (fontsize + 8) * 3, fontsize + 8);

                    }
                    else
                    {
                        vibehitzone = new Rectangle(this.Width - 18 * fontsize, yPos[1], 40, fontsize * 2);
                    }

                    if (CustomVibeRenderer != null)
                    {
                        try { CustomVibeRenderer.Render(this, vibehitzone, fontsize, displayicons); }
                        catch (Exception ex) { log.Error("Custom vibe renderer", ex); }
                    }
                    else if (vibex > 30 || vibey > 30 || vibez > 30)
                    {

                        if (vibex > 60 || vibey > 60 || vibez > 60)
                        {
                            if (displayicons)
                            {
                                DrawImage(GetIcon(nameof(HUDT.vibe_red)), vibehitzone.X, vibehitzone.Y + 2, vibehitzone.Width, vibehitzone.Height);
                            }
                            else
                            {
                                drawstring("Vibe", font, fontsize + 2, (SolidBrush)Brushes.Red, vibehitzone.X, vibehitzone.Y);
                            }
                        }
                        else
                        {
                            if (displayicons)
                            {
                                DrawImage(GetIcon(nameof(HUDT.vibe_yellow)), vibehitzone.X, vibehitzone.Y + 2, vibehitzone.Width, vibehitzone.Height);
                            }
                            else
                            {
                                drawstring("Vibe", font, fontsize + 2, (SolidBrush)Brushes.Orange, vibehitzone.X, vibehitzone.Y);
                            }

                        }
                    }
                    else
                    {
                        if (displayicons)
                        {
                            DrawImage(GetIcon(nameof(HUDT.vibe_green)), vibehitzone.X, vibehitzone.Y + 2, vibehitzone.Width, vibehitzone.Height);
                        }
                        else
                        {
                            drawstring("Vibe", font, fontsize + 2, _whiteBrush, vibehitzone.X, vibehitzone.Y);
                        }
                    }
                }

                if (load == 100)
                    drawstring("CPU", font, fontsize + 2, _redBrush, vibehitzone.Right, vibehitzone.Y);

                if (displayekf)
                {
                    if (displayicons)
                    {
                        var width = (fontsize + 8) * 3;
                        ekfhitzone = new Rectangle(this.Width - width * 5 + width / 2 - 10 , this.Height - (fontsize + 13), (fontsize + 8) * 3, fontsize + 8);
                    }
                    else
                    {
                        ekfhitzone = new Rectangle(this.Width - 23 * fontsize,yPos[1], 40, fontsize * 2);
                    }

                    if (CustomEkfRenderer != null)
                    {
                        try { CustomEkfRenderer.Render(this, ekfhitzone, fontsize, displayicons); }
                        catch (Exception ex) { log.Error("Custom ekf renderer", ex); }
                    }
                    else if (ekfstatus > 0.5)
                    {
                        if (ekfstatus > 0.8)
                        {
                            if (displayicons)
                            {
                                DrawImage(GetIcon(nameof(HUDT.ekf_red)), ekfhitzone.X, ekfhitzone.Y + 2, ekfhitzone.Width, ekfhitzone.Height);
                            }
                            else
                            {
                                drawstring("EKF", font, fontsize + 2, (SolidBrush)Brushes.Red, ekfhitzone.X, ekfhitzone.Y);
                            }
                        }
                        else
                        {
                            if (displayicons)
                            {
                                DrawImage(GetIcon(nameof(HUDT.ekf_yellow)), ekfhitzone.X, ekfhitzone.Y + 2, ekfhitzone.Width, ekfhitzone.Height);
                            }
                            else
                            {
                                drawstring("EKF", font, fontsize + 2, (SolidBrush)Brushes.Orange, ekfhitzone.X, ekfhitzone.Y);
                            }
                        }
                    }
                    else
                    {
                        if (displayicons)
                        {
                            DrawImage(GetIcon(nameof(HUDT.ekf_green)), ekfhitzone.X, ekfhitzone.Y + 2, ekfhitzone.Width, ekfhitzone.Height);
                        }
                        else
                        {
                            drawstring("EKF", font, fontsize + 2, _whiteBrush, ekfhitzone.X, ekfhitzone.Y);
                        }
                    }
                }

                if (displayprearm && status == false) // not armed
                {
                    if (displayicons)
                    {
                        var width = (fontsize + 8) * 3;
                        prearmhitzone = new Rectangle(this.Width - width * 5 + width / 2 - 7, this.Height - (fontsize*2 + 25), width * 2, fontsize + 8);
                    }
                    else
                    {
                        int x = this.Width - 24 * fontsize;
                        if (!prearmstatus) x -= 2 * fontsize;
                        // Estimate the width of the string for the hit zone
                        int width = TextRenderer.MeasureText(prearmstatus ? HUDT.ReadyToArm : HUDT.NotReadyToArm, GetPrearmFont(fontsize + 2)).Width;
                        prearmhitzone = new Rectangle(x, yPos[0] - 4, width, fontsize * 2);
                    }

                    if (prearmstatus)
                    {
                        if (displayicons)
                        {
                            DrawImage(GetIcon(nameof(HUDT.prearm_green)), prearmhitzone.X, prearmhitzone.Y + 2, prearmhitzone.Width, prearmhitzone.Height);
                        }
                        else
                        {
                            drawstring(HUDT.ReadyToArm, font, fontsize + 2, _whiteBrush, prearmhitzone.X, prearmhitzone.Y);
                        }
                    }
                    else
                    {
                        if (displayicons)
                        {
                            DrawImage(GetIcon(nameof(HUDT.prearm_red)), prearmhitzone.X, prearmhitzone.Y + 2, prearmhitzone.Width, prearmhitzone.Height);
                        }
                        else
                        {
                            drawstring(HUDT.NotReadyToArm, font, fontsize + 2, (SolidBrush)Brushes.Red, prearmhitzone.X, prearmhitzone.Y);
                        }
                    }
                }
                OnCustomPaint?.Invoke(this);

                if (DesignMode)
                {
                    return;
                }

                //                Console.WriteLine("HUD 1 " + (DateTime.Now - starttime).TotalMilliseconds + " " + DateTime.Now.Millisecond);

                lock (streamlock)
                {
                    if (streamjpgenable || streamjpg == null) // init image and only update when needed
                    {
                        if (opengl)
                        {
                            objBitmap = GrabScreenshot();
                        }

                        streamjpg = new MemoryStream();
                        objBitmap.Save(streamjpg, ici, eps);
                        //objBitmap.Save(streamjpg,ImageFormat.Bmp);
                    }
                }
            }
            catch (Exception ex)
            {
                log.Info("hud error " + ex.ToString());
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            //base.OnPaintBackground(e);
        }

        static ImageCodecInfo GetImageCodec(string mimetype)
        {
            foreach (ImageCodecInfo ici in ImageCodecInfo.GetImageEncoders())
            {
                if (ici.MimeType == mimetype) return ici;
            }

            return null;
        }

        // Returns a System.Drawing.Bitmap with the contents of the current framebuffer
        public Bitmap GrabScreenshot()
        {
            if (OpenTK.Graphics.GraphicsContext.CurrentContext == null)
                throw new OpenTK.Graphics.GraphicsContextMissingException();

            Bitmap bmp = new Bitmap(this.ClientSize.Width, this.ClientSize.Height);
            System.Drawing.Imaging.BitmapData data =
                bmp.LockBits(this.ClientRectangle, System.Drawing.Imaging.ImageLockMode.WriteOnly,
                    System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            GL.ReadPixels(0, 0, this.ClientSize.Width, this.ClientSize.Height, OpenTK.Graphics.OpenGL.PixelFormat.Bgr,
                PixelType.UnsignedByte, data.Scan0);
            bmp.UnlockBits(data);

            bmp.RotateFlip(RotateFlipType.RotateNoneFlipY);
            return bmp;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
        }

        float wrap360(float noin)
        {
            if (noin < 0)
                return noin + 360;
            return noin;
        }

        /// <summary>
        /// pen for drawstring
        /// </summary>
        private readonly Pen _p = new Pen(Color.FromArgb(0x26, 0x27, 0x28), 2f);

        /// <summary>
        /// pth for drawstring
        /// </summary>
        private readonly GraphicsPath pth = new GraphicsPath();

        private float _load;

        float calcfontsize(string text, Font font, float fontsize, SolidBrush brush, int targetwidth)
        {
            if (text == null)
                return fontsize;
            float size = 0;
            foreach (char cha in text)
            {
                int charno = (int) cha;
                int charid = charno ^ (int) (fontsize * 1000) ^ brush.Color.ToArgb();

                if (!charDict.TryGetValue(charid, out var cached))
                {
                    size += fontsize;
                }
                else
                {
                    size += cached.width;
                }
            }

            if (size > targetwidth && size > 3)
                return calcfontsize(text, font, fontsize - 1, brush, targetwidth);

            return fontsize;
        }

        Size calcsize(string text, float fontsize, SolidBrush brush)
        {
            if (text == null)
                return new Size(0, 0);
            float size = 0;
            foreach (char cha in text)
            {
                int charno = (int)cha;
                int charid = charno ^ (int)(fontsize * 1000) ^ brush.Color.ToArgb();

                if (!charDict.TryGetValue(charid, out var cached))
                {
                    size += fontsize;
                }
                else
                {
                    size += cached.width;
                }
            }

            return new Size((int)size, (int)fontsize);
        }

        int NextPowerOf2(int n)
        {
            n |= (n >> 16);
            n |= (n >> 8);
            n |= (n >> 4);
            n |= (n >> 2);
            n |= (n >> 1);
            ++n;
            return n;
        }

        // bitmap, advance and (GL) atlas placement for one glyph of one size and colour
        character CreateGlyph(char cha, Font font, float fontsize, SolidBrush brush)
        {
            float maxx = this.Width / 150; // for space
            float maxy = 1;

            var pth = new GraphicsPath();

            pth.AddString(cha + "", font.FontFamily, 0, fontsize + 5, new Point(0, 0),
                StringFormat.GenericTypographic);

            if (pth.PointCount > 0)
            {
                foreach (PointF pnt in pth.PathPoints)
                {
                    if (pnt.X > maxx)
                        maxx = pnt.X;

                    if (pnt.Y > maxy)
                        maxy = pnt.Y;
                }
            }

            // room for the outline pen
            var larger = (int) Math.Max(maxx, maxy) + 2;

            var glyph = new character()
            {
                bitmap = new Bitmap(NextPowerOf2(larger), NextPowerOf2(larger),
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb),
                size = (int) fontsize,
                pth = pth
            };

            glyph.bitmap.MakeTransparent(Color.Transparent);

            using (var gfx = Graphics.FromImage(glyph.bitmap))
            {
                gfx.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                gfx.DrawPath(this._p, pth);

                //Draw the face

                gfx.FillPath(brush, pth);
            }

            glyph.width = (int) (maxx + 2);

            return glyph;
        }

        void EnsureAtlasTexture()
        {
            if (_atlasTex != 0)
                return;

            _atlasTex = GL.GenTexture();
            GL.BindTexture(TextureTarget.Texture2D, _atlasTex);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter,
                (int) TextureMinFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter,
                (int) TextureMagFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapS,
                (int) TextureWrapMode.ClampToEdge);
            GL.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureWrapT,
                (int) TextureWrapMode.ClampToEdge);
            ClearAtlasTexture();
            GL.BindTexture(TextureTarget.Texture2D, 0);
        }

        // zeroed pixels for clearing the atlas; allocated once and never written, so a resize or a full
        // atlas does not allocate another 4 MB array
        static byte[] _atlasClearPixels;

        void ClearAtlasTexture()
        {
            if (_atlasClearPixels == null)
                _atlasClearPixels = new byte[AtlasSize * AtlasSize * 4];

            GL.TexImage2D(TextureTarget.Texture2D, 0, PixelInternalFormat.Rgba, AtlasSize, AtlasSize, 0,
                OpenTK.Graphics.OpenGL.PixelFormat.Bgra, PixelType.UnsignedByte,
                _atlasClearPixels);
        }

        // copy a glyph bitmap into the shared atlas, one pixel apart from its neighbours so linear filtering
        // never picks up another glyph
        void PlaceInAtlas(character glyph)
        {
            EnsureAtlasTexture();

            int w = glyph.bitmap.Width;
            int h = glyph.bitmap.Height;

            if (_atlasX + w + 2 > AtlasSize)
            {
                _atlasX = 0;
                _atlasY += _atlasRowH + 2;
                _atlasRowH = 0;
            }

            if (_atlasY + h + 2 > AtlasSize)
            {
                // full: draw what is pending, wipe it and let every glyph be placed again on next use
                FlushBatch();
                _atlasGen++;
                _atlasX = _atlasY = _atlasRowH = 0;
                GL.BindTexture(TextureTarget.Texture2D, _atlasTex);
                ClearAtlasTexture();
            }

            int px = _atlasX + 1;
            int py = _atlasY + 1;

            GL.BindTexture(TextureTarget.Texture2D, _atlasTex);

            BitmapData data = glyph.bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            GL.TexSubImage2D(TextureTarget.Texture2D, 0, px, py, w, h,
                OpenTK.Graphics.OpenGL.PixelFormat.Bgra, PixelType.UnsignedByte, data.Scan0);
            glyph.bitmap.UnlockBits(data);

            GL.BindTexture(TextureTarget.Texture2D, 0);

            glyph.u0 = px / (float) AtlasSize;
            glyph.v0 = py / (float) AtlasSize;
            glyph.u1 = (px + w) / (float) AtlasSize;
            glyph.v1 = (py + h) / (float) AtlasSize;
            glyph.atlasGen = _atlasGen;

            _atlasX += w + 2;
            _atlasRowH = Math.Max(_atlasRowH, h);
        }

        void drawstring(string text, Font font, float fontsize, SolidBrush brush, float x, float y)
        {
            if (!opengl)
            {
                drawstringGDI(text, font, fontsize, brush, x, y);
                return;
            }

            if (text == null || text == "")
                return;

            foreach (char cha in text)
            {
                int charid = (int) cha ^ (int) (fontsize * 1000) ^ brush.Color.ToArgb();

                if (!charDict.TryGetValue(charid, out var glyph))
                {
                    glyph = CreateGlyph(cha, font, fontsize, brush);
                    charDict[charid] = glyph;

                    // tweak here for font generation
                    huddrawtime = 0;
                }

                // dont draw spaces
                if (cha != ' ')
                {
                    if (glyph.atlasGen != _atlasGen)
                        PlaceInAtlas(glyph);

                    // placing a glyph can flush the batch, so claim it only now
                    if (_batch != GlBatch.Text)
                    {
                        FlushBatch();
                        _batch = GlBatch.Text;
                    }

                    float x2 = x + glyph.bitmap.Width;
                    float y2 = y + glyph.bitmap.Height;

                    AddVertex(x, y, glyph.u0, glyph.v0, 0xFFFFFFFF);
                    AddVertex(x, y2, glyph.u0, glyph.v1, 0xFFFFFFFF);
                    AddVertex(x2, y, glyph.u1, glyph.v0, 0xFFFFFFFF);
                    AddVertex(x2, y, glyph.u1, glyph.v0, 0xFFFFFFFF);
                    AddVertex(x, y2, glyph.u0, glyph.v1, 0xFFFFFFFF);
                    AddVertex(x2, y2, glyph.u1, glyph.v1, 0xFFFFFFFF);
                }

                x += glyph.width;
            }
        }

        void drawstringGDI(string text, Font font, float fontsize, SolidBrush brush, float x, float y)
        {
            if (text == null || text == "")
                return;

            foreach (char cha in text)
            {
                int charid = (int) cha ^ (int) (fontsize * 1000) ^ brush.Color.ToArgb();

                if (!charDict.TryGetValue(charid, out var glyph))
                {
                    glyph = CreateGlyph(cha, font, fontsize, brush);
                    charDict[charid] = glyph;
                }

                // dont draw spaces
                if (cha != ' ')
                    DrawImage(glyph.bitmap, (int) x, (int) y, glyph.bitmap.Width, glyph.bitmap.Height,
                        glyph.gltextureid);

                x += glyph.width;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            log.Info("OnHandleCreated Start");
            try
            {
                // rpi will crash here
                if (File.Exists("/proc/cpuinfo"))
                {
                    // broadcom
                    if (File.ReadAllText("/proc/cpuinfo").Contains("BCM"))
                    {
                        opengl=false;
                    }
                }

                if (opengl && !DesignMode)
                {
                    base.OnHandleCreated(e);
                }
            }
            catch (Exception ex)
            {
                log.Error("Expected failure on mac/linux due to opengl support");
                log.Error(ex);
                opengl = false;
            } // macs/linux fail here
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            log.Info("OnHandleDestroyed Start");
            try
            {
                if (opengl && !DesignMode)
                {
                    base.OnHandleDestroyed(e);
                }
            }
            catch (Exception ex)
            {
                log.Info(ex.ToString());
                opengl = false;
            }
        }

        public void doResize()
        {
            OnResize(EventArgs.Empty);
        }

        protected override void OnResize(EventArgs e)
        {
            log.Info("OnResize start");

            if (DesignMode || !IsHandleCreated || !started)
                return;

            log.Info("OnResize doing");

            base.OnResize(e);

            if (SixteenXNine)
            {
                int ht = (int) (this.Width / 1.777f);
                if (ht >= this.Height + 5 || ht <= this.Height - 5)
                {
                    this.Height = ht;
                    return;
                }
            }
            else
            {
                // 4x3
                int ht = (int) (this.Width / 1.333f);
                if (ht >= this.Height + 5 || ht <= this.Height - 5)
                {
                    this.Height = ht;
                    return;
                }
            }

            graphicsObjectGDIP = new GdiGraphics(Graphics.FromImage(objBitmap));

            try
            {
                foreach (character texid in charDict.Values)
                {
                    try
                    {
                        texid.bitmap.Dispose();
                    }
                    catch
                    {
                    }
                }

                if (opengl)
                {
                    foreach (character texid in _texture)
                    {
                        if (texid != null && texid.gltextureid != 0)
                            GL.DeleteTexture(texid.gltextureid);
                    }

                    this._texture = new character[_texture.Length];

                    foreach (character texid in charDict.Values)
                    {
                        if (texid.gltextureid != 0)
                            GL.DeleteTexture(texid.gltextureid);
                    }
                }

                charDict.Clear();
            }
            catch
            {
            }

            try
            {
                if (opengl)
                {
                    MakeCurrent();

                    // the glyph atlas and vertex buffer are rebuilt on next use
                    DeleteGlResources();

                    GL.MatrixMode(MatrixMode.Projection);
                    GL.LoadIdentity();
                    GL.Ortho(0, Width, Height, 0, -1, 1);
                    GL.MatrixMode(MatrixMode.Modelview);
                    GL.LoadIdentity();

                    GL.Viewport(0, 0, Width, Height);
                }
            }
            catch
            {
            }

            Refresh();
        }

        [Browsable(false)]
        public new bool VSync
        {
            get
            {
                try
                {
                    return base.VSync;
                }
                catch
                {
                    return false;
                }
            }
            set
            {
                try
                {
                    base.VSync = value;
                }
                catch
                {
                }
            }
        }
    }
 }
