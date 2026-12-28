using System;

namespace MissionPlanner.Utilities
{
    /// <summary>
    /// Plays the tunes vehicles send to this ground station in PLAY_TUNE messages
    /// </summary>
    public interface ITunePlayer
    {
        /// <summary>
        /// Disabling this stops anything which is playing
        /// </summary>
        bool Enabled { get; set; }

        /// <summary>
        /// Play a tune sent by a component. An empty tune stops the one it sent before.
        /// </summary>
        /// <param name="link">the link the tune came on. A component on several links may send it on each</param>
        /// <param name="canBeStopped">
        /// whether the component could still stop the tune. The tune ends once this is false for every link it
        /// came on; the same tune sent again on a link replaces that link's check. It is called from another
        /// thread.
        /// </param>
        void Play(object link, uint sysid, byte compid, string tune, Func<bool> canBeStopped);
    }
}
