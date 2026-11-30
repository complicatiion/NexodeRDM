using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nexode.App.Controls;
using Nexode.App.Localization;
using Nexode.App.Services;

namespace Nexode.App.Views;

/// <summary>Dialogs of the System administration page: hosts file, remote shutdown, PuTTY sessions.</summary>
public static class AdminDialogs
{
    /// <summary>Hosts file editor; saving asks for administrator rights (UAC) and keeps a copy of the old file in the backups.</summary>
    public static async Task HostsAsync(MainWindow owner)
    {
        string text;
        try
        {
            text = await File.ReadAllTextAsync(SysAdmin.HostsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Dialog.InfoAsync(owner, Loc.T("Admin.hosts"), ex.Message, "circle-alert");
            return;
        }

        var box = new TextBox
        {
            Text = text, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Classes = { "mono" }, FontSize = 13, Height = 420,
            VerticalContentAlignment = VerticalAlignment.Top
        };
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new PathPill { Text = SysAdmin.HostsPath });
        panel.Children.Add(box);
        panel.Children.Add(DialogWindow.Text(Loc.T("Admin.HostsHint"), muted: true));
        var dlg = new DialogWindow(Loc.T("Admin.hosts"), "file-pen", 760) { Body = panel };
        dlg.AddButton(Loc.T("Cancel"), "x", false, false, null, null);
        dlg.AddAsyncButton(Loc.T("Save"), "save", async () =>
        {
            try
            {
                if (await SysAdmin.SaveHostsAsync(box.Text ?? "")) return true;
                owner.Vm?.ShowToast(Loc.T("Admin.HostsNotSaved"), true);
                return false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                owner.Vm?.ShowToast(ex.Message, true);
                return false;
            }
        }, "ok");
        if (await dlg.ShowDialog<object?>(owner) is "ok") owner.Vm?.ShowToast(Loc.T("Admin.HostsSaved"));
    }

    /// <summary>Shut down, restart or abort for another computer (shutdown.exe /m).</summary>
    public static async Task ShutdownAsync(MainWindow owner, string target)
    {
        var host = new TextBox { Text = target, PlaceholderText = "server01.example.com", Classes = { "mono" } };
        var action = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, SelectedIndex = 1 };
        foreach (var k in new[] { "Admin.ShutdownOff", "Admin.ShutdownRestart", "Admin.ShutdownAbort" }) action.Items.Add(Loc.T(k));
        var delay = new NumericUpDown { Minimum = 0, Maximum = 86400, Value = 60, FormatString = "0", Increment = 30 };
        var message = new TextBox { PlaceholderText = Loc.T("Admin.ShutdownMessage"), MaxLength = 500 };
        var force = new CheckBox { Content = Loc.T("Admin.ShutdownForce") };
        action.SelectionChanged += (_, _) => delay.IsEnabled = message.IsEnabled = force.IsEnabled = action.SelectedIndex != 2;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("130,*"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto"), RowSpacing = 10 };
        void Row(int r, string label, Control c)
        {
            var l = new TextBlock { Text = Loc.T(label), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r);
            Grid.SetRow(c, r);
            Grid.SetColumn(c, 1);
            grid.Children.Add(l);
            grid.Children.Add(c);
        }

        Row(0, "Admin.Computer", host);
        Row(1, "Admin.ShutdownAction", action);
        Row(2, "Admin.ShutdownDelay", delay);
        Row(3, "Admin.ShutdownComment", message);
        Grid.SetRow(force, 4);
        Grid.SetColumn(force, 1);
        grid.Children.Add(force);

        var dlg = new DialogWindow(Loc.T("Admin.shutdown"), "power", 520) { Body = grid };
        dlg.AddButton(Loc.T("Cancel"), "x", false, false, null, null);
        dlg.AddAsyncButton(Loc.T("Admin.ShutdownRun"), "power", async () =>
        {
            var name = host.Text?.Trim() ?? "";
            if (!SysAdmin.IsSafeHost(name))
            {
                owner.Vm?.ShowToast(Loc.T("Admin.InvalidHost"), true);
                return false;
            }

            var code = action.SelectedIndex switch { 0 => "s", 2 => "a", _ => "r" };
            if (code != "a" && !await Dialog.ConfirmAsync(owner, Loc.T("Admin.shutdown"), Loc.F("Admin.ShutdownConfirm", name), Loc.T("Admin.ShutdownRun"), danger: true, icon: "power"))
                return false;
            var (ok, output) = await SysAdmin.ShutdownAsync(name, code, (int)(delay.Value ?? 0), message.Text, force.IsChecked == true);
            owner.Vm?.ShowToast(ok ? Loc.F("Admin.ShutdownSent", name) : Loc.F("Admin.Failed", output), !ok);
            return ok;
        }, "ok");
        await dlg.ShowDialog<object?>(owner);
    }

    /// <summary>PuTTY sessions of this user: start (putty -load), import into Nexode, open PuTTY.</summary>
    public static async Task PuttyAsync(MainWindow owner)
    {
        var sessions = Nexode.Platform.PuttySessions.Read();
        var exe = SysAdmin.PuttyPath();
        var list = new StackPanel { Spacing = 4 };
        foreach (var (raw, values) in sessions)
        {
            var name = Uri.UnescapeDataString(raw);
            values.TryGetValue("HostName", out var host);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Height = 38 };
            row.Children.Add(new LineIcon { Icon = "file-terminal", Size = 16, Margin = new Thickness(2, 0, 10, 0) });
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = host ?? "", Classes = { "muted", "small" } });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var start = new Button { Classes = { "icon", "accenticon" }, Content = new LineIcon { Icon = "play", Size = 16 }, IsEnabled = exe is not null };
            ToolTip.SetTip(start, Loc.T("Admin.PuttyStart"));
            start.Click += (_, _) =>
            {
                // Saved session only; credentials are never passed on the command line.
                if (exe is not null) SysAdmin.Start(exe, $"-load \"{name.Replace("\"", "")}\"", elevated: false);
            };
            Grid.SetColumn(start, 2);
            row.Children.Add(start);
            list.Children.Add(row);
        }

        if (sessions.Count == 0) list.Children.Add(DialogWindow.Text(Loc.T("Admin.PuttyNone"), muted: true));
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(exe is null ? DialogWindow.Text(Loc.T("Admin.PuttyMissing"), muted: true) : new PathPill { Text = exe });
        panel.Children.Add(new ScrollViewer { MaxHeight = 380, Content = list });
        panel.Children.Add(DialogWindow.Text(Loc.T("Admin.PuttyHint"), muted: true));

        var dlg = new DialogWindow(Loc.T("Admin.putty"), "file-terminal", 560) { Body = panel };
        dlg.AddButton(Loc.T("Close"), "x", false, false, null, null);
        if (sessions.Count > 0) dlg.AddButton(Loc.T("Admin.PuttyImport"), "file-down", false, false, null, "import");
        dlg.AddButton(Loc.T("Admin.PuttyOpen"), "external-link", true, false, () => exe is not null && SysAdmin.Start(exe, "", false), "open");
        if (await dlg.ShowDialog<object?>(owner) is "import" && owner.Vm is { } vm)
            await vm.Actions.ImportPuttyAsync();
    }
}
