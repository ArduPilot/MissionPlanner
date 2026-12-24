using System;
using System.Threading;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.Controls;

namespace MissionPlannerTests.Controls
{
    [TestClass]
    public class ProgressReporterDialogueTests
    {
        // ShowDone updates the dialog, waits 100 ms and then closes it; a dialog closed by the user (Alt+F4)
        // in between made the worker's BeginInvoke throw on its own thread, which ended the process
        [TestMethod]
        public void DialogClosedWhileTheWorkerFinishes()
        {
            ProgressReporterDialogue prd = null;
            var ui = new Thread(() =>
            {
                prd = new ProgressReporterDialogue();
                prd.DoWork += sender =>
                {
                    new Thread(() =>
                    {
                        Thread.Sleep(50);
                        prd.BeginInvoke((MethodInvoker)prd.Close);
                    }) {IsBackground = true}.Start();
                };
                prd.RunBackgroundOperationAsync();
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            Assert.IsTrue(ui.Join(10000), "the dialog did not close");

            for (var i = 0; i < 50 && prd.Running; i++)
                Thread.Sleep(100);
            Assert.IsFalse(prd.Running, "the worker did not finish");
        }
    }
}
