using Microsoft.VisualStudio.TestTools.UnitTesting;
using SkiaSharp;
using System;
using System.Runtime.InteropServices;

namespace MissionPlanner.Utilities.Tests
{
    /// <summary>
    /// Frames from the appsink reach the OnNewImage handlers (HUD, gimbal view) as bitmaps with rows of
    /// 4 * width bytes, also when GStreamer pads the rows.
    /// </summary>
    [TestClass]
    public class GStreamerFrameTests
    {
        [TestMethod]
        public void PaddedRowsArePacked()
        {
            const int width = 3, height = 4, stride = 4 * width + 20;
            var src = new byte[stride * height];
            for (var i = 0; i < src.Length; i++)
                src[i] = 0xEE;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < 4 * width; x++)
                    src[y * stride + x] = (byte)(y * 16 + x);

            var handle = GCHandle.Alloc(src, GCHandleType.Pinned);
            try
            {
                var image = GStreamer.FrameToBitmap(handle.AddrOfPinnedObject(), width, height, stride);
                var bits = image.LockBits(0, 0, width, height, null, SKColorType.Bgra8888);
                Assert.AreEqual(4 * width, bits.Stride);
                var dst = new byte[4 * width * height];
                Marshal.Copy(bits.Scan0, dst, 0, dst.Length);
                image.UnlockBits(bits);

                for (var y = 0; y < height; y++)
                    for (var x = 0; x < 4 * width; x++)
                        Assert.AreEqual(src[y * stride + x], dst[y * 4 * width + x], "row " + y + " byte " + x);
            }
            finally
            {
                handle.Free();
            }
        }

        [TestMethod]
        public void PackedRowsAreNotCopied()
        {
            const int width = 3, height = 2;
            var src = new byte[4 * width * height];
            var handle = GCHandle.Alloc(src, GCHandleType.Pinned);
            try
            {
                var image = GStreamer.FrameToBitmap(handle.AddrOfPinnedObject(), width, height, 4 * width);
                var bits = image.LockBits(0, 0, width, height, null, SKColorType.Bgra8888);
                Assert.AreEqual(handle.AddrOfPinnedObject(), bits.Scan0);
                image.UnlockBits(bits);
            }
            finally
            {
                handle.Free();
            }
        }
    }
}
