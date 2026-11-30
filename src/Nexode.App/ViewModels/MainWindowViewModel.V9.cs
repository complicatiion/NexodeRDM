using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Nexode.App.Localization;
using Nexode.App.Services;

namespace Nexode.App.ViewModels;

/// <summary>v0.0.9 window tools: quick actions, capture, password generator, system administration, media gallery.</summary>
public sealed partial class MainWindowViewModel
{
    private DispatcherTimer? _recordTimer;

    public bool ShowQuickActions => Features.On(Features.QuickActions);
    public bool ShowCapture => Features.On(Features.Capture);
    public bool ShowRecord => Features.On(Features.Capture) && Capture.CanRecord;
    public bool ShowPasswordGen => Features.On(Features.PasswordGen);
    public bool ShowSysAdmin => Features.On(Features.SysAdmin);
    public bool HasActiveSession => Tabs.Selected is Sessions.SessionTabViewModel { IsEnded: false } or Sessions.SplitTabViewModel;
    public bool IsRecording => Capture.IsRecording;
    public string RecordIcon => IsRecording ? "circle-stop" : "video";
    public string RecordTip => IsRecording ? Loc.F("Capture.Stop", Capture.RecordingTime.ToString(@"mm\:ss")) : Loc.T("Capture.RecordTip");

    private void InitTools()
    {
        Tabs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TabsViewModel.Selected)) OnPropertyChanged(nameof(HasActiveSession));
        };
        Capture.RecordingChanged += OnRecordingChanged;
    }

    private void RefreshTools()
    {
        OnPropertyChanged(nameof(ShowQuickActions));
        OnPropertyChanged(nameof(ShowCapture));
        OnPropertyChanged(nameof(ShowRecord));
        OnPropertyChanged(nameof(ShowPasswordGen));
        OnPropertyChanged(nameof(ShowSysAdmin));
    }

    /// <summary>Session state changed (connected, ended): quick actions follow.</summary>
    public void SessionStateChanged() => OnPropertyChanged(nameof(HasActiveSession));

    private void OnRecordingChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (Capture.IsRecording)
        {
            _recordTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => OnPropertyChanged(nameof(RecordTip)));
            _recordTimer.Start();
        }
        else
        {
            _recordTimer?.Stop();
        }

        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(RecordIcon));
        OnPropertyChanged(nameof(RecordTip));
    });

    [RelayCommand]
    private void OpenSysAdmin() => Tabs.OpenOrFocus("sysadmin", () => new SysAdminTabViewModel(SysAdminTabViewModel.SelectedHost(this)));

    [RelayCommand]
    private void OpenMedia()
    {
        var tab = Tabs.OpenOrFocus("media", () => new MediaTabViewModel());
        tab.Refresh();
    }
}
