using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;

namespace Nexode.App.Services;

/// <summary>
/// Windows transparency effects (Settings → Appearance, off by default): Mica on Windows 11, acrylic blur on Windows 10.
/// Window, rail and panels become semi-transparent only where the system really applies the effect; with Windows
/// transparency switched off or energy saver on, the solid palette is used. Dialogs and popups always stay opaque.
/// </summary>
public static partial class Backdrop
{
    private static readonly string[] Keys = ["B.BgWindow", "B.BgRail", "B.BgPanel", "B.BgContent"];
    private static bool _registered;

    /// <summary>Windows 11 (build 22000+) supports the Mica system backdrop.</summary>
    public static bool MicaSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Acrylic needs Windows 10 1803 (build 17134) or newer.</summary>
    public static bool Supported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134);

    /// <summary>The switch is on and Windows allows the effect right now.</summary>
    public static bool Active => AppHost.Settings.Transparency && Supported && SystemAllows();

    public static void ApplyAll(ThemeService theme)
    {
        if (!_registered)
        {
            _registered = true;
            Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) => Apply(w, AppHost.Theme));
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            foreach (var w in desktop.Windows) Apply(w, theme);
        }
    }

    /// <summary>Main windows only: dialogs, the tray menu and popups keep opaque surfaces for readability.</summary>
    private static bool Eligible(Window w) => w is Views.MainWindow;

    public static void Apply(Window window, ThemeService? theme)
    {
        if (theme is null || !Eligible(window)) return;
        if (Active)
        {
            window.TransparencyLevelHint = MicaSupported
                ? [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]
                : [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None];
            if (!window.Classes.Contains("backdrop-watch"))
            {
                window.Classes.Add("backdrop-watch");
                window.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TopLevel.ActualTransparencyLevelProperty) Overrides(window, AppHost.Theme);
                };
            }
        }
        else
        {
            window.TransparencyLevelHint = [];
        }

        Overrides(window, theme);
    }

    /// <summary>Local brush overrides on the window, so dialogs and popups elsewhere keep opaque surfaces.</summary>
    private static void Overrides(Window window, ThemeService theme)
    {
        var level = window.ActualTransparencyLevel;
        var active = Active && (level == WindowTransparencyLevel.Mica || level == WindowTransparencyLevel.AcrylicBlur);
        if (!active)
        {
            foreach (var k in Keys) window.Resources.Remove(k);
            window.ClearValue(Window.BackgroundProperty);
            return;
        }

        var p = theme.Palette;
        var mica = level == WindowTransparencyLevel.Mica;
        // Acrylic is brighter than Mica: a little more tint keeps text contrast the same.
        window.Resources["B.BgWindow"] = Brushes.Transparent;
        window.Resources["B.BgRail"] = new SolidColorBrush(ThemeService.ToColor(p["BgRail"], mica ? (byte)0x00 : (byte)0x40));
        window.Resources["B.BgPanel"] = new SolidColorBrush(ThemeService.ToColor(p["BgPanel"], mica ? (byte)0x60 : (byte)0x90));
        window.Resources["B.BgContent"] = new SolidColorBrush(ThemeService.ToColor(p["BgContent"], mica ? (byte)0xC8 : (byte)0xD8));
        window.Background = Brushes.Transparent;
    }

    /// <summary>Windows "Transparency effects" is on and energy saver is off.</summary>
    private static bool SystemAllows()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("EnableTransparency") is int t && t == 0) return false;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
        }

        // SYSTEM_POWER_STATUS.SystemStatusFlag bit 0: battery saver on.
        return !(GetSystemPowerStatus(out var status) && (status.SystemStatusFlag & 1) != 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);
}
