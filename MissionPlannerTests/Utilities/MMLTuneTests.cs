using System;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.Utilities;

namespace MissionPlannerTests.Utilities
{
    [TestClass]
    public class MMLTuneTests
    {
        private static string Describe(MMLTune tune)
        {
            var tones = tune.Tones.Select(t => string.Format(CultureInfo.InvariantCulture, "{0:F0}Hz/{1:F0}ms/{2:F1}",
                t.Frequency, t.Duration * 1000, t.Volume));
            return string.Join(" ", tones.Concat(tune.Repeats ? new[] { "repeat" } : new string[0]));
        }

        // The expected values are what ArduPilot's MMLPlayer plays
        [DataTestMethod]
        [DataRow("ML A", "1760Hz/500ms/1.0", DisplayName = "legato")]
        [DataRow(" m n l 5 a", "1760Hz/350ms/1.0 0Hz/50ms/0.0", DisplayName = "gap, lower case and spaces")]
        [DataRow("MSA", "1760Hz/375ms/1.0 0Hz/125ms/0.0", DisplayName = "staccato")]
        [DataRow("MLA#B-", "1865Hz/500ms/1.0 1865Hz/500ms/1.0", DisplayName = "sharp and flat")]
        [DataRow("MLO9A>AO0<A", "7040Hz/500ms/1.0 7040Hz/500ms/1.0 110Hz/500ms/1.0", DisplayName = "octaves are clamped")]
        [DataRow("MLA4..P4.", "1760Hz/875ms/1.0 0Hz/750ms/0.0", DisplayName = "dotted note and rest")]
        [DataRow("MLT240L8N46", "880Hz/125ms/1.0", DisplayName = "note number and tempo")]
        [DataRow("L8N0", "0Hz/250ms/0.0", DisplayName = "note 0 rests for the current length")]
        [DataRow("MLV51AV999A", "1760Hz/500ms/0.2 1760Hz/500ms/1.0", DisplayName = "volume is clamped")]
        [DataRow("MLMBA", "1760Hz/500ms/1.0 repeat", DisplayName = "repeating")]
        [DataRow("MLMBAXA", "1760Hz/500ms/1.0", DisplayName = "an error ends the tune and its repeat")]
        [DataRow("MLAT31A", "1760Hz/500ms/1.0", DisplayName = "tempo out of range")]
        [DataRow("N85A", "", DisplayName = "note out of range")]
        [DataRow("N4294967297A", "", DisplayName = "numbers saturate")]
        [DataRow("MLAM", "1760Hz/500ms/1.0", DisplayName = "truncated mode")]
        [DataRow("", "", DisplayName = "empty")]
        public void TunesAreParsedAsArduPilotDoes(string tune, string expected)
        {
            Assert.AreEqual(expected, Describe(new MMLTune(tune)));
        }

        [TestMethod]
        public void WavHoldsTheWholeTune()
        {
            const int rate = 22050;
            // half a second of 1760Hz, then half a second of silence
            byte[] wav = new MMLTune("MLAP4").ToWav(rate);

            Assert.AreEqual(44 + rate * 2, wav.Length);
            Assert.AreEqual(wav.Length - 8, BitConverter.ToInt32(wav, 4));
            Assert.AreEqual(rate * 2, BitConverter.ToInt32(wav, 40));

            short[] samples = Enumerable.Range(0, rate).Select(i => BitConverter.ToInt16(wav, 44 + i * 2)).ToArray();
            int risingEdges = Enumerable.Range(1, rate - 1).Count(i => samples[i - 1] <= 0 && samples[i] > 0);
            Assert.AreEqual(880, risingEdges, 1);
            Assert.IsTrue(samples.Skip(rate / 2).All(s => s == 0));
        }

        private static byte[] ToWav(MMLTune tune, int rate, double minimumSeconds, double silenceSeconds)
        {
            using (var stream = new System.IO.MemoryStream())
            {
                tune.WriteWav(stream, rate, minimumSeconds: minimumSeconds, silenceSeconds: silenceSeconds);
                return stream.ToArray();
            }
        }

        [TestMethod]
        public void WavCanBeLengthened()
        {
            const int rate = 22050;
            // 0.4 s of 1760Hz, repeating
            var repeating = new MMLTune("MBMLT150A");
            byte[] once = ToWav(repeating, rate, 0, 0);
            int tuneBytes = once.Length - 44;
            byte[] pass = once.Skip(44).ToArray();

            // a repeating tune written three times over to last a second, then half a second of silence
            byte[] lengthened = ToWav(repeating, rate, 1, 0.5);
            int silenceBytes = rate / 2 * 2;
            Assert.AreEqual(44 + tuneBytes * 3 + silenceBytes, lengthened.Length);
            Assert.AreEqual(lengthened.Length - 8, BitConverter.ToInt32(lengthened, 4));
            Assert.AreEqual(tuneBytes * 3 + silenceBytes, BitConverter.ToInt32(lengthened, 40));
            CollectionAssert.AreEqual(pass, lengthened.Skip(44 + tuneBytes * 2).Take(tuneBytes).ToArray());
            Assert.IsTrue(lengthened.Skip(44 + tuneBytes * 3).All(b => b == 0));

            // a tune which doesn't repeat is written once, whatever the minimum
            byte[] oneShot = ToWav(new MMLTune("MLT150A"), rate, 1, 1);
            Assert.AreEqual(44 + tuneBytes + rate * 2, oneShot.Length);
            CollectionAssert.AreEqual(pass, oneShot.Skip(44).Take(tuneBytes).ToArray());
            Assert.IsTrue(oneShot.Skip(44 + tuneBytes).All(b => b == 0));

            // a tune already long enough is unchanged
            CollectionAssert.AreEqual(once, ToWav(repeating, rate, 0.2, 0));
        }
    }
}
