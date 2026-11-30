using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Platform.Storage;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.App.Views;

namespace Nexode.App.ViewModels;

/// <summary>v0.0.9 settings: screenshots and recordings, data source maintenance, list export.</summary>
public sealed partial class SettingsTabViewModel
{
    public static IReadOnlyList<int> RecordingHeights { get; } = [0, 1080, 720, 480];
    public static IReadOnlyList<int> RecordingRates { get; } = [15, 24, 30, 60];

    [ObservableProperty] private string _screenshotFolderText = "";
    [ObservableProperty] private string _recordingFolderText = "";
    [ObservableProperty] private bool _screenshotContentOnly;
    [ObservableProperty] private bool _screenshotOpen;
    [ObservableProperty] private int _recordingHeightIndex;
    [ObservableProperty] private int _recordingFpsIndex;
    [ObservableProperty] private bool _recordingCursor;

    public bool CanRecord => Capture.CanRecord;
    public bool CaptureEnabled => Features.On(Features.Capture);

    public IReadOnlyList<string> RecordingHeightNames =>
        RecordingHeights.Select(h => h == 0 ? Loc.T("Capture.Original") : h + "p").ToList();

    public IReadOnlyList<string> RecordingRateNames => RecordingRates.Select(r => Loc.F("Capture.Fps", r)).ToList();

    private void LoadCapture()
    {
        ScreenshotFolderText = Capture.ScreenshotFolder;
        RecordingFolderText = Capture.RecordingFolder;
        ScreenshotContentOnly = S.ScreenshotArea == "content";
        ScreenshotOpen = S.ScreenshotOpen;
        RecordingHeightIndex = Math.Max(0, RecordingHeights.ToList().IndexOf(S.RecordingHeight));
        RecordingFpsIndex = Math.Max(0, RecordingRates.ToList().IndexOf(S.RecordingFps));
        RecordingCursor = S.RecordingCursor;
    }

    partial void OnScreenshotContentOnlyChanged(bool value)
    {
        if (_loading) return;
        S.ScreenshotArea = value ? "content" : "window";
        Save();
    }

    partial void OnScreenshotOpenChanged(bool value)
    {
        if (_loading) return;
        S.ScreenshotOpen = value;
        Save();
    }

    partial void OnRecordingHeightIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        S.RecordingHeight = RecordingHeights[Math.Min(value, RecordingHeights.Count - 1)];
        Save();
    }

    partial void OnRecordingFpsIndexChanged(int value)
    {
        if (_loading || value < 0) return;
        S.RecordingFps = RecordingRates[Math.Min(value, RecordingRates.Count - 1)];
        Save();
    }

    partial void OnRecordingCursorChanged(bool value)
    {
        if (_loading) return;
        S.RecordingCursor = value;
        Save();
    }

    [RelayCommand]
    private async Task ChooseCaptureFolder(string which)
    {
        if (Owner?.Window is not { } w) return;
        var current = which == "video" ? Capture.RecordingFolder : Capture.ScreenshotFolder;
        Directory.CreateDirectory(current);
        var start = await w.StorageProvider.TryGetFolderFromPathAsync(current);
        var picked = await w.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Loc.T("Capture.ChooseFolder"), SuggestedStartLocation = start });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        if (which == "video") S.RecordingFolder = path;
        else S.ScreenshotFolder = path;
        Save();
        LoadCapture();
    }

    [RelayCommand]
    private void ResetCaptureFolder(string which)
    {
        if (which == "video") S.RecordingFolder = "";
        else S.ScreenshotFolder = "";
        Save();
        LoadCapture();
    }

    [RelayCommand]
    private void OpenCaptureFolder(string which)
    {
        var path = which == "video" ? Capture.RecordingFolder : Capture.ScreenshotFolder;
        MediaTabViewModel.OpenFile(Directory.CreateDirectory(path).FullName);
    }

    [RelayCommand]
    private void OpenGallery() => Owner?.OpenMediaCommand.Execute(null);

    // ------------------------------------------------------------------ data source maintenance

    [RelayCommand]
    private async Task CheckIntegrity()
    {
        if (Ws.Store is not { } store || Owner?.Window is not { } w) return;
        Busy = true;
        try
        {
            var result = await Task.Run(store.CheckIntegrity);
            var ok = result.Trim() == "ok";
            await Dialog.InfoAsync(w, Loc.T("Source.Integrity"), ok ? Loc.F("Source.IntegrityOk", Ws.Info?.Name) : Loc.F("Source.IntegrityBad", result),
                ok ? "badge-check" : "triangle-alert");
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            Owner?.ShowToast(ex.Message, true);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private async Task CompactSource()
    {
        if (Ws.Store is not { } store || Ws.IsReadOnly) return;
        Busy = true;
        try
        {
            Ws.BackupNow();
            var saved = await Task.Run(store.Compact);
            Owner?.ShowToast(Loc.F("Source.Compacted", FormatSize(saved)));
            OnPropertyChanged(nameof(ActiveSize));
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            Owner?.ShowToast(ex.Message, true);
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private void RevealSource()
    {
        if (Ws.Store?.Path is { } path) MediaTabViewModel.Reveal(path);
    }

    [RelayCommand]
    private Task ExportList() => Owner?.Actions.ExportListAsync([]) ?? Task.CompletedTask;
}
