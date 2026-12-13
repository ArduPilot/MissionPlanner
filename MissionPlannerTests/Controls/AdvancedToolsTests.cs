using System;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MissionPlannerTests.Controls
{
    [TestClass]
    [DoNotParallelize]
    public class AdvancedToolsTests
    {
        [TestMethod]
        public void AdvancedToolsTracksWindowAndVehicleState()
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try { AdvancedToolsProbe.Run(); }
                catch (Exception ex) { failure = ex; }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(60)), "Advanced Tools probe timed out.");
            if (failure != null)
                Assert.Fail(failure.ToString());
        }
    }
}
