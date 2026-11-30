using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Nexode.App.Services;

/// <summary>One administration tool on the System administration page.</summary>
/// <param name="Remote">The tool can target another computer (the selected host).</param>
public sealed record AdminTool(string Id, string Icon, bool Admin, bool Remote, bool Available);

/// <summary>
/// Windows administration tools (consoles, terminals, hosts file, remote shutdown, remote sign-out). Programs are started with
/// arguments only, never with passwords; elevation goes through the normal UAC prompt.
/// </summary>
public static partial class SysAdmin
{
    private static string System32 => Environment.GetFolderPath(Environment.SpecialFolder.System);

    public static string HostsPath => OperatingSystem.IsWindows()
        ? Path.Combine(System32, "drivers", "etc", "hosts")
        : "/etc/hosts";

    public static IReadOnlyList<AdminTool> Tools()
    {
        var win = OperatingSystem.IsWindows();
        return
        [
            new("hosts", "file-pen", true, false, File.Exists(HostsPath)),
            new("shutdown", "power", true, true, win),
            new("compmgmt", "monitor-cog", true, true, win),
            new("services", "settings", true, true, win),
            new("eventvwr", "scroll-text", false, true, win),
            new("devmgmt", "cpu", true, false, win),
            new("gpmc", "network", true, false, win && File.Exists(Path.Combine(System32, "gpmc.msc"))),
            new("resmon", "activity", true, false, win),
            new("regedit", "folder-tree", true, false, win),
            new("control", "sliders-horizontal", false, false, win),
            new("powershell", "square-terminal", true, false, win || Which("pwsh") is not null),
            new("wt", "terminal", true, false, win && Which("wt.exe") is not null),
            new("cmd", "square-chevron-right", true, false, win),
            new("putty", "file-terminal", false, false, PuttyPath() is not null || win)
        ];
    }

    /// <summary>Starts a console or terminal; <paramref name="host"/> = target computer for remote-capable consoles (null = this computer).</summary>
    public static void Launch(string id, string? host, bool elevated)
    {
        host = string.IsNullOrWhiteSpace(host) ? null : host.Trim();
        if (host is not null && !IsSafeHost(host)) throw new ArgumentException("Invalid host name.", nameof(host));
        var (file, args) = id switch
        {
            "compmgmt" => ("mmc.exe", host is null ? "compmgmt.msc" : $"compmgmt.msc /computer:\\\\{host}"),
            "services" => ("mmc.exe", host is null ? "services.msc" : $"services.msc /computer:\\\\{host}"),
            "eventvwr" => ("eventvwr.exe", host ?? ""),
            "devmgmt" => ("mmc.exe", "devmgmt.msc"),
            "gpmc" => ("mmc.exe", "gpmc.msc"),
            "resmon" => ("resmon.exe", ""),
            "regedit" => ("regedit.exe", ""),
            "control" => ("control.exe", ""),
            "powershell" => (OperatingSystem.IsWindows() ? Which("pwsh.exe") ?? "powershell.exe" : "pwsh", OperatingSystem.IsWindows() ? "-NoExit -NoLogo" : ""),
            "wt" => ("wt.exe", ""),
            "cmd" => ("cmd.exe", ""),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };
        Start(file, args, elevated && OperatingSystem.IsWindows(), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    }

    /// <summary>Process start through the shell; with <paramref name="elevated"/> Windows asks via UAC. Cancelling UAC is not an error.</summary>
    public static bool Start(string file, string args, bool elevated, string? workingDir = null)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args) { UseShellExecute = true, WorkingDirectory = workingDir ?? "" };
            if (elevated) psi.Verb = "runas";
            Process.Start(psi)?.Dispose();
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return false; // UAC cancelled
        }
    }

    /// <summary>Host names and addresses only (no spaces, quotes or switches) – they end up on a command line.</summary>
    public static bool IsSafeHost(string host) => SafeHost().IsMatch(host);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.\-_:\[\]%]{0,252}$")]
    private static partial Regex SafeHost();

    public static string? Which(string exe)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim('"'), exe);
                if (File.Exists(p)) return p;
            }
            catch (ArgumentException)
            {
            }
        }

        if (OperatingSystem.IsWindows() && exe.Equals("wt.exe", StringComparison.OrdinalIgnoreCase))
        {
            var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "wt.exe");
            if (File.Exists(alias)) return alias;
        }

        return null;
    }

    public static string? PuttyPath()
    {
        if (Which(OperatingSystem.IsWindows() ? "putty.exe" : "putty") is { } p) return p;
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var path = Path.Combine(Environment.GetFolderPath(root), "PuTTY", "putty.exe");
            if (File.Exists(path)) return path;
        }

        return null;
    }

    // ------------------------------------------------------------------ hosts file

    /// <summary>Saves the hosts file: copy of the old file in the app's backup folder, then an elevated copy of the new content.</summary>
    public static async Task<bool> SaveHostsAsync(string content)
    {
        File.Copy(HostsPath, Path.Combine(AppPaths.BackupDirectory, $"hosts-{DateTime.Now:yyyyMMdd-HHmmss}.txt"), overwrite: true);
        var temp = Path.Combine(Path.GetTempPath(), $"nexode-hosts-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(temp, content.ReplaceLineEndings(OperatingSystem.IsWindows() ? "\r\n" : "\n"));
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var psi = new ProcessStartInfo("cmd.exe", $"/c copy /y \"{temp}\" \"{HostsPath}\" >nul") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                using var p = Process.Start(psi);
                if (p is null) return false;
                await p.WaitForExitAsync();
                return p.ExitCode == 0;
            }

            var psiLinux = new ProcessStartInfo("pkexec", ["cp", temp, HostsPath]) { UseShellExecute = false };
            using var pl = Process.Start(psiLinux);
            if (pl is null) return false;
            await pl.WaitForExitAsync();
            return pl.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return false;
        }
        finally
        {
            try { File.Delete(temp); } catch (IOException) { }
        }
    }

    // ------------------------------------------------------------------ remote computers

    /// <summary>shutdown.exe for another computer: "s" shut down, "r" restart, "a" abort a pending shutdown.</summary>
    public static async Task<(bool Ok, string Output)> ShutdownAsync(string host, string action, int delaySeconds, string? message, bool force)
    {
        if (!IsSafeHost(host)) return (false, "Invalid host name.");
        var args = new List<string> { "/" + action, "/m", "\\\\" + host };
        if (action != "a")
        {
            args.AddRange(["/t", Math.Clamp(delaySeconds, 0, 315360000).ToString(CultureInfo.InvariantCulture), "/d", "p:0:0"]);
            if (!string.IsNullOrWhiteSpace(message)) args.AddRange(["/c", message.Length > 500 ? message[..500] : message]);
            if (force) args.Add("/f");
        }

        return await RunAsync("shutdown.exe", args);
    }

    /// <summary>Session id of <paramref name="user"/> on <paramref name="host"/> (query session); null when not found.</summary>
    public static async Task<int?> FindSessionAsync(string host, string user)
    {
        var (ok, output) = await RunAsync("query.exe", ["session", user, "/server:" + host]);
        if (!ok && output.Length == 0) return null;
        foreach (var line in output.Split('\n').Skip(1))
        {
            // " rdp-tcp#3   admin   2  Active" / "             admin   3  Disc"
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.FindIndex(parts, p => p.Equals(user, StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && at + 1 < parts.Length && int.TryParse(parts[at + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) return id;
        }

        return null;
    }

    /// <summary>Signs a session out (logoff) or, with <paramref name="force"/>, resets it at once (unsaved work is lost).</summary>
    public static Task<(bool Ok, string Output)> EndSessionAsync(string host, int session, bool force) =>
        force
            ? RunAsync("reset.exe", ["session", session.ToString(CultureInfo.InvariantCulture), "/server:" + host])
            : RunAsync("logoff.exe", [session.ToString(CultureInfo.InvariantCulture), "/server:" + host]);

    private static async Task<(bool Ok, string Output)> RunAsync(string file, IEnumerable<string> args)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(System32, file)) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var output = await p.StandardOutput.ReadToEndAsync();
            var error = await p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            return (p.ExitCode == 0, (output + error).Trim());
        }
        catch (Win32Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
