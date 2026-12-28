using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Runtime.InteropServices;

namespace MissionPlanner.Utilities.Tests
{
    /// <summary>
    /// Frames from the appsink reach the OnNewImage handlers (HUD, gimbal view) with rows of 4 * width
    /// bytes, also when GStreamer pads the rows.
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
            var dst = Marshal.AllocHGlobal(4 * width * height);
            try
            {
                GStreamer.PackRows(handle.AddrOfPinnedObject(), stride, dst, width, height);

                var packed = new byte[4 * width * height];
                Marshal.Copy(dst, packed, 0, packed.Length);
                for (var y = 0; y < height; y++)
                    for (var x = 0; x < 4 * width; x++)
                        Assert.AreEqual(src[y * stride + x], packed[y * 4 * width + x], "row " + y + " byte " + x);
            }
            finally
            {
                Marshal.FreeHGlobal(dst);
                handle.Free();
            }
        }
    }
}
