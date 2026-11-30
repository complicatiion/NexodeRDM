using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.App.ViewModels;
using Nexode.App.ViewModels.Sessions;
using Nexode.Core.Model;
using static Nexode.App.Views.MenuBuilder;

namespace Nexode.App.Views;

/// <summary>v0.0.9: trash menu, entry menu for other views, quick actions, capture, password generator, side by side.</summary>
public partial class MainWindow
{
    /// <summary>The tree's context menu for one entry, anchored at another control (recent entries on the home page).</summary>
    public void ShowEntryMenu(Control anchor, Entry entry)
    {
        if (Vm is not { } vm) return;
        ShowFlyoutMenu(anchor, BuildEntryMenu(vm, [entry]), PlacementMode.Pointer);
    }

    // ------------------------------------------------------------------ trash

    private void TrashContext(object? sender, ContextRequestedEventArgs e)
    {
        if (Vm is not { } vm) return;
        e.Handled = true;
        var count = Ws.Deleted.Count();
        var empty = Item("Trash.Empty", "trash-2", () => _ = EmptyTrashAsync(), enabled: count > 0, danger: true);
        empty.Classes.Add("dangerfill");
        ShowFlyoutMenu((Control)sender!,
        [
            Item("Trash.Open", "trash-2", () => vm.OpenTrashCommand.Execute(null), bold: true),
            Item("Trash.RestoreAll", "rotate-ccw", () =>
            {
                var ids = Ws.Deleted.Select(d => d.Id).ToList();
                Ws.Restore(ids);
                vm.ShowToast(Loc.F("Trash.RestoredAll", ids.Count));
            }, enabled: count > 0),
            new Separator(),
            empty
        ], PlacementMode.RightEdgeAlignedBottom);
    }

    private async Task EmptyTrashAsync()
    {
        if (Vm is not { } vm) return;
        if (!await Dialog.ConfirmAsync(this, Loc.T("Trash.Empty"), Loc.T("Trash.EmptyConfirm"), Loc.T("Trash.Empty"), danger: true, icon: "trash-2")) return;
        vm.ShowToast(Loc.F("Toast.Purged", Ws.EmptyTrash()));
    }

    // ------------------------------------------------------------------ quick actions (remote session)

    private IEnumerable<SessionTabViewModel> ActiveSessions() => Vm?.Tabs.Selected switch
    {
        SplitTabViewModel split => split.Panes.ToList(),
        SessionTabViewModel s => [s],
        _ => []
    };

    private void QuickClose(object? sender, RoutedEventArgs e) => Vm?.CloseTabCommand.Execute(null);

    private void QuickSignOut(object? sender, RoutedEventArgs e) => _ = SignOutAsync(force: false);

    private void QuickForceSignOut(object? sender, RoutedEventArgs e) => _ = SignOutAsync(force: true);

    /// <summary>
    /// Signs the user of the active session out on the remote computer: RDP via logoff / reset session (Windows), terminals with "exit".
    /// Force ends the session at once (RDP: reset, unsaved work is lost; terminals: the connection is closed).
    /// </summary>
    private async Task SignOutAsync(bool force)
    {
        if (Vm is not { } vm || vm.Tabs.Selected is not { } tab) return;
        var sessions = ActiveSessions().ToList();
        if (sessions.Count == 0) return;
        var names = string.Join(", ", sessions.Select(s => s.Title));
        if (!await Dialog.ConfirmAsync(this, Loc.T(force ? "Quick.ForceSignOut" : "Quick.SignOut"), Loc.F(force ? "Quick.ForceSignOutText" : "Quick.SignOutText", names),
                Loc.T(force ? "Quick.ForceSignOut" : "Quick.SignOut"), danger: true, icon: force ? "user-round-x" : "log-out"))
            return;

        foreach (var s in sessions)
        {
            switch (s)
            {
                case RdpTabViewModel when s.Entry is { } entry:
                    await SignOutRdpAsync(vm, entry, force);
                    break;
                case TerminalTabViewModel term when !force && !term.IsEnded:
                    term.SendInput("exit\r"u8.ToArray());
                    break;
            }
        }

        // Terminals close themselves after "exit"; everything else (and force) closes the tab.
        if (force || sessions.Any(s => s is not TerminalTabViewModel)) vm.Tabs.Close(tab);
    }

    private static async Task SignOutRdpAsync(MainWindowViewModel vm, Entry entry, bool force)
    {
        var eff = Ws.Resolver.Resolve(entry);
        if (!OperatingSystem.IsWindows() || eff.Host is not { } host || eff.Username is not { } user)
        {
            vm.ShowToast(Loc.T("Quick.NoRdpSignOut"), true);
            return;
        }

        if (!SysAdmin.IsSafeHost(host))
        {
            vm.ShowToast(Loc.T("Admin.InvalidHost"), true);
            return;
        }

        var id = await SysAdmin.FindSessionAsync(host, user);
        if (id is null)
        {
            vm.ShowToast(Loc.F("Quick.NoSession", user, host), true);
            return;
        }

        var (ok, output) = await SysAdmin.EndSessionAsync(host, id.Value, force);
        vm.ShowToast(ok ? Loc.F(force ? "Quick.ResetDone" : "Quick.SignedOut", user, host) : Loc.F("Admin.Failed", output), !ok);
    }

    private void QuickCloseAll(object? sender, RoutedEventArgs e) => _ = CloseAllSessionsAsync();

    private async Task CloseAllSessionsAsync()
    {
        if (Vm is not { } vm) return;
        var tabs = vm.Tabs.Items.Where(t => t.IsSession).ToList();
        if (tabs.Count == 0) return;
        if (!await Dialog.ConfirmAsync(this, Loc.T("Quick.CloseAll"), Loc.F("Quick.CloseAllText", tabs.Count), Loc.T("Quick.CloseAll"), danger: true, icon: "circle-x")) return;
        foreach (var t in tabs) vm.Tabs.Close(t);
    }

    // ------------------------------------------------------------------ screenshot and recording

    private Control? CaptureTarget => AppHost.Settings.ScreenshotArea == "content" ? TabContent : null;

    private void TakeScreenshot(object? sender, RoutedEventArgs e) => _ = ScreenshotAsync();

    private async Task ScreenshotAsync()
    {
        if (Vm is not { } vm) return;
        try
        {
            var path = await Capture.ScreenshotAsync(this, CaptureTarget);
            vm.ShowToast(Loc.F("Capture.Saved", Path.GetFileName(path)));
            if (AppHost.Settings.ScreenshotOpen) MediaTabViewModel.OpenFile(path);
            foreach (var m in vm.Tabs.Items.OfType<MediaTabViewModel>()) m.Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            vm.ShowToast(Loc.F("Capture.Failed", ex.Message), true);
        }
    }

    private void ToggleRecording(object? sender, RoutedEventArgs e) => _ = ToggleRecordingAsync();

    private async Task ToggleRecordingAsync()
    {
        if (Vm is not { } vm || !OperatingSystem.IsWindows()) return;
        try
        {
            if (Capture.IsRecording)
            {
                var path = await Capture.StopRecordingAsync();
                if (path is not null) vm.ShowToast(Loc.F("Capture.RecordSaved", Path.GetFileName(path)));
                foreach (var m in vm.Tabs.Items.OfType<MediaTabViewModel>()) m.Refresh();
            }
            else
            {
                Capture.StartRecording(this, CaptureTarget);
                vm.ShowToast(Loc.T("Capture.RecordStarted"));
            }
        }
        catch (Exception ex) when (ex is IOException or System.Runtime.InteropServices.COMException or DllNotFoundException or EntryPointNotFoundException
                                       or UnauthorizedAccessException or InvalidOperationException)
        {
            vm.ShowToast(Loc.F("Capture.RecordFailed", ex.Message), true);
        }
    }

    private void CaptureContext(object? sender, ContextRequestedEventArgs e)
    {
        if (Vm is not { } vm) return;
        e.Handled = true;
        ShowFlyoutMenu((Control)sender!,
        [
            Item("Media.Title", "images", () => vm.OpenMediaCommand.Execute(null), bold: true),
            Item("Capture.OpenFolder", "folder-open", () => MediaTabViewModel.OpenFile(Directory.CreateDirectory(Capture.ScreenshotFolder).FullName)),
            new Separator(),
            Item("Capture.Settings", "settings", () => vm.OpenSettingsPage("capture"))
        ], PlacementMode.BottomEdgeAlignedRight);
    }

    // ------------------------------------------------------------------ password generator

    private void ShowPasswordGenerator(object? sender, RoutedEventArgs e) => _ = PasswordGeneratorAsync();

    public void OpenPasswordGenerator() => _ = PasswordGeneratorAsync();

    private async Task PasswordGeneratorAsync()
    {
        if (await Dialog.GeneratePasswordAsync(this, standalone: true) is not { Length: > 0 } pw) return;
        await AppHost.Clipboard.CopyAsync(this, pw, sensitive: true);
        Vm?.ShowToast(Loc.T("Generator.Copied"));
    }

    // ------------------------------------------------------------------ side by side

    /// <summary>
    /// Splits the screen: this window takes the left half, a second Nexode window (own tabs) the right half. With a second window
    /// already open, the two are arranged side by side.
    /// </summary>
    private void SideBySide(object? sender, RoutedEventArgs e)
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;
        var area = screen.WorkingArea;
        var half = area.Width / 2;
        var other = AppHost.Windows.Windows.FirstOrDefault(w => w != this) ?? AppHost.Windows.Open();
        Place(this, area.X, area.Y, half, area.Height, screen.Scaling);
        Place(other, area.X + half, area.Y, area.Width - half, area.Height, screen.Scaling);
        other.Activate();
    }

    private static void Place(Window w, int x, int y, int width, int height, double scaling)
    {
        w.WindowState = WindowState.Normal;
        w.Position = new Avalonia.PixelPoint(x, y);
        w.Width = width / scaling;
        w.Height = height / scaling;
    }
}
