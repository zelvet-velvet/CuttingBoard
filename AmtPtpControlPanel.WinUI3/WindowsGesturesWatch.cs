using System.Runtime.InteropServices;
using CuttingBoard.Agent;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// Says when Windows' touchpad gestures change (the user picks another in Windows' settings while the Gestures page
    /// is open). Windows signals a change of the registry key, so nothing is checked in between. Windows writes a few
    /// values per pick: <c>changed</c> runs once, on the UI thread, 150 ms after the last.
    /// </summary>
    internal sealed class WindowsGesturesWatch : IDisposable
    {
        private const uint NameOrValue = 0x1 | 0x4;             // REG_NOTIFY_CHANGE_NAME | REG_NOTIFY_CHANGE_LAST_SET
        private const uint ThreadAgnostic = 0x10000000;         // the wait outlives the thread that asked for it

        [DllImport("advapi32.dll")]
        private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle signal, bool asynchronous);

        private readonly RegistryKey? _key = Registry.CurrentUser.OpenSubKey(WindowsGestures.Key);
        private readonly AutoResetEvent _signal = new(false);
        private readonly RegisteredWaitHandle? _wait;
        private readonly DispatcherQueueTimer _settle;
        private bool _stopped;   // UI thread only

        public WindowsGesturesWatch(DispatcherQueue ui, Action changed)
        {
            _settle = ui.CreateTimer();
            _settle.Interval = TimeSpan.FromMilliseconds(150);
            _settle.IsRepeating = false;
            _settle.Tick += (_, _) =>
            {
                if (!_stopped)
                    changed();
            };
            if (_key is null)
                return;   // no touchpad settings on this PC yet
            _wait = ThreadPool.RegisterWaitForSingleObject(_signal, (_, _) => ui.TryEnqueue(() =>
            {
                if (_stopped)
                    return;
                Ask();   // each signal is for one change: ask again before reading, so none is missed
                _settle.Stop();
                _settle.Start();
            }), null, Timeout.Infinite, executeOnlyOnce: false);
            Ask();
        }

        private void Ask() => RegNotifyChangeKeyValue(_key!.Handle, false, NameOrValue | ThreadAgnostic, _signal.SafeWaitHandle, true);

        public void Dispose()
        {
            if (_stopped)
                return;
            _stopped = true;
            _settle.Stop();
            _wait?.Unregister(null);
            _key?.Dispose();
            _signal.Dispose();
        }
    }
}
