using CommunityToolkit.Mvvm.Input;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.Platform;

namespace Nexode.App.ViewModels;

public sealed record LicenseItem(string Name, string License, string Path);

/// <summary>Rendered text width (UI font) for sorting lists by how wide their text is.</summary>
public static class TextWidth
{
    public static double Of(string text, double size = 13)
    {
        try
        {
            var ft = new Avalonia.Media.FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, Avalonia.Media.FlowDirection.LeftToRight,
                new Avalonia.Media.Typeface(Avalonia.Media.FontFamily.Default), size, null);
            return ft.WidthIncludingTrailingWhitespace;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException)
        {
            // No text platform (tests without UI): characters are a good enough measure.
            return text.Length * size * 0.55;
        }
    }
}

public sealed partial class AboutTabViewModel : TabViewModel
{
    public AboutTabViewModel()
    {
        Icon = "info";
        Refresh();
    }

    public override string Key => "about";
    public override TabViewModel Recreate() => new AboutTabViewModel();

    public string Product => AppHost.ProductName;
    public string Version => Loc.F("About.Version", AppHost.Version);
    public string Runtime => $".NET {Environment.Version} · {System.Runtime.InteropServices.RuntimeInformation.OSDescription} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}";
    public string DataPath => AppPaths.DataDirectory;
    public bool IsPortable => AppPaths.IsPortable;

    private static readonly LicenseItem[] AllLicenses =
    [
        new("Nexode RDM", "MIT", "LICENSE.md"),
        new(".NET", "MIT", "third-party/DOTNET.md"),
        new("Avalonia UI (incl. WebView)", "MIT", "third-party/AVALONIA.md"),
        new("ANGLE (Windows)", "BSD-3-Clause", "third-party/ANGLE.md"),
        new("SkiaSharp / HarfBuzzSharp", "MIT", "third-party/SKIASHARP.md"),
        new("CommunityToolkit.Mvvm", "MIT", "third-party/COMMUNITYTOOLKIT-MVVM.md"),
        new("Microsoft.Data.Sqlite", "MIT", "third-party/MICROSOFT-DATA-SQLITE.md"),
        new("SQLite / SQLitePCLRaw", "Public Domain / Apache-2.0", "third-party/SQLITE.md"),
        new("BouncyCastle", "MIT", "third-party/BOUNCYCASTLE.md"),
        new("SSH.NET", "MIT", "third-party/SSHNET.md"),
        new("Lucide icons", "ISC", "third-party/LUCIDE.md"),
        new("Inter (font)", "SIL OFL 1.1", "third-party/INTER-FONT.md"),
        new("System web views (not shipped)", "WebView2 / WebKit", "third-party/WEBVIEW-RUNTIMES.md")
    ];

    /// <summary>Short licenses first (MIT before Apache-2.0 …), within a license the narrow names first.</summary>
    public IReadOnlyList<LicenseItem> Licenses { get; } =
        [.. AllLicenses.OrderBy(l => Math.Round(TextWidth.Of(l.License, 11.5))).ThenBy(l => TextWidth.Of(l.Name)).ThenBy(l => l.Name, StringComparer.Ordinal)];

    public override void Refresh()
    {
        Title = Loc.T("Tab.About");
        OnPropertyChanged(nameof(Version));
    }

    [RelayCommand]
    private void OpenLicense(LicenseItem item)
    {
        var path = LicensePath(item);
        if (!File.Exists(path) || !Shell.Open(path)) Owner?.ShowToast(Loc.T("Toast.LicenseMissing"), true);
    }

    private static string LicensePath(LicenseItem item) =>
        System.IO.Path.Combine(AppPaths.LicensesDirectory, item.Path.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>Explorer with the license file selected (the folder when it is missing).</summary>
    [RelayCommand]
    private void RevealLicense(LicenseItem item)
    {
        var path = LicensePath(item);
        if (!Shell.Reveal(File.Exists(path) ? path : AppPaths.LicensesDirectory)) Owner?.ShowToast(Loc.T("Toast.LicenseMissing"), true);
    }

    [RelayCommand]
    private void OpenLicenseFolder()
    {
        if (!Directory.Exists(AppPaths.LicensesDirectory) || !Shell.Open(AppPaths.LicensesDirectory)) Owner?.ShowToast(Loc.T("Toast.LicenseMissing"), true);
    }

    [RelayCommand]
    private static void OpenRepository() => Shell.OpenWebUrl(AppHost.RepositoryUrl);

    [RelayCommand]
    private static void OpenWebsite() => Shell.OpenWebUrl(AppHost.WebsiteUrl);

    [RelayCommand]
    private static void OpenDataFolder() => Shell.Open(AppPaths.DataDirectory);
}
