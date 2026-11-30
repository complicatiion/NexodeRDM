using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Nexode.App.Services;

/// <summary>
/// Screenshots of the Nexode window (or the active tab) and local screen recordings (Windows: GDI capture + the H.264 encoder that ships
/// with Windows, no download). Files stay on this computer.
/// </summary>
public static partial class Capture
{
    public static string ScreenshotFolder
    {
        get
        {
            var s = AppHost.Settings.ScreenshotFolder;
            return string.IsNullOrWhiteSpace(s) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Nexode") : s;
        }
    }

    public static string RecordingFolder
    {
        get
        {
            var s = AppHost.Settings.RecordingFolder;
            var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(videos)) videos = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return string.IsNullOrWhiteSpace(s) ? Path.Combine(videos, "Nexode") : s;
        }
    }

    public static bool CanRecord => OperatingSystem.IsWindowsVersionAtLeast(6, 2);

    public static string NewName(string folder, string ext)
    {
        Directory.CreateDirectory(folder);
        var name = $"Nexode {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
        var path = Path.Combine(folder, name + ext);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{name} ({i}){ext}");
        return path;
    }

    /// <summary>Screen rectangle (device pixels) of the window client area or a control in it.</summary>
    public static PixelRect Area(Window window, Control? content)
    {
        Control target = content is { IsEffectivelyVisible: true, Bounds.Width: > 0 } ? content : window;
        var tl = target.PointToScreen(new Point(0, 0));
        var br = target.PointToScreen(new Point(target.Bounds.Width, target.Bounds.Height));
        return new PixelRect(tl, br);
    }

    /// <summary>Saves a PNG of the window or the active tab; returns the file path.</summary>
    public static async Task<string> ScreenshotAsync(Window window, Control? content)
    {
        var path = NewName(ScreenshotFolder, ".png");
        if (OperatingSystem.IsWindows())
        {
            var area = Area(window, content);
            // Let the click feedback and tooltips fade first.
            await Task.Delay(120);
            var pixels = await Task.Run(() => Gdi.Grab(area.X, area.Y, area.Width, area.Height, topDown: true, cursor: false, area.Width, area.Height));
            using var bmp = new WriteableBitmap(new PixelSize(area.Width, area.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (var fb = bmp.Lock())
            {
                for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                for (var y = 0; y < area.Height; y++) Marshal.Copy(pixels, y * area.Width * 4, fb.Address + y * fb.RowBytes, area.Width * 4);
            }

            bmp.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        else
        {
            // Other systems: render the Avalonia visual tree (embedded native views are not part of it).
            Control target = content is { Bounds.Width: > 0 } ? content : window;
            var scale = window.RenderScaling;
            var size = new PixelSize(Math.Max(1, (int)(target.Bounds.Width * scale)), Math.Max(1, (int)(target.Bounds.Height * scale)));
            using var rtb = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            rtb.Render(target);
            rtb.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        return path;
    }

    // ------------------------------------------------------------------ recording

    private static Recorder? _recorder;

    public static bool IsRecording => _recorder is not null;
    public static string? RecordingPath => _recorder?.Path;
    public static TimeSpan RecordingTime => _recorder?.Elapsed ?? TimeSpan.Zero;

    public static event Action? RecordingChanged;

    /// <summary>Starts recording the area of the window; throws when Media Foundation is not available (e.g. Windows N without the media pack).</summary>
    [SupportedOSPlatform("windows")]
    public static void StartRecording(Window window, Control? content)
    {
        if (_recorder is not null) return;
        var s = AppHost.Settings;
        var area = Area(window, content);
        var path = NewName(RecordingFolder, ".mp4");
        _recorder = Recorder.Start(path, area, s.RecordingHeight, Math.Clamp(s.RecordingFps, 5, 60), s.RecordingCursor);
        RecordingChanged?.Invoke();
    }

    /// <summary>Stops and finalizes the file; returns its path.</summary>
    public static async Task<string?> StopRecordingAsync()
    {
        var r = _recorder;
        if (r is null) return null;
        _recorder = null;
        try
        {
            await r.StopAsync();
        }
        finally
        {
            RecordingChanged?.Invoke();
        }

        return r.Path;
    }

    [SupportedOSPlatform("windows")]
    private sealed class Recorder
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly Stopwatch _clock = new();
        private Task _loop = Task.CompletedTask;
        private Exception? _error;

        public string Path { get; private init; } = "";
        public TimeSpan Elapsed => _clock.Elapsed;

        public static Recorder Start(string path, PixelRect area, int height, int fps, bool cursor)
        {
            int w = area.Width & ~1, h = area.Height & ~1;
            if (height > 0 && height < h)
            {
                w = (int)Math.Round(w * (height / (double)h)) & ~1;
                h = height & ~1;
            }

            var writer = new MfWriter(path, w, h, fps);
            var r = new Recorder { Path = path };
            r._clock.Start();
            r._loop = Task.Factory.StartNew(() => r.Run(writer, area, w, h, fps, cursor), TaskCreationOptions.LongRunning);
            return r;
        }

        private void Run(MfWriter writer, PixelRect area, int w, int h, int fps, bool cursor)
        {
            var frame = TimeSpan.FromSeconds(1.0 / fps);
            var next = TimeSpan.Zero;
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var at = _clock.Elapsed;
                    var pixels = Gdi.Grab(area.X, area.Y, area.Width & ~1, area.Height & ~1, topDown: false, cursor, w, h);
                    writer.Write(pixels, at.Ticks, frame.Ticks);
                    next += frame;
                    if (next < _clock.Elapsed) next = _clock.Elapsed; // fell behind: skip instead of catching up
                    var wait = next - _clock.Elapsed;
                    if (wait > TimeSpan.Zero) _cts.Token.WaitHandle.WaitOne(wait);
                }
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or ExternalException)
            {
                _error = ex;
            }
            finally
            {
                writer.Dispose();
            }
        }

        public async Task StopAsync()
        {
            await _cts.CancelAsync();
            await _loop;
            if (_error is not null) throw new IOException(_error.Message, _error);
        }
    }
}
