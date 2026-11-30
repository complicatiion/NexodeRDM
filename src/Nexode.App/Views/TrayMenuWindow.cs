using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nexode.App.Controls;

namespace Nexode.App.Views;

/// <summary>One line of the tray menu (null text = separator).</summary>
public sealed record TrayMenuItem(string? Text, string? Icon = null, Action? Click = null, bool Enabled = true, IReadOnlyList<TrayMenuItem>? Children = null);

/// <summary>
/// Tray menu as an own popup window in the app theme (Windows): theme surface and border, accent hover, icons, sub lists
/// that open in place. Placed with its corner at the cursor inside the work area; closes on click outside, Escape or a pick.
/// </summary>
public sealed class TrayMenuWindow : Window
{
    private const double MenuWidth = 260;
    private readonly Border _frame;

    public TrayMenuWindow(IReadOnlyList<TrayMenuItem> items)
    {
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = false;
        Topmost = true;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Transparent;
        // Rounded corners need a transparent window; without it the frame is square on the theme surface.
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None];
        Classes.Add("traymenu");

        var list = new StackPanel { Spacing = 1 };
        foreach (var c in Build(items, 0)) list.Children.Add(c);
        _frame = new Border
        {
            Width = MenuWidth,
            Padding = new Thickness(5),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = list, MaxHeight = 560, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }
        };
        _frame.Bind(Border.BackgroundProperty, this.GetResourceObservable("B.SurfaceCard"));
        _frame.Bind(Border.BorderBrushProperty, this.GetResourceObservable("B.BorderStrong"));
        Content = _frame;

        Deactivated += (_, _) => Close();
        KeyDown += OnKey;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == ActualTransparencyLevelProperty && ActualTransparencyLevel == WindowTransparencyLevel.None)
                _frame.CornerRadius = new CornerRadius(0);
        };
    }

    /// <summary>Opens the menu with its bottom-right corner at the cursor (pixels), moved inside the work area of that screen.</summary>
    public void ShowAt(int x, int y)
    {
        // Shown invisible first: the real size (styles, scaling) is known only once the window has a layout.
        Opacity = 0;
        Position = new PixelPoint(x, y);
        Opened += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            Place(x, y);
            Opacity = 1;
            Activate();
            FirstButton(this)?.Focus(NavigationMethod.Directional);
        }, DispatcherPriority.Render);
        Show();
    }

    /// <summary>Taskbar at the bottom/right: opens up and to the left; at the top/left the clamp moves it down/right.</summary>
    private void Place(int x, int y)
    {
        var screen = Screens.ScreenFromPoint(new PixelPoint(x, y)) ?? Screens.Primary;
        var scale = screen?.Scaling ?? RenderScaling;
        var w = (int)Math.Ceiling(Bounds.Width * scale);
        var h = (int)Math.Ceiling(Bounds.Height * scale);
        var area = screen?.WorkingArea ?? new PixelRect(x - w, y - h, w, h);
        var left = Math.Clamp(x - w, area.X, Math.Max(area.X, area.Right - w));
        var top = Math.Clamp(y - h, area.Y, Math.Max(area.Y, area.Bottom - h));
        Position = new PixelPoint(left, top);
    }

    private IEnumerable<Control> Build(IReadOnlyList<TrayMenuItem> items, int depth)
    {
        foreach (var item in items)
        {
            if (item.Text is null)
            {
                yield return new Border { Classes = { "divider" }, Margin = new Thickness(8, 4) };
                continue;
            }

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            if (item.Icon is { } icon) row.Children.Add(new LineIcon { Icon = icon, Size = 15, Margin = new Thickness(0, 0, 10, 0) });
            var text = new TextBlock { Text = item.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var button = new Button
            {
                Classes = { "trayitem" },
                Content = row,
                IsEnabled = item.Enabled,
                Margin = new Thickness(depth * 14, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };

            if (item.Children is { Count: > 0 } children)
            {
                var chevron = new LineIcon { Icon = "chevron-down", Size = 14, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.7 };
                Grid.SetColumn(chevron, 2);
                row.Children.Add(chevron);
                var sub = new StackPanel { Spacing = 1, IsVisible = false };
                foreach (var c in Build(children, depth + 1)) sub.Children.Add(c);
                button.Click += (_, _) =>
                {
                    sub.IsVisible = !sub.IsVisible;
                    chevron.Icon = sub.IsVisible ? "chevron-up" : "chevron-down";
                };
                yield return button;
                yield return sub;
                continue;
            }

            if (item.Click is { } click)
            {
                button.Click += (_, _) =>
                {
                    Close();
                    Dispatcher.UIThread.Post(click);
                };
            }

            yield return button;
        }
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                e.Handled = true;
                break;
            case Key.Down or Key.Up:
                var buttons = this.GetVisualDescendantsOfType<Button>().Where(b => b.IsEffectivelyEnabled && b.IsEffectivelyVisible).ToList();
                if (buttons.Count == 0) break;
                var i = buttons.IndexOf(FocusManager?.GetFocusedElement() as Button ?? buttons[0]);
                i = (i + (e.Key == Key.Down ? 1 : -1) + buttons.Count) % buttons.Count;
                buttons[i].Focus(NavigationMethod.Directional);
                e.Handled = true;
                break;
        }
    }

    private static Button? FirstButton(Visual root) =>
        root.GetVisualDescendantsOfType<Button>().FirstOrDefault(b => b.IsEffectivelyEnabled && b.IsEffectivelyVisible);
}

internal static class VisualExtensions
{
    public static IEnumerable<T> GetVisualDescendantsOfType<T>(this Visual root) where T : Visual =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<T>();
}
