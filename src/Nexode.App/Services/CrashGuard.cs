using Avalonia.Threading;
using Nexode.App.Localization;

namespace Nexode.App.Services;

/// <summary>
/// Last line of defense: unhandled exceptions are written to the local log (logs/nexode.log, no passwords: Nexode never
/// puts secrets into exception texts). Errors on the UI thread are reported with a toast and Nexode keeps running, so
/// open sessions are not lost; fatal errors on other threads still end the process, but leave a crash file.
/// </summary>
public static class CrashGuard
{
    private static int _recent;
    private static DateTime _window = DateTime.UtcNow;

    /// <summary>At process start (before Avalonia).</summary>
    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) WriteCrash("unhandled", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppLog.Write("unobserved task: " + Describe(e.Exception));
            e.SetObserved();
        };
    }

    /// <summary>After the dispatcher exists.</summary>
    public static void InstallUi()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            AppLog.Write("ui: " + Describe(e.Exception));
            if (e.Exception is OutOfMemoryException or InsufficientExecutionStackException) return;
            e.Handled = true;
            // A burst (an error in a render or timer loop) is logged, but only the first few are shown.
            var now = DateTime.UtcNow;
            if (now - _window > TimeSpan.FromMinutes(1))
            {
                _window = now;
                _recent = 0;
            }

            if (++_recent <= 3) AppHost.Windows.Toast(Loc.F("Error.Unexpected", e.Exception.GetType().Name), error: true);
        };
    }

    private static string Describe(Exception ex) => ex.ToString().ReplaceLineEndings(" | ");

    private static void WriteCrash(string kind, Exception ex)
    {
        AppLog.Write($"{kind}: {Describe(ex)}");
        try
        {
            File.WriteAllText(Path.Combine(AppPaths.LogDirectory, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt"),
                $"Nexode RDM {AppHost.Version} · {System.Runtime.InteropServices.RuntimeInformation.OSDescription}{Environment.NewLine}{ex}");
        }
        catch (Exception io) when (io is IOException or UnauthorizedAccessException)
        {
        }
    }
}
