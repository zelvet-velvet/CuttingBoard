using CuttingBoard.Agent;
using Microsoft.UI.Dispatching;

namespace AmtPtpControlPanel.WinUI3
{
    /// <summary>
    /// The trackpad's battery and connection for the whole window, read with the agent's own reader
    /// (linked from CuttingBoard.Agent) every few seconds off the UI thread.
    /// </summary>
    internal static class DeviceStatus
    {
        private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);
        private static DispatcherQueueTimer? s_timer;
        private static bool s_reading;

        public static BatteryReading Current { get; private set; } = new(-1, Connection.None, BatteryProblem.NotFound);

        /// <summary>Raised on the UI thread after each reading.</summary>
        public static event Action? Changed;

        public static void Start(DispatcherQueue queue)
        {
            if (s_timer is not null)
                return;
            s_timer = queue.CreateTimer();
            s_timer.Interval = Every;
            s_timer.Tick += (_, _) => Refresh(queue);
            s_timer.Start();
            Refresh(queue);
        }

        public static void Stop() => s_timer?.Stop();

        private static void Refresh(DispatcherQueue queue)
        {
            if (s_reading)
                return;
            s_reading = true;
            Task.Run(() =>
            {
                BatteryReading r = Battery.Read();
                queue.TryEnqueue(() =>
                {
                    s_reading = false;
                    Current = r;
                    Changed?.Invoke();
                });
            });
        }

        /// <summary>Connected: the driver answered over Bluetooth or USB (a level may still be pending).</summary>
        public static bool Connected(BatteryReading r) =>
            r.Ok || r.Problem is BatteryProblem.Pending or BatteryProblem.NoAccess;

        public static string ConnectionName(BatteryReading r) => r.Connection switch
        {
            Connection.Bluetooth => "Bluetooth",
            Connection.Usb => "USB",
            // Read() drops the connection on failure: Pending only comes from Bluetooth, NoAccess only from USB.
            _ => r.Problem switch
            {
                BatteryProblem.Pending => "Bluetooth",
                BatteryProblem.NoAccess => "USB",
                _ => "Not connected",
            },
        };

        /// <summary>Battery colour rule of the whole app: green above 20 %, orange 10–20 %, red below 10 %.</summary>
        public static string BatteryBrushKey(int level) =>
            level > 20 ? "CbGoodBrush" : level >= 10 ? "CbWarnBrush" : "CbLoudBrush";
    }
}
