using System.Diagnostics;

namespace Lighthouse.Mobile.Infrastructure;

/// <summary>Записує в журнал час від старту процесу до першої появи екрана (для вимірювання холодного запуску).</summary>
internal static class StartupTimer
{
    private static readonly HashSet<string> Reported = [];

    public static void MarkReady(string screen)
    {
        lock (Reported)
        {
            if (!Reported.Add(screen))
            {
                return;
            }
        }

        var ms = (DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalMilliseconds;
        Android.Util.Log.Info("Lighthouse", $"LH_UI_READY screen={screen} ms={ms:0}");
    }
}
