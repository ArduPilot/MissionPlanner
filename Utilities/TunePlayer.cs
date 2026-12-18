#if !LIB
using log4net;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Threading;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// Plays the tunes vehicles send to this ground station, one at a time.
    ///
    /// A new tune replaces the one playing. A repeating tune is remembered until the component which sent
    /// it sends another tune or an empty one, so one vehicle's tune only interrupts another's alarm. The same
    /// tune from the same component, sent again or as when it is on several links, carries on with the one
    /// already playing.
    /// </summary>
    public class TunePlayer : ITunePlayer
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);
        private static readonly bool mono = Type.GetType("Mono.Runtime") != null;

        // how often to check whether a tune has ended, or its sender has gone
        private const int CheckIntervalMs = 100;

        // a copy of a tune which arrives within this long of the first is the same one, sent on another link
        private const double DuplicateSeconds = 0.5;

        private class Request
        {
            public uint SysId;
            public byte CompId;
            public string Text;
            public MMLTune Tune;
            public DateTime Received;
            public readonly Dictionary<object, Func<bool>> CanBeStopped = new Dictionary<object, Func<bool>>(); // by link

            public bool IsFrom(uint sysid, byte compid)
            {
                return SysId == sysid && CompId == compid;
            }

            /// <summary>
            /// The sender can't stop this tune over any of its links any more
            /// </summary>
            public bool IsStale()
            {
                foreach (var link in CanBeStopped.Keys.ToList())
                {
                    bool stale;
                    try
                    {
                        stale = !CanBeStopped[link]();
                    }
                    catch (Exception)
                    {
                        // e.g. its port has been disposed
                        stale = true;
                    }

                    if (stale)
                        CanBeStopped.Remove(link);
                }

                return CanBeStopped.Count == 0;
            }
        }

        // these are shared with the thread, and protected by _lock
        private readonly object _lock = new object();
        private readonly List<Request> _repeating = new List<Request>(); // newest last
        private bool _enabled = true;
        private Request _current; // what should be playing
        private Thread _thread;

        // only the thread uses these, so playing sound never holds up the caller
        private Request _playing; // what is playing
        private readonly Stopwatch _playingFor = new Stopwatch();
        private SoundPlayer _player;
        private readonly List<string> _wavFiles = new List<string>(); // to be deleted once nothing is playing

        public bool Enabled
        {
            get { return _enabled; }
            set
            {
                lock (_lock)
                {
                    _enabled = value;
                    if (!value)
                    {
                        _repeating.Clear();
                        _current = null;
                        Monitor.Pulse(_lock);
                    }
                }
            }
        }

        public void Play(object link, uint sysid, byte compid, string tune, Func<bool> canBeStopped)
        {
            lock (_lock)
            {
                if (!_enabled)
                    return;

                var previous = _repeating.FirstOrDefault(r => r.IsFrom(sysid, compid)) ??
                               (_current != null && _current.IsFrom(sysid, compid) ? _current : null);
                if (previous != null && previous.Text == tune &&
                    (previous.Tune.Repeats || (DateTime.UtcNow - previous.Received).TotalSeconds < DuplicateSeconds))
                {
                    // the same tune again: carry on with it, and let this link stop it too
                    previous.CanBeStopped[link] = canBeStopped;
                    return;
                }

                log.Info("Tune from " + sysid + "/" + compid + ": " + tune);

                _repeating.RemoveAll(r => r.IsFrom(sysid, compid));

                var request = new Request
                {
                    SysId = sysid, CompId = compid, Text = tune, Tune = new MMLTune(tune), Received = DateTime.UtcNow
                };
                request.CanBeStopped[link] = canBeStopped;
                if (request.Tune.Duration >= 0.001)
                {
                    if (request.Tune.Repeats)
                        _repeating.Add(request);
                    _current = request;
                }
                else if (_current != null && _current.IsFrom(sysid, compid))
                {
                    _current = _repeating.LastOrDefault();
                }

                if (_current != null && _thread == null)
                {
                    _thread = new Thread(Run) { IsBackground = true, Name = "TunePlayer" };
                    _thread.Start();
                }

                Monitor.Pulse(_lock);
            }
        }

        private void Run()
        {
            while (true)
            {
                Request next;
                lock (_lock)
                {
                    if (ReferenceEquals(_playing, _current))
                        Monitor.Wait(_lock, _current == null ? Timeout.Infinite : CheckIntervalMs);

                    _repeating.RemoveAll(r => r.IsStale());
                    if (_current != null && (_current.IsStale() || HasEnded(_current)))
                        _current = null;
                    if (_current == null)
                        _current = _repeating.LastOrDefault();
                    next = _current;
                }

                if (ReferenceEquals(_playing, next))
                    continue;

                StopOutput();
                if (next != null)
                    StartOutput(next);
            }
        }

        private bool HasEnded(Request request)
        {
            return ReferenceEquals(_playing, request) && !request.Tune.Repeats &&
                   _playingFor.Elapsed.TotalSeconds > request.Tune.Duration + 0.1;
        }

        private void StartOutput(Request request)
        {
            try
            {
                // Played from a file because SoundPlayer does not keep a tune in memory pinned while it plays
                string wavFile = Path.Combine(Path.GetTempPath(), "mp-tune-" + Guid.NewGuid() + ".wav");
                _wavFiles.Add(wavFile);
                using (var file = File.Create(wavFile))
                    request.Tune.WriteWav(file);

                lock (_lock)
                {
                    // a long tune can take most of a second to make, so it may not be wanted any more
                    if (!ReferenceEquals(_current, request) || request.IsStale())
                    {
                        DeleteWavFiles();
                        return;
                    }
                }

                _player = new SoundPlayer(wavFile);
                if (request.Tune.Repeats)
                    _player.PlayLooping();
                else
                    _player.Play();
                _playing = request;
                _playingFor.Restart();
            }
            catch (Exception ex)
            {
                log.Error("Failed to play tune", ex);
                StopOutput();

                // don't keep trying
                lock (_lock)
                {
                    _repeating.Remove(request);
                    if (ReferenceEquals(_current, request))
                        _current = _repeating.LastOrDefault();
                }
            }
        }

        private void StopOutput()
        {
            _playing = null;

            try
            {
                _player?.Stop();
                if (mono && _player != null)
                {
                    // Mono forgets a Stop() which comes just before its own thread starts the sound, or repeats it
                    Thread.Sleep(50);
                    _player.Stop();
                }

                _player?.Dispose();
            }
            catch (Exception ex)
            {
                log.Error("Failed to stop tune", ex);
            }

            _player = null;
            DeleteWavFiles();
        }

        /// <summary>
        /// Deletes the files which are finished with. Any which can't be deleted yet are tried again next time.
        /// </summary>
        private void DeleteWavFiles()
        {
            _wavFiles.RemoveAll(file =>
            {
                try
                {
                    File.Delete(file);
                    return true;
                }
                catch (Exception ex)
                {
                    log.Info("Failed to delete " + file + ": " + ex.Message);
                    return false;
                }
            });
        }
    }
}
#endif
