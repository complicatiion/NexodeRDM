using System.Net.Http;
using System.Net.Http.Headers;
using Avalonia.Threading;
using Nexode.App.Localization;
using Nexode.Core.Updates;

namespace Nexode.App.Services;

/// <summary>
/// Optional check for a newer release on GitHub (opt-in, off by default). Sends one anonymous request to the GitHub API –
/// no identifiers, no data about the user. Nothing is downloaded or installed automatically. Pre-releases and drafts are
/// ignored ("releases/latest"); tags may be "0.1.1" or "v0.1.1".
/// </summary>
public static class UpdateCheck
{
    public const string ApiUrl = "https://api.github.com/repos/complicatiion/NexodeRDM/releases/latest";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static ReleaseInfo? Available { get; private set; }

    /// <summary>Raised on the UI thread after a check.</summary>
    public static event Action? Changed;

    /// <summary>The automatic check is on and its interval has passed (0 days = at every start).</summary>
    public static bool IsDue(AppSettings s, DateTime utcNow, bool atStart)
    {
        if (!s.UpdateCheck) return false;
        if (s.LastUpdateCheckUtc is not { } last) return true;
        if (s.UpdateIntervalDays <= 0) return atStart;
        // A little early is fine: a check at 9:00 should not wait for 9:05 next week.
        return utcNow - last >= TimeSpan.FromDays(s.UpdateIntervalDays) - TimeSpan.FromHours(1);
    }

    /// <summary>Checks now (<paramref name="force"/>) or when due. Returns the newer release or null.</summary>
    public static async Task<ReleaseInfo?> RunAsync(bool force = false, bool atStart = false)
    {
        var s = AppHost.Settings;
        if (!force && !IsDue(s, DateTime.UtcNow, atStart)) return Available;
        // One check at a time (start, timer and the button can meet).
        if (!await Gate.WaitAsync(0)) return Available;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NexodeRDM", AppHost.Version));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            var json = await http.GetStringAsync(ApiUrl).ConfigureAwait(false);
            var release = ReleaseInfo.Parse(json);
            Available = release is not null && ReleaseInfo.IsNewer(release.Version, AppHost.Version) ? release : null;
            Dispatcher.UIThread.Post(() =>
            {
                s.LastUpdateCheckUtc = DateTime.UtcNow;
                s.Save();
            });
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            AppLog.Write("update check: " + ex.GetType().Name);
            if (force) throw;
        }
        finally
        {
            Gate.Release();
        }

        Dispatcher.UIThread.Post(() => Changed?.Invoke());
        return Available;
    }
}

/// <summary>Runs the automatic check at start and, while Nexode keeps running (tray), whenever the interval has passed.</summary>
public static class UpdateScheduler
{
    private static DispatcherTimer? _timer;

    public static void Start()
    {
        _timer ??= new DispatcherTimer(TimeSpan.FromHours(3), DispatcherPriority.Background, (_, _) => Kick());
        _timer.Start();
        Run(atStart: true);
    }

    /// <summary>Checks when due (after switching the check on, from the timer).</summary>
    public static void Kick() => Run(atStart: false);

    private static void Run(bool atStart)
    {
        if (!UpdateCheck.IsDue(AppHost.Settings, DateTime.UtcNow, atStart)) return;
        var known = UpdateCheck.Available?.Version;
        _ = Task.Run(async () =>
        {
            if (await UpdateCheck.RunAsync(atStart: atStart) is { } release && release.Version != known && release.Version != AppHost.Settings.SkippedVersion)
            {
                Dispatcher.UIThread.Post(() => AppHost.Windows.Toast(Loc.F("Update.Available", release.Version)));
            }
        });
    }
}
