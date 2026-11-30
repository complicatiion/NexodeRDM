using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Nexode.App.Controls;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.App.ViewModels;

namespace Nexode.App.Views;

/// <summary>Shared pieces for the tool pages built in code.</summary>
public abstract class ToolView<T> : UserControl where T : TabViewModel
{
    protected T? Vm { get; private set; }

    protected ToolView()
    {
        DataContextChanged += (_, _) =>
        {
            if (Vm is INotifyPropertyChanged old) old.PropertyChanged -= OnVmChanged;
            Vm = DataContext as T;
            if (Vm is INotifyPropertyChanged now) now.PropertyChanged += OnVmChanged;
            Rebuild();
        };
        AttachedToVisualTree += (_, _) => Loc.LanguageChanged += Rebuild;
        DetachedFromVisualTree += (_, _) => Loc.LanguageChanged -= Rebuild;
    }

    protected virtual void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
    }

    protected abstract void Rebuild();

    protected MainWindow? Window => TopLevel.GetTopLevel(this) as MainWindow;

    protected static DynamicResourceExtension Res(string key) => new(key);

    protected static TextBlock H1(string text) => new() { Text = text, Classes = { "h1" } };

    protected static Button IconButton(string icon, string tip, Action click, bool danger = false)
    {
        var b = new Button { Classes = { "icon" }, Width = 32, Height = 32, Content = new LineIcon { Icon = icon, Size = 16 } };
        if (danger) b.Classes.Add("danger");
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    protected static Button TextButton(string icon, string text, Action click, bool primary = false)
    {
        var b = new Button { Content = new IconLabel { Icon = icon, Text = text } };
        if (primary) b.Classes.Add("primary");
        b.Click += (_, _) => click();
        return b;
    }

    protected void Toast(string text, bool error = false) => Window?.Vm?.ShowToast(text, error);
}

// ====================================================================== system administration

public sealed class SysAdminView : ToolView<SysAdminTabViewModel>
{
    protected override void Rebuild()
    {
        if (Vm is not { } vm)
        {
            Content = null;
            return;
        }

        var target = new TextBox { Text = vm.Target, PlaceholderText = Loc.T("Admin.ThisComputer"), Width = 260, Classes = { "mono" } };
        target.TextChanged += (_, _) => vm.Target = target.Text ?? "";
        var useSelected = TextButton("crosshair", Loc.T("Admin.UseSelected"), () =>
        {
            if (SysAdminTabViewModel.SelectedHost(Window?.Vm) is { } host) target.Text = host;
            else Toast(Loc.T("Admin.NoSelection"), true);
        });
        var local = TextButton("laptop-minimal", Loc.T("Admin.ThisComputer"), () => target.Text = "");
        var targetRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 18) };
        targetRow.Children.Add(new TextBlock { Text = Loc.T("Admin.Target"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        targetRow.Children.Add(target);
        targetRow.Children.Add(useSelected);
        targetRow.Children.Add(local);

        var cards = new WrapPanel { ItemSpacing = 10, LineSpacing = 10 };
        foreach (var card in vm.Cards)
        {
            var icon = new LineIcon { Icon = card.Icon, Size = 26, HorizontalAlignment = HorizontalAlignment.Center, [!LineIcon.ForegroundProperty] = Res("B.AccentText") };
            var title = new TextBlock { Text = card.Title, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center };
            var inner = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            inner.Children.Add(icon);
            inner.Children.Add(title);
            var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -4, -4, 0) };
            if (card.Admin) badges.Children.Add(new LineIcon { Icon = "shield-alert", Size = 12, Opacity = 0.7, [ToolTip.TipProperty] = Loc.T("Admin.Elevated") });
            if (card.Remote) badges.Children.Add(new LineIcon { Icon = "network", Size = 12, Opacity = 0.7, [ToolTip.TipProperty] = Loc.T("Admin.RemoteCapable") });
            var panel = new Panel();
            panel.Children.Add(inner);
            panel.Children.Add(badges);
            var border = new Border { Classes = { "card", "tilecard" }, Width = 148, Height = 104, Padding = new Thickness(10), Child = panel };
            var button = new Button { Classes = { "tilebtn" }, Content = border };
            var c = card;
            button.Click += (_, _) => _ = RunAsync(c, vm.Target);
            cards.Children.Add(button);
        }

        var stack = new StackPanel();
        stack.Children.Add(H1(Loc.T("Admin.Title")));
        stack.Children.Add(new TextBlock { Text = Loc.T("Admin.Subtitle"), Classes = { "muted" }, Margin = new Thickness(0, 4, 0, 16) });
        stack.Children.Add(targetRow);
        stack.Children.Add(cards);
        Content = new ScrollViewer { Content = new Border { Padding = new Thickness(36, 24, 36, 24), Child = stack } };
    }

    private async Task RunAsync(AdminCard card, string target)
    {
        if (Window is not { } w) return;
        var host = card.Remote ? target : null;
        try
        {
            switch (card.Tool.Id)
            {
                case "hosts":
                    await AdminDialogs.HostsAsync(w);
                    break;
                case "shutdown":
                    await AdminDialogs.ShutdownAsync(w, target);
                    break;
                case "putty":
                    await AdminDialogs.PuttyAsync(w);
                    break;
                default:
                    SysAdmin.Launch(card.Tool.Id, host, card.Admin);
                    break;
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or IOException or UnauthorizedAccessException)
        {
            Toast(ex.Message, true);
        }
    }
}

// ====================================================================== media gallery

public sealed class MediaView : ToolView<MediaTabViewModel>
{
    private Image? _preview;
    private Border? _videoHint;
    private TextBlock? _caption;
    private WrapPanel? _grid;

    protected override void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediaTabViewModel.Selected)) ShowSelected();
    }

    protected override void Rebuild()
    {
        if (Vm is not { } vm)
        {
            Content = null;
            return;
        }

        vm.Changed -= Fill;
        vm.Changed += Fill;

        var filter = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        string[] keys = ["Media.All", "Media.Screenshots", "Media.Videos"];
        for (var i = 0; i < keys.Length; i++)
        {
            var index = i;
            var t = new ToggleButton { Classes = { "seg" }, IsChecked = vm.Filter == i, Content = Loc.T(keys[i]) };
            t.Click += (_, _) =>
            {
                vm.Filter = index;
                foreach (var b in filter.Children.OfType<ToggleButton>()) b.IsChecked = filter.Children.IndexOf(b) == index;
            };
            filter.Children.Add(t);
        }

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 0, 0, 14) };
        head.Children.Add(H1(Loc.T("Media.Title")));
        Grid.SetColumn(filter, 1);
        head.Children.Add(filter);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(10, 0, 0, 0) };
        tools.Children.Add(IconButton("folder-open", Loc.T("Capture.OpenFolder"), () => MediaTabViewModel.OpenFile(Directory.CreateDirectory(Capture.ScreenshotFolder).FullName)));
        tools.Children.Add(IconButton("refresh-cw", Loc.T("Media.Refresh"), vm.Refresh));
        Grid.SetColumn(tools, 2);
        head.Children.Add(tools);

        _grid = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        _preview = new Image { Stretch = Stretch.Uniform };
        _videoHint = new Border
        {
            IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new LineIcon { Icon = "video", Size = 64, [!LineIcon.ForegroundProperty] = Res("B.TextSecondary") }
        };
        _caption = new TextBlock { Classes = { "muted", "small" }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        actions.Children.Add(IconButton("external-link", Loc.T("Media.Open"), () => { if (vm.Selected is { } s) MediaTabViewModel.OpenFile(s.Path); }));
        actions.Children.Add(IconButton("folder-open", Loc.T("Media.Reveal"), () => { if (vm.Selected is { } s) MediaTabViewModel.Reveal(s.Path); }));
        actions.Children.Add(IconButton("trash-2", Loc.T("Media.Delete"), () => _ = DeleteAsync(), danger: true));
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 8, 0, 0) };
        bar.Children.Add(_caption);
        Grid.SetColumn(actions, 1);
        bar.Children.Add(actions);
        var stage = new Panel();
        stage.Children.Add(_preview);
        stage.Children.Add(_videoHint);
        var previewCard = new Border { Classes = { "card" }, Padding = new Thickness(10), Child = new DockPanel { Children = { bar, stage } } };
        DockPanel.SetDock(bar, Dock.Bottom);
        stage.DoubleTapped += (_, _) => { if (vm.Selected is { } s) MediaTabViewModel.OpenFile(s.Path); };

        var empty = new TextBlock { Text = Loc.T("Media.Empty"), Classes = { "muted" }, Margin = new Thickness(4, 10), TextWrapping = TextWrapping.Wrap };
        empty.Bind(IsVisibleProperty, new Binding(nameof(MediaTabViewModel.IsEmpty)));
        var left = new StackPanel();
        left.Children.Add(empty);
        left.Children.Add(_grid);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("360,16,*") };
        body.Children.Add(new ScrollViewer { Content = left });
        Grid.SetColumn(previewCard, 2);
        body.Children.Add(previewCard);

        var root = new DockPanel { Margin = new Thickness(36, 24, 36, 24) };
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(body);
        Content = root;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete) _ = DeleteAsync();
        };
        Fill();
    }

    private void Fill()
    {
        if (Vm is not { } vm || _grid is null) return;
        _grid.Children.Clear();
        foreach (var item in vm.Items)
        {
            var thumb = new Image { Width = 168, Height = 96, Stretch = Stretch.UniformToFill, DataContext = item };
            thumb.Bind(Image.SourceProperty, new Binding(nameof(MediaItem.Thumb)));
            var face = new Panel { Width = 168, Height = 96, ClipToBounds = true };
            face.Children.Add(thumb);
            if (item.IsVideo) face.Children.Add(new LineIcon { Icon = "video", Size = 30, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, [!LineIcon.ForegroundProperty] = Res("B.AccentText") });
            var tile = new Border { Classes = { "card", "mediatile" }, Padding = new Thickness(4), CornerRadius = new CornerRadius(8), Child = face, Cursor = new Cursor(StandardCursorType.Hand) };
            ToolTip.SetTip(tile, item.Name);
            var it = item;
            tile.PointerPressed += (_, _) => vm.Selected = it;
            tile.DoubleTapped += (_, _) => MediaTabViewModel.OpenFile(it.Path);
            tile.Classes.Set("selected", vm.Selected == item);
            _grid.Children.Add(tile);
        }

        ShowSelected();
    }

    private void ShowSelected()
    {
        if (Vm is not { } vm || _preview is null) return;
        var s = vm.Selected;
        if (_grid is not null)
        {
            foreach (var t in _grid.Children.OfType<Border>()) t.Classes.Set("selected", (t.Child as Panel)?.Children.OfType<Image>().FirstOrDefault()?.DataContext == s);
        }

        _videoHint!.IsVisible = s?.IsVideo == true;
        _caption!.Text = s is null ? "" : $"{s.Name} · {s.Info}";
        _preview.Source = null;
        if (s is null || s.IsVideo) return;
        try
        {
            _preview.Source = new Avalonia.Media.Imaging.Bitmap(s.Path);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
        }
    }

    private async Task DeleteAsync()
    {
        if (Vm?.Selected is not { } s || Window is not { } w) return;
        if (!await Dialog.ConfirmAsync(w, Loc.T("Media.Delete"), Loc.F("Media.DeleteText", s.Name), Loc.T("Media.Delete"), danger: true, icon: "trash-2")) return;
        try
        {
            _preview!.Source = null;
            Vm.Delete(s);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            Toast(ex.Message, true);
        }
    }
}

// ====================================================================== SQLite / SQL

public sealed class DatabaseView : ToolView<DatabaseTabViewModel>
{
    private ContentControl? _results;
    private TextBlock? _status;
    private ListBox? _tables;

    protected override void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DatabaseTabViewModel.Result):
                ShowResult();
                break;
            case nameof(DatabaseTabViewModel.Tables):
                if (_tables is not null && Vm is not null) _tables.ItemsSource = Vm.Tables;
                break;
        }
    }

    protected override void Rebuild()
    {
        if (Vm is not { } vm)
        {
            Content = null;
            return;
        }

        var editor = new TextBox
        {
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, Classes = { "mono" }, FontSize = 13, MinHeight = 140,
            VerticalContentAlignment = VerticalAlignment.Top, [!TextBox.TextProperty] = new Binding(nameof(DatabaseTabViewModel.Sql)) { Mode = BindingMode.TwoWay }
        };
        ScrollViewer.SetVerticalScrollBarVisibility(editor, ScrollBarVisibility.Auto);
        editor.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.F5 && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Key == Key.F5))
            {
                e.Handled = true;
                _ = vm.RunAsync(string.IsNullOrEmpty(editor.SelectedText) ? null : editor.SelectedText);
            }
        };

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        tools.Children.Add(TextButton("database", Loc.T("Db.OpenDb"), () => _ = PickDatabaseAsync()));
        tools.Children.Add(TextButton("folder-open", Loc.T("Db.OpenSql"), () => _ = PickScriptAsync()));
        tools.Children.Add(TextButton("save", Loc.T("Db.SaveSql"), () => _ = SaveScriptAsync()));
        tools.Children.Add(TextButton("play", Loc.T("Db.Run"), () => _ = vm.RunAsync(string.IsNullOrEmpty(editor.SelectedText) ? null : editor.SelectedText), primary: true));

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 6) };
        var titles = new StackPanel();
        titles.Children.Add(H1(vm.Title));
        titles.Children.Add(new TextBlock { Text = vm.DatabasePath ?? Loc.T("Db.NoDatabase"), Classes = { "muted", "small", "mono" }, TextTrimming = TextTrimming.CharacterEllipsis });
        head.Children.Add(titles);
        Grid.SetColumn(tools, 1);
        head.Children.Add(tools);

        _tables = new ListBox { ItemsSource = vm.Tables, Classes = { "plain" } };
        _tables.SelectionChanged += (_, _) =>
        {
            if (_tables.SelectedItem is string t) _ = vm.ShowTableAsync(t);
        };
        var tablesCard = new Border { Classes = { "card" }, Padding = new Thickness(6), Child = new DockPanel { Children = { new TextBlock { Text = Loc.T("Db.Tables"), Classes = { "cardtitle" }, Margin = new Thickness(6, 4, 6, 6), [DockPanel.DockProperty] = Dock.Top }, _tables } } };

        _status = new TextBlock { Classes = { "small", "muted" }, Margin = new Thickness(2, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        _results = new ContentControl();
        var resultCard = new Border { Classes = { "card" }, Padding = new Thickness(0), ClipToBounds = true, Child = _results };
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        right.Children.Add(editor);
        Grid.SetRow(_status, 1);
        right.Children.Add(_status);
        Grid.SetRow(resultCard, 2);
        resultCard.Margin = new Thickness(0, 8, 0, 0);
        right.Children.Add(resultCard);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("220,14,*") };
        body.Children.Add(tablesCard);
        Grid.SetColumn(right, 2);
        body.Children.Add(right);

        var root = new DockPanel { Margin = new Thickness(36, 24, 36, 24) };
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        root.Children.Add(body);
        Content = root;
        ShowResult();
    }

    private void ShowResult()
    {
        if (Vm is not { } vm || _results is null || _status is null) return;
        var r = vm.Result;
        _status.Text = r?.Message ?? Loc.T("Db.Hint");
        _status.Classes.Set("danger", r?.IsError == true);
        if (r is null || r.Columns.Count == 0)
        {
            _results.Content = null;
            return;
        }

        var grid = new Grid { Margin = new Thickness(6) };
        for (var c = 0; c < r.Columns.Count; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        for (var row = 0; row <= r.Rows.Count; row++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        for (var c = 0; c < r.Columns.Count; c++)
        {
            var h = new TextBlock { Text = r.Columns[c], FontWeight = FontWeight.SemiBold, Margin = new Thickness(8, 4, 16, 6) };
            Grid.SetColumn(h, c);
            grid.Children.Add(h);
        }

        for (var row = 0; row < r.Rows.Count; row++)
        {
            for (var c = 0; c < r.Columns.Count && c < r.Rows[row].Length; c++)
            {
                var v = r.Rows[row][c];
                var cell = new SelectableTextBlock { Text = v.Length > 200 ? v[..200] + "…" : v, Classes = { "mono", "small" }, Margin = new Thickness(8, 2, 16, 2), MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis };
                if (v == "NULL") cell.Opacity = 0.5;
                Grid.SetRow(cell, row + 1);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        _results.Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = grid };
    }

    private async Task PickDatabaseAsync()
    {
        if (Window is not { } w || Vm is not { } vm) return;
        var files = await w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("Db.OpenDb"),
            FileTypeFilter = [new FilePickerFileType("SQLite") { Patterns = ["*.db", "*.sqlite", "*.sqlite3", "*.db3"] }, FilePickerFileTypes.All]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path)
        {
            vm.SetDatabase(path);
            Rebuild();
        }
    }

    private async Task PickScriptAsync()
    {
        if (Window is not { } w || Vm is not { } vm) return;
        var files = await w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T("Db.OpenSql"),
            FileTypeFilter = [new FilePickerFileType("SQL") { Patterns = ["*.sql"] }, FilePickerFileTypes.All]
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try
        {
            vm.LoadScript(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast(ex.Message, true);
        }
    }

    private async Task SaveScriptAsync()
    {
        if (Window is not { } w || Vm is not { } vm) return;
        var file = await w.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T("Db.SaveSql"),
            SuggestedFileName = Path.GetFileName(vm.ScriptPath) ?? "query.sql",
            DefaultExtension = "sql",
            FileTypeChoices = [new FilePickerFileType("SQL") { Patterns = ["*.sql"] }]
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            vm.SaveScript(path);
            Toast(Loc.F("Db.Saved", Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast(ex.Message, true);
        }
    }
}
