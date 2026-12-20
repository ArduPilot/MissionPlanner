using log4net;
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text.RegularExpressions;

namespace MissionPlanner.Utilities
{
    public class Speech : IDisposable, ISpeech
    {
        private static readonly ILog log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        public bool speechEnable { get; set; } = false;

        SpeechSynthesizer _speechwindows;
        System.Diagnostics.Process _speechlinux;

        System.Speech.Synthesis.SynthesizerState _state = SynthesizerState.Ready;

        bool MONO = false;

        public bool IsReady
        {
            get
            {
                if (MONO)
                {
                    return _state == SynthesizerState.Ready;
                }
                else
                {
                    try
                    {
                        if (_speechwindows != null)
                            return _speechwindows.State == SynthesizerState.Ready;
                    }
                    catch
                    {
                        return false;
                    }
                    return false;
                }
            }
        }

        bool? _hasChineseVoice;

        /// <summary>
        /// true when an installed TTS voice can speak chinese (zh). false on mono
        /// (festival is english only) and whenever the voices cannot be enumerated;
        /// the host uses this to decide between speaking a translation or the raw text
        /// </summary>
        public bool HasChineseVoice
        {
            get
            {
                if (_hasChineseVoice.HasValue)
                    return _hasChineseVoice.Value;

                try
                {
                    if (!MONO && _speechwindows != null)
                    {
                        foreach (var voice in _speechwindows.GetInstalledVoices())
                        {
                            var culture = voice.VoiceInfo.Culture;
                            if (voice.Enabled && culture != null &&
                                culture.TwoLetterISOLanguageName == "zh")
                            {
                                _hasChineseVoice = true;
                                return true;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.Error(ex);
                }

                _hasChineseVoice = false;
                return false;
            }
        }

        public Speech()
        {
            var t = Type.GetType("Mono.Runtime");
            MONO = (t != null);

            log.Info("TTS: init, mono = " + MONO);

            if (MONO)
            {
                _state = SynthesizerState.Ready;
            }
            else
            {
                _speechwindows = new SpeechSynthesizer();
            }
        }

        public void SpeakAsync(string text)
        {
            if (!MainV2.speechEnabled())
                return;

            if (text == null || String.IsNullOrWhiteSpace(text))
                return;

            text = Regex.Replace(text, @"\bPreArm\b", "Pre Arm", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\bdist\b", "distance", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\bNAV\b", "Navigation", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\b([0-9]+)m\b", "$1 meters", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\b([0-9]+)ft\b", "$1 feet", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"\b([0-9]+)\bbaud\b", "$1 baudrate", RegexOptions.IgnoreCase);
            // Stop, for example, QHover from being pronounced "kohver"
            text = Regex.Replace(text, @"\bq((?!u)[a-z]+)", "q $1", RegexOptions.IgnoreCase);

            if (MONO)
            {
                try
                {
                    //if (_speechlinux == null)
                    {
                        _state = SynthesizerState.Speaking;
                        _speechlinux = new System.Diagnostics.Process();
                        _speechlinux.StartInfo.RedirectStandardInput = true;
                        _speechlinux.StartInfo.UseShellExecute = false;
                        _speechlinux.StartInfo.FileName = "/bin/bash";
                        _speechlinux.StartInfo.Arguments = "-c festival";
                        _speechlinux.StartInfo.WorkingDirectory = "/bin";
                        _speechlinux.Start();
                        _speechlinux.Exited += new EventHandler(_speechlinux_Exited);

                        log.Info("TTS: start " + _speechlinux.StartTime);

                    }

                    _state = SynthesizerState.Speaking;
                    _speechlinux.StandardInput.WriteLine("(SayText \"" + text + "\")");
                    _speechlinux.StandardInput.WriteLine("(quit)");

                    _speechlinux.Close();
                }
                catch (Exception ex) { log.Error(ex); } // ignore errors


                _state = SynthesizerState.Ready;
            }
            else
            {
                try
                {
                    if (_speechwindows != null)
                    {
                        PromptBuilder pb = new PromptBuilder(CultureInfo.CurrentUICulture);
                        pb.AppendText(text);
                        _speechwindows.SpeakAsync(pb);
                    }
                }
                catch (COMException)
                {

                }
            }

            log.Info("TTS: say " + text);
        }

        void _speechlinux_Exited(object sender, EventArgs e)
        {
            log.Info("TTS: exit " + _speechlinux.ExitTime);
            _state = SynthesizerState.Ready;
        }

        public void SpeakAsyncCancelAll()
        {
            if (MONO)
            {
                try
                {
                    if (_speechlinux != null)
                        _speechlinux.Close();
                }
                catch { }
                _state = SynthesizerState.Ready;
            }
            else
            {
                try
                {
                    if (_speechwindows != null)
                        _speechwindows.SpeakAsyncCancelAll();
                }
                catch (System.PlatformNotSupportedException)
                {
                    _speechwindows = null;
                }
                catch { }
            }
        }

        public void Dispose()
        {
            if (_speechwindows != null)
                _speechwindows.Dispose();
            if (_speechlinux != null)
                _speechlinux.Dispose();

            GC.SuppressFinalize(this);
        }
    }
}