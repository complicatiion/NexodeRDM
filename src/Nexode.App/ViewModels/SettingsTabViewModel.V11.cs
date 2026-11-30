using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.App.Views;

namespace Nexode.App.ViewModels;

/// <summary>v0.1.1: quick settings, data sources and updates pages, transparency, sidebar switches.</summary>
public sealed partial class SettingsTabViewModel
{
    /// <summary>Settings pages in tab order (ids for <see cref="PageOf"/>).</summary>
    public static readonly string[] Pages =
    [
        "quick", "appearance", "behavior", "startup", "home", "features", "dashboard", "security", "sources", "data", "categories", "environments",
        "profiles", "integration", "diagnostics", "capture", "updates", "about"
    ];

    public static int PageOf(string? page) => Math.Max(0, Array.IndexOf(Pages, page ?? "quick"));

    public static int DiagnosticsPage => PageOf("diagnostics");
    public static int CapturePage => PageOf("capture");

    /// <summary>Rail buttons that can be hidden (Settings stays reachable via menu, palette and Ctrl+,).</summary>
    public static readonly (string Id, string TitleKey, string Icon)[] RailButtons =
    [
        ("connections", "Rail.Connections", "folder-tree"), ("favorites", "Rail.Favorites", "heart"), ("profiles", "Rail.Profiles", "layers"),
        ("recent", "Rail.Recent", "history"), ("admin", "Admin.Title", "shield-check"), ("backups", "Backup.Title", "archive"),
        ("trash", "Tab.Trash", "trash-2"), ("settings", "Tab.Settings", "settings")
    ];

    public ObservableCollection<LayoutItem> RailOptions { get; } = [];
    public IReadOnlyList<OptionItem> UpdateIntervals { get; } = [new("Update.EveryStart", "rocket"), new("Update.Daily", "calendar-days"), new("Update.Weekly", "calendar")];
    private static readonly int[] IntervalDays = [0, 1, 7];

    [ObservableProperty] private bool _transparency;
    [ObservableProperty] private int _updateIntervalIndex;

    public bool TransparencySupported => Backdrop.Supported;
    public string TransparencyInfo => Loc.T(Backdrop.MicaSupported ? "Settings.TransparencyInfoMica" : "Settings.TransparencyInfo");
    public string LastUpdateCheckText => S.LastUpdateCheckUtc is { } t
        ? Loc.F("Update.LastCheck", t.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        : Loc.T("Update.NeverChecked");
    public string UpdateStatusText => !UpdateCheck ? Loc.T("Update.StatusOff") : UpdateAvailable ? Loc.T("Update.StatusAvailable") : Loc.T("Update.StatusOn");
    public string CurrentVersionText => Loc.F("About.Version", AppHost.Version);

    private void LoadV11()
    {
        Transparency = S.Transparency;
        UpdateIntervalIndex = Math.Max(0, Array.IndexOf(IntervalDays, S.UpdateIntervalDays) is var i and >= 0 ? i : 2);
        RailOptions.Clear();
        foreach (var (id, key, icon) in RailButtons)
        {
            var item = new LayoutItem(id, key, icon) { IsShown = !S.RailHidden.Contains(id) };
            item.Changed = SaveRail;
            RailOptions.Add(item);
        }
    }

    private void RelocalizeV11()
    {
        foreach (var o in UpdateIntervals) o.Relocalize();
        foreach (var r in RailOptions) r.Relocalize();
        OnPropertyChanged(nameof(TransparencyInfo));
        OnUpdateInfoChanged();
    }

    private void OnUpdateInfoChanged()
    {
        OnPropertyChanged(nameof(LastUpdateCheckText));
        OnPropertyChanged(nameof(UpdateStatusText));
        OnPropertyChanged(nameof(UpdateAvailable));
        OnPropertyChanged(nameof(CurrentVersionText));
    }

    partial void OnTransparencyChanged(bool value)
    {
        if (_loading) return;
        S.Transparency = value;
        Save(theme: true);
    }

    partial void OnUpdateIntervalIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        S.UpdateIntervalDays = IntervalDays[Math.Clamp(value, 0, IntervalDays.Length - 1)];
        Save();
    }

    private void SaveRail()
    {
        if (_loading) return;
        S.RailHidden = RailOptions.Where(r => !r.IsShown).Select(r => r.Id).ToList();
        Save();
        foreach (var vm in AppHost.Windows.ViewModels) vm.RefreshRail();
    }

    [RelayCommand]
    private void RailReset()
    {
        S.RailHidden = ["backups"];
        Save();
        _loading = true;
        LoadV11();
        _loading = false;
        foreach (var vm in AppHost.Windows.ViewModels) vm.RefreshRail();
    }

    /// <summary>
    /// Switching the automatic check on is an explicit opt-in: Nexode asks once (Yes/No) before it contacts GitHub.
    /// "No" leaves the switch off.
    /// </summary>
    private void ConfirmUpdateOptIn()
    {
        Dispatcher.UIThread.Post(async () =>
        {
            var ok = Owner?.Window is { } w && await Dialog.ConfirmAsync(w, Loc.T("Update.OptInTitle"), Loc.T("Update.OptInText"), Loc.T("Yes"), icon: "cloud-download");
            _loading = true;
            UpdateCheck = ok;
            _loading = false;
            S.UpdateCheck = ok;
            S.Save();
            OnUpdateInfoChanged();
            if (ok) UpdateScheduler.Kick();
        });
    }

    [RelayCommand]
    private void OpenReleasesPage() => Nexode.Platform.Shell.OpenWebUrl(AppHost.RepositoryUrl + "/releases");
}
