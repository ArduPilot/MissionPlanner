using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.Controls;
using System;

namespace MissionPlanner.Utilities.Tests
{
    [TestClass]
    public class SpectrogramImageTests
    {
        [TestMethod]
        public void ToBitmapKeepsPixelPositionAndColour()
        {
            var image = new SpectrogramImage(3, 2);
            image[0, 0] = unchecked((int) 0xFF102030);
            image[2, 1] = unchecked((int) 0xFFA0B0C0);

            using (var bitmap = image.ToBitmap())
            {
                Assert.AreEqual(3, bitmap.Width);
                Assert.AreEqual(2, bitmap.Height);
                Assert.AreEqual(unchecked((int) 0xFF102030), bitmap.GetPixel(0, 0).ToArgb());
                Assert.AreEqual(unchecked((int) 0xFFA0B0C0), bitmap.GetPixel(2, 1).ToArgb());
                // never written, so still transparent
                Assert.AreEqual(0, bitmap.GetPixel(1, 0).ToArgb());
            }
        }

        [TestMethod]
        public void OutOfRangeAccessThrows()
        {
            var image = new SpectrogramImage(3, 2);

            Assert.ThrowsException<ArgumentOutOfRangeException>(() => image[3, 0] = 1);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => image[0, 2] = 1);
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new SpectrogramImage(0, 2));
        }

        [TestMethod]
        public void Hsl2RgbPacksOpaqueArgb()
        {
            Assert.AreEqual(unchecked((int) 0xFFBF4040), Spectrogram.HSL2RGB(0, 0.5, 0.5));
        }
    }
}
