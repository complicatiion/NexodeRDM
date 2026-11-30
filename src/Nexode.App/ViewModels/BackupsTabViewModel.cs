using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.App.Views;
using Nexode.Platform;

namespace Nexode.App.ViewModels;

/// <summary>Backups of the active data source (rail button "Backups", off by default): create, restore, delete, open the folder.</summary>
public sealed partial class BackupsTabViewModel : TabViewModel
{
    public BackupsTabViewModel()
    {
        Icon = "archive";
        Refresh();
    }

    public override string Key => "backups";
    public override bool RefreshWhenHidden => false;
    public override TabViewModel Recreate() => new BackupsTabViewModel();

    public ObservableCollection<BackupItem> Items { get; } = [];
    public bool IsEmpty => Items.Count == 0;
    public string SourceText => Loc.F("Backup.PageInfo", AppHost.Workspace.Info?.Name ?? "", AppHost.Settings.BackupKeep);
    private static string Folder => AppHost.Workspace.Store is { } st ? DataSources.BackupFolder(st.Id) : AppPaths.BackupDirectory;

    public override void Refresh()
    {
        Title = Loc.T("Backup.Title");
        Items.Clear();
        foreach (var f in DataSources.Backups()) Items.Add(new BackupItem(f));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SourceText));
    }

    [RelayCommand]
    private void BackupNow()
    {
        try
        {
            var file = AppHost.Workspace.BackupNow();
            Owner?.ShowToast(Loc.F("Toast.BackupDone", Path.GetFileName(file)));
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or UnauthorizedAccessException)
        {
            Owner?.ShowToast(ex.Message, true);
        }

        Refresh();
    }

    [RelayCommand]
    private async Task Restore(BackupItem item)
    {
        if (Owner?.Window is not { } window) return;
        if (!await Dialog.ConfirmAsync(window, Loc.T("Backup.Restore"), Loc.F("Backup.RestoreConfirm", item.When), Loc.T("Backup.Restore"), icon: "history")) return;
        try
        {
            await DataSources.RestoreAsync(window, item.File);
            Owner.ShowToast(Loc.T("Toast.Restored"));
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException or UnauthorizedAccessException)
        {
            await Dialog.InfoAsync(window, Loc.T("Backup.Restore"), ex.Message, "circle-alert");
        }

        Refresh();
    }

    [RelayCommand]
    private async Task Delete(BackupItem item)
    {
        if (Owner?.Window is not { } window) return;
        if (!await Dialog.ConfirmAsync(window, Loc.T("Backup.Delete"), Loc.F("Backup.DeleteConfirm", item.When), Loc.T("Backup.Delete"), danger: true, icon: "trash-2")) return;
        try
        {
            item.File.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Owner.ShowToast(ex.Message, true);
        }

        Refresh();
    }

    [RelayCommand]
    private void OpenFolder() => Shell.Open(Directory.CreateDirectory(Folder).FullName);

    [RelayCommand]
    private void OpenSettings() => Owner?.OpenSettingsPage("data");
}
