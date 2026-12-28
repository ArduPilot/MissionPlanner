using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// A tune string as carried by PLAY_TUNE, in the MAVLink QBasic 1.1 PLAY format
    /// (https://mavlink.io/en/services/tune.html#mavlink_qbasic_play), parsed into the tones to play.
    ///
    /// This follows ArduPilot's libraries/AP_Notify/MMLPlayer.cpp, including its quirks, so that a tune
    /// sounds the same here as on the vehicle's buzzer: octave 4's A is 1760Hz, and the tune ends at the
    /// first thing which is not understood.
    /// </summary>
    public class MMLTune
    {
        public struct Tone
        {
            /// <summary>Hz, 0 for a rest</summary>
            public double Frequency;
            /// <summary>seconds</summary>
            public double Duration;
            /// <summary>0 to 1</summary>
            public double Volume;
        }

        private const int MaxNote = 84;
        private const int MaxOctave = 6;
        private const int MinTempo = 32;
        private const int MaxTempo = 255;

        // semitones above C of the notes A to G
        private static readonly int[] NoteOffsets = { 9, 11, 0, 2, 4, 5, 7 };

        private readonly string _tune;
        private readonly List<Tone> _tones = new List<Tone>();
        private int _pos;
        private int _tempo = 120;
        private int _length = 4;
        private int _octave = 4;
        private int _volume = 255;
        // the part of each note which is silent
        private double _gap = 1 / 8.0;

        public IReadOnlyList<Tone> Tones => _tones;

        /// <summary>
        /// True if the tune plays until it is stopped or replaced
        /// </summary>
        public bool Repeats { get; private set; }

        /// <summary>
        /// Length of one play-through in seconds
        /// </summary>
        public double Duration => _tones.Sum(t => t.Duration);

        public MMLTune(string tune)
        {
            _tune = tune;

            while (Peek() != '\0')
            {
                if (!ParseNext())
                {
                    // ArduPilot stops, rather than repeats, a tune which it does not understand all of
                    Repeats = false;
                    return;
                }
            }
        }

        /// <summary>
        /// The next character in upper case, or NUL at the end of the tune. Does not consume it.
        /// </summary>
        private char Peek()
        {
            while (_pos < _tune.Length && " \t\n\v\f\r".IndexOf(_tune[_pos]) >= 0)
                _pos++;

            if (_pos >= _tune.Length)
                return '\0';

            char c = _tune[_pos];
            return c >= 'a' && c <= 'z' ? (char)(c - 'a' + 'A') : c;
        }

        private int Number()
        {
            int value = 0;
            for (char c = Peek(); c >= '0' && c <= '9'; c = Peek())
            {
                value = Math.Min(value * 10 + (c - '0'), ushort.MaxValue);
                _pos++;
            }

            return value;
        }

        /// <summary>
        /// Extend a duration by any dots which follow
        /// </summary>
        private double Dotted(double duration)
        {
            double extension = duration / 2;
            while (Peek() == '.')
            {
                _pos++;
                duration += extension;
                extension /= 2;
            }

            return duration;
        }

        /// <summary>
        /// Seconds taken by a note of this length, e.g. 4 for a quarter note
        /// </summary>
        private double Period(int length)
        {
            return 240.0 / _tempo / length;
        }

        private void AddRest(int length)
        {
            _tones.Add(new Tone { Duration = Dotted(Period(Math.Max(length, 1))) });
        }

        private void AddNote(int note, int length)
        {
            double period = Period(length);
            double silence = period * _gap;

            _tones.Add(new Tone
            {
                Frequency = 880 * Math.Pow(2, (note - 46) / 12.0),
                Duration = Dotted(period - silence),
                Volume = _volume / 255.0
            });
            if (silence > 0)
                _tones.Add(new Tone { Duration = silence });
        }

        /// <summary>
        /// Parse one command. Returns false if it was not understood.
        /// </summary>
        private bool ParseNext()
        {
            char c = Peek();
            _pos++;

            switch (c)
            {
                case 'V':
                    _volume = Math.Min(Number(), 255);
                    return true;
                case 'L':
                    _length = Number();
                    return _length != 0;
                case 'O':
                    _octave = Math.Min(Number(), MaxOctave);
                    return true;
                case '<':
                    _octave = Math.Max(_octave - 1, 0);
                    return true;
                case '>':
                    _octave = Math.Min(_octave + 1, MaxOctave);
                    return true;
                case 'T':
                    _tempo = Number();
                    return _tempo >= MinTempo && _tempo <= MaxTempo;
                case 'M':
                    return ParseMusic();
                case 'P':
                case 'R':
                    AddRest(Number());
                    return true;
                case 'N':
                {
                    int note = Number();
                    if (note > MaxNote)
                        return false;
                    if (note == 0)
                        AddRest(_length);
                    else
                        AddNote(note, _length);
                    return true;
                }
            }

            if (c < 'A' || c > 'G')
                return false;

            int pitch = NoteOffsets[c - 'A'] + _octave * 12 + 1;
            char accidental = Peek();
            if (accidental == '#' || accidental == '+')
            {
                _pos++;
                pitch = Math.Min(pitch + 1, MaxNote);
            }
            else if (accidental == '-')
            {
                _pos++;
                pitch = Math.Max(pitch - 1, 1);
            }

            int length = Number();
            AddNote(pitch, length == 0 ? _length : length);
            return true;
        }

        private bool ParseMusic()
        {
            char c = Peek();
            _pos++;

            switch (c)
            {
                case 'N':
                    _gap = 1 / 8.0;
                    return true;
                case 'L':
                    _gap = 0;
                    return true;
                case 'S':
                    _gap = 1 / 4.0;
                    return true;
                case 'F':
                    Repeats = false;
                    return true;
                case 'B':
                    Repeats = true;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// One play-through of the tune as a 16 bit mono WAV file
        /// </summary>
        /// <param name="volume">0 to 1</param>
        public byte[] ToWav(int sampleRate = 22050, double volume = 0.15)
        {
            using (var stream = new MemoryStream())
            {
                WriteWav(stream, sampleRate, volume);
                return stream.ToArray();
            }
        }

        /// <summary>
        /// Writes one play-through of the tune as a 16 bit mono WAV file. A tune can last for half an hour, so
        /// this needs no more memory than a buffer.
        /// </summary>
        /// <param name="volume">0 to 1</param>
        /// <param name="minimumSeconds">a repeating tune is written as many times as it takes to last this long</param>
        /// <param name="silenceSeconds">silence to write after the tune</param>
        public void WriteWav(Stream stream, int sampleRate = 22050, double volume = 0.15, double minimumSeconds = 0,
            double silenceSeconds = 0)
        {
            const int headerSize = 44;
            // fade each end of a note to avoid clicks
            double fadeSamples = 0.003 * sampleRate;

            int[] counts = _tones.Select(t => (int)Math.Round(t.Duration * sampleRate)).ToArray();
            int tuneSamples = counts.Sum();
            int minimumSamples = (int)Math.Ceiling(minimumSeconds * sampleRate);
            int passes = 1;
            if (Repeats && tuneSamples > 0)
                passes = Math.Max(1, (minimumSamples + tuneSamples - 1) / tuneSamples);
            int silence = (int)Math.Round(silenceSeconds * sampleRate);
            int dataSize = (tuneSamples * passes + silence) * 2;

            using (var writer = new BinaryWriter(stream, Encoding.ASCII, true))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(headerSize - 8 + dataSize);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16); // size of the format chunk
                writer.Write((short)1); // PCM
                writer.Write((short)1); // channels
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2); // bytes per second
                writer.Write((short)2); // bytes per sample
                writer.Write((short)16); // bits per sample
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataSize);

                for (int pass = 0; pass < passes; pass++)
                {
                    for (int t = 0; t < counts.Length; t++)
                    {
                        Tone tone = _tones[t];
                        double amplitude = short.MaxValue * volume * tone.Volume;
                        for (int i = 0; i < counts[t]; i++)
                        {
                            double phase = i * tone.Frequency / sampleRate % 1;
                            double fade = Math.Min(Math.Min(i, counts[t] - 1 - i) / fadeSamples, 1);
                            writer.Write((short)((phase < 0.5 ? amplitude : -amplitude) * fade));
                        }
                    }
                }

                for (int i = 0; i < silence; i++)
                    writer.Write((short)0);

                writer.Flush();
            }
        }
    }
}
