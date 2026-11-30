using CommunityToolkit.Mvvm.Input;
using Nexode.App.Services;

namespace Nexode.App.ViewModels;

/// <summary>v0.1.1: rail buttons can be hidden (Settings → Appearance → Sidebar); backups page from the rail.</summary>
public sealed partial class MainWindowViewModel
{
    private static bool RailOn(string id) => !AppHost.Settings.RailHidden.Contains(id);

    public bool ShowRailAdmin => ShowSysAdmin && RailOn("admin");
    public bool ShowRailBackups => RailOn("backups");
    public bool ShowRailTrash => RailOn("trash");
    public bool ShowRailSettings => RailOn("settings");
    /// <summary>Divider above the bottom group (backups, trash).</summary>
    public bool ShowRailBottomDivider => ShowRailBackups || ShowRailTrash;
    /// <summary>Divider between the trash and the settings button.</summary>
    public bool ShowRailSettingsDivider => ShowRailSettings && ShowRailBottomDivider;

    public void RefreshRail()
    {
        foreach (var r in RailItems) r.IsShown = RailOn(r.Key);
        OnPropertyChanged(nameof(ShowRailAdmin));
        OnPropertyChanged(nameof(ShowRailBackups));
        OnPropertyChanged(nameof(ShowRailTrash));
        OnPropertyChanged(nameof(ShowRailSettings));
        OnPropertyChanged(nameof(ShowRailBottomDivider));
        OnPropertyChanged(nameof(ShowRailSettingsDivider));
    }

    [RelayCommand]
    private void OpenBackups()
    {
        var tab = Tabs.OpenOrFocus("backups", () => new BackupsTabViewModel());
        tab.Refresh();
    }
}
