// Single update-check coordinator: one in-flight check at a time and one atomic result
// (state + tag/url/error) shared by the card gear dot, the Settings window, the About window and the tray balloon.
using System;
using System.Threading;

namespace VoluHUD
{
    public enum UpdateStatus
    {
        NotChecked = 0,
        Checking = 1,
        UpToDate = 2,
        Available = 3,
        Failed = 4
    }

    public sealed class UpdateResult
    {
        public readonly UpdateStatus Status;
        public readonly string Tag, Url, Error;

        public UpdateResult(UpdateStatus status, string tag, string url, string error)
        {
            Status = status;
            Tag = tag ?? "";
            Url = url ?? "";
            Error = error ?? "";
        }
        public bool IsFinal { get { return Status != UpdateStatus.Checking; } }
    }

    public class UpdateService
    {
        readonly object gate = new object();
        UpdateResult current = new UpdateResult(UpdateStatus.NotChecked, "", "", "");
        bool busy = false;

        // Immutable snapshot; reference changes on every state transition (safe to poll from the UI loop).
        public UpdateResult Current { get { lock (gate) { return current; } } }
        public bool Busy { get { lock (gate) { return busy; } } }

        // Starts a check unless one is already in flight. shouldRun (optional) is evaluated after delayMs,
        // before the network request; if it returns false the check is cancelled and the state returns to NotChecked.
        public bool CheckAsync(string currentVersion, int delayMs, Func<bool> shouldRun, Action<UpdateResult> onDone)
        {
            lock (gate)
            {
                if (busy) return false;
                busy = true;
                current = new UpdateResult(UpdateStatus.Checking, "", "", "");
            }
            Thread t = new Thread(delegate()
            {
                UpdateResult r;
                try
                {
                    if (delayMs > 0) Thread.Sleep(delayMs);
                    if (shouldRun != null && !shouldRun())
                    {
                        r = new UpdateResult(UpdateStatus.NotChecked, "", "", "");
                    }
                    else
                    {
                        string tag, url, err;
                        bool avail = UpdateChecker.Check(currentVersion, out tag, out url, out err);
                        if (err != null) r = new UpdateResult(UpdateStatus.Failed, "", "", err);
                        else if (avail) r = new UpdateResult(UpdateStatus.Available, tag, url, "");
                        else r = new UpdateResult(UpdateStatus.UpToDate, "", "", "");
                    }
                }
                catch (Exception ex)
                {
                    r = new UpdateResult(UpdateStatus.Failed, "", "", ex.Message);
                }
                lock (gate) { current = r; busy = false; }
                if (onDone != null) { try { onDone(r); } catch { } }
            });
            t.IsBackground = true;
            t.Name = "VoluHUD update check";
            t.Start();
            return true;
        }
    }
}
