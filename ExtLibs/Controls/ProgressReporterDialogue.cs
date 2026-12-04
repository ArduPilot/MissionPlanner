using System;
using System.ComponentModel;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;
using log4net;
using MissionPlanner.MsgBox;
using MissionPlanner.Utilities;
using MethodInvoker = System.Windows.Forms.MethodInvoker;

namespace MissionPlanner.Controls
{
    /// <summary>
    /// Form that is shown to the user during a background operation
    /// </summary>
    /// <remarks>
    /// Performs operation excplicitely on a threadpool thread due to 
    /// Mono not playing nice with the BackgroundWorker
    /// </remarks>
    public partial class ProgressReporterDialogue : Form, IProgressReporterDialogue
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private Exception workerException;
        public ProgressWorkerEventArgs doWorkArgs { get; set; }

        internal object locker = new object();
        internal int _progress = -1;
        internal string _status = "";

        public bool Running = false;

        // guarded by locker: the worker is inside DoWork / a forced cancel closed the dialog without it
        private bool inDoWork;
        private bool abandoned;
        private Thread worker;


        // This is the event that will be raised on the BG thread
        public event Utilities.DoWorkEventHandler DoWork;

        public ProgressReporterDialogue()
        {
            InitializeComponent();
            doWorkArgs = new ProgressWorkerEventArgs();
            
            this.btnClose.Visible = false;

        }

        /// <summary>
        /// Called at setup - will kick off the background process on a background thread
        /// </summary>
        public void RunBackgroundOperationAsync()
        {
            // not a pool thread: a forced cancel interrupts it, and an interrupt still pending when the
            // work ends must end with this thread instead of firing in the next pool work item
            worker = new Thread(RunBackgroundOperation) { IsBackground = true };
            worker.Start();

            var t = Type.GetType("Mono.Runtime");
            if ((t != null))
                this.Height += 25;

            this.ShowDialog();
        }

        private void RunBackgroundOperation(object o)
        {
            try
            {
                RunBackgroundOperationCore();
            }
            catch (ThreadInterruptedException)
            {
                // the forced-cancel interrupt arrived after DoWork returned; the dialog is closed
                Running = false;
            }
            catch (Exception ex) when ((ex is InvalidOperationException || ex is ObjectDisposedException) &&
                                       (IsDisposed || !IsHandleCreated))
            {
                // the dialog was closed (Alt+F4, WM_CLOSE) while the worker was about to update or close it:
                // on this thread the exception would end Mission Planner
                log.Info("Dialog closed before the worker finished: " + ex.Message);
                Running = false;
            }
        }

        private void RunBackgroundOperationCore()
        {
            Running = true;
            log.Info("RunBackgroundOperation");

            try
            {
                Thread.CurrentThread.Name = "ProgressReporterDialogue Background thread";
            }
            catch { } // ok on windows - fails on mono

            // mono fix - ensure the dialog is running
            while (this.IsHandleCreated == false)
            {
                System.Threading.Thread.Sleep(200);
            }

            
            try
            {
                this.Invoke((MethodInvoker)delegate
                {
            // make sure its drawn
            this.Refresh();
                });
            }
            catch { Running = false; return; }

            log.Info("Focus ctl ");

            try
            {
                this.Invoke((MethodInvoker)delegate
                {
                    log.Info("in focus invoke");
                     // if this windows isnt the current active windows, popups inherit the wrong parent.
                    if (!this.Focused)
                    {
                        this.Focus();
                        this.Refresh();
                    }
                });
            }
            catch { Running = false; return; }

            try
            {
                log.Info("DoWork");
                lock (locker)
                    inDoWork = true;
                if (this.DoWork != null) this.DoWork(this);
                log.Info("DoWork Done");
            }
            catch(Exception e)
            {
                if (WorkerAbandoned())
                    return;

                // The background operation thew an exception.
                // Examine the work args, if there is an error, then display that and the exception details
                // Otherwise display 'Unexpected error' and exception details
                timer1.Stop();
                if (doWorkArgs.CancelRequested && doWorkArgs.CancelAcknowledged)
                {
                    Running = false;
                    this.BeginInvoke((MethodInvoker)this.Close);
                    return;
                }
                else
                {
                    ShowDoneWithError(e, doWorkArgs.ErrorMessage);
                    Running = false;
                    return;
                }
            }

            if (WorkerAbandoned())
                return;

            // stop the timer
            timer1.Stop();

            // run once more to do final message and progressbar
            if (this.IsDisposed || this.Disposing || !this.IsHandleCreated)
            {
                return;
            }

            try
            {
                this.Invoke((MethodInvoker)delegate
                {
                    timer1_Tick(null, null);
                });
            }
            catch { 
                Running = false; 
                return;
            }

            if (doWorkArgs.CancelRequested && doWorkArgs.CancelAcknowledged)
            {
                //ShowDoneCancelled();
                Running = false;
                this.BeginInvoke((MethodInvoker)this.Close);
                return;
            }

            if (!string.IsNullOrEmpty(doWorkArgs.ErrorMessage))
            {
                ShowDoneWithError(null, doWorkArgs.ErrorMessage);
                Running = false;
                return;
            }

            if (doWorkArgs.CancelRequested)
            {
                ShowDoneWithError(null, "Operation could not cancel");
                Running = false;
                return;
            }

            ShowDone();
            Running = false;
        }

        // The dialog may already be closed and disposed after a forced cancel; then the worker must not touch it
        private bool WorkerAbandoned()
        {
            lock (locker)
            {
                inDoWork = false;
                if (!abandoned)
                    return false;
            }

            log.Info("Worker finished after a forced cancel closed the dialog");
            Running = false;
            return true;
        }

        // Called as a possible last operation of the bg thread that was cancelled
        // - Hide progress bar 
        // - Set label text
        private void ShowDoneCancelled()
        {
            this.Invoke((MethodInvoker)delegate
            {
                this.progressBar1.Visible = false;
                this.lblProgressMessage.Text = "Cancelled";
                this.btnClose.Visible = true;
            });
        }

        // Called as a possible last operation of the bg thread
        // - Set progress bar to 100%
        // - Wait a little bit to allow the Aero progress animatiom to catch up
        // - Signal that we can close
        private void ShowDone()
        {
            if (!this.IsHandleCreated)
                return;

            this.Invoke((MethodInvoker)delegate
                {
                    this.progressBar1.Style = ProgressBarStyle.Continuous;
                    this.progressBar1.Value = 100;
                    this.btnCancel.Visible = false;
                    this.btnClose.Visible = false;
                    this.ControlBox = true;
                });

            Thread.Sleep(100);         

            this.BeginInvoke((MethodInvoker)this.Close);
        }

        // Called as a possible last operation of the bg thread
        // There was an exception on the worker event, so:
        // - Show the error message supplied by the worker, or a default message
        // - Make visible the error icon
        // - Make the progress bar invisible to make room for:
        // - Add the exception details and stack trace in an expansion panel
        // - Change the Cancel button to 'Close', so that the user can look at the exception message a bit
        private void ShowDoneWithError(Exception exception, string doWorkArgs)
        {
            var errMessage = doWorkArgs ?? "There was an unexpected error (" + exception.Message + ")";

            if (this.Disposing || this.IsDisposed)
                return;
            
            if (this.InvokeRequired)
            {
                try
                {
                    this.Invoke((MethodInvoker)delegate
                                                    {
                                                        this.Text = "Error";
                                                        this.lblProgressMessage.Left = 65;
                                                        this.lblProgressMessage.Text = errMessage;
                                                        this.imgWarning.Visible = true;
                                                        this.progressBar1.Visible = false;
                                                        this.btnCancel.Visible = false;
                                                        this.btnClose.Visible = true;
                                                        this.linkLabel1.Visible = exception != null;
                                                        this.workerException = exception;
                                                    });
                }
                catch { } // disposing
            }

        }


        private void btnCancel_Click(object sender, EventArgs e)
        {
            // User wants to cancel - 
            // * Set the text of the Cancel button to 'Close'
            // * Set the cancel button to disabled, will enable it and let the user dismiss the dialogue
            //      when the async operation is complete
            // * Set the status text to 'Cancelling...'
            // * Set the progress bar to marquee, we don't know how long the worker will take to cancel
            // * Signal the worker.
            this.btnCancel.Visible = false;
            this.lblProgressMessage.Text = "Cancelling...";
            this.progressBar1.Style = ProgressBarStyle.Marquee;

            doWorkArgs.CancelRequested = true;
        }


        private void btn_Close_Click(object sender, EventArgs e)
        {
            // we have already cancelled, and this now a 'close' button
            this.Close();
        }
        
        /// <summary>
        /// Called from the BG thread
        /// </summary>
        /// <param name="progress">progress in %, -1 means inderteminate</param>
        /// <param name="status"></param>
        public void UpdateProgressAndStatus(int progress, string status)
        {
            // we don't let the worker update progress when  a cancel has been
            // requested, unless the cancel has been acknowleged, so we know that
            // this progress update pertains to the cancellation cleanup
            if (doWorkArgs.CancelRequested && !doWorkArgs.CancelAcknowledged)
                return;

            lock (locker)
            {
                _progress = progress;
                _status = status;
            }

        }

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            var message = this.workerException.Message
                          + Environment.NewLine + Environment.NewLine
                          + this.workerException.StackTrace;

            MsgBox.CustomMessageBox.ShowTextBox(message, "Exception Details", MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        /// <summary>
        /// prevent using invokes on main update status call "UpdateProgressAndStatus", as this is slow on mono
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void timer1_Tick(object sender, EventArgs e)
        {
            if (this.Disposing || this.IsDisposed)
                return;

            int pgv = -1;
            lock (locker)
            {
                pgv = _progress;
                lblProgressMessage.Text = _status;
            }
            if (pgv == -1)
            {
                this.progressBar1.Style = ProgressBarStyle.Marquee;
            }
            else
            {
                this.progressBar1.Style = ProgressBarStyle.Continuous;
                try
                {
                    this.progressBar1.Value = pgv;
                } // Exception System.ArgumentOutOfRangeException: Value of '-12959800' is not valid for 'Value'. 'Value' should be between 'minimum' and 'maximum'.
                catch { } // clean fail. and ignore, chances are we will hit this again in the next 100 ms
            }

            if (doWorkArgs != null && doWorkArgs.CancelRequested && doWorkArgs.ForceExit)
            {
                bool close;
                lock (locker)
                {
                    close = inDoWork && !abandoned;
                    if (close)
                        abandoned = true;
                }

                // a thread cannot be aborted on .NET: close now and let the worker finish on its own. The
                // interrupt only wakes it from a wait (Sleep, Join, Task.Result); the callers' CancelRequested
                // checks are what keep a cancelled run from changing anything.
                if (close)
                {
                    log.Info("Forced cancel, closing without waiting for the worker");
                    timer1.Stop();
                    this.Close();
                    worker?.Interrupt();
                }
            }
        }

        private void ProgressReporterDialogue_Load(object sender, EventArgs e)
        {
            this.Focus();
        }

        void IProgressReporterDialogue.BeginInvoke(Delegate method)
        {
            this.BeginInvoke(method);
        }
    }

}
