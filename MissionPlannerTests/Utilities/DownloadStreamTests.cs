using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace MissionPlanner.Utilities.Tests
{
    /// <summary>
    /// DownloadStream (the update's remote zip) must honour the Stream contract at the end of the file:
    /// ZipArchive on .NET reads past the end when it looks for the central directory.
    /// </summary>
    [TestClass]
    public class DownloadStreamTests
    {
        static readonly byte[] data = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray();

        static HttpListener listener;
        static string baseurl;

        [ClassInitialize]
        public static void Start(TestContext context)
        {
            for (var attempt = 1; ; attempt++)
            {
                var probe = new TcpListener(IPAddress.Loopback, 0);
                probe.Start();
                var port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();

                baseurl = "http://localhost:" + port + "/";
                listener = new HttpListener();
                listener.Prefixes.Add(baseurl);
                try
                {
                    listener.Start();
                    break;
                }
                catch (HttpListenerException) when (attempt < 5)
                {
                    // another process took the port after the probe released it
                }
            }

            new Thread(Serve) { IsBackground = true }.Start();
        }

        [ClassCleanup]
        public static void Stop()
        {
            listener?.Close();
        }

        // serves data, with "Range: bytes=start-end" (end inclusive) as DownloadStream sends it
        static void Serve()
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = listener.GetContext();
                }
                catch
                {
                    return;
                }

                long start = 0, end = data.Length - 1;
                var range = ctx.Request.Headers["Range"];
                if (range != null)
                {
                    var parts = range.Substring("bytes=".Length).Split('-');
                    start = long.Parse(parts[0]);
                    end = Math.Min(long.Parse(parts[1]), data.Length - 1);
                    if (start > end)
                    {
                        ctx.Response.StatusCode = 416;
                        ctx.Response.Close();
                        continue;
                    }

                    ctx.Response.StatusCode = 206;
                }

                ctx.Response.ContentLength64 = end - start + 1;
                ctx.Response.OutputStream.Write(data, (int)start, (int)(end - start + 1));
                ctx.Response.Close();
            }
        }

        static DownloadStream Open()
        {
            // the chunk cache is per URL and static: a fresh URL per test
            return new DownloadStream(baseurl + Guid.NewGuid().ToString("N")) { chunksize = 2048 };
        }

        [TestMethod]
        public void ReadPastTheEndReturnsWhatIsLeft()
        {
            var stream = Open();
            Assert.AreEqual(data.Length, stream.Length);

            stream.Position = data.Length - 10;
            var buffer = new byte[100];
            Assert.AreEqual(10, stream.Read(buffer, 0, buffer.Length));
            CollectionAssert.AreEqual(data.Skip(data.Length - 10).ToArray(), buffer.Take(10).ToArray());
            Assert.AreEqual(0, stream.Read(buffer, 0, buffer.Length));
        }

        [TestMethod]
        public void ReadsTheWholeFileInLargeBlocks()
        {
            var stream = Open();
            var copy = new MemoryStream();
            stream.CopyTo(copy, 4096);
            CollectionAssert.AreEqual(data, copy.ToArray());
        }
    }
}
