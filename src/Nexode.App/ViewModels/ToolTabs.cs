using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Data.Sqlite;
using Nexode.App.Localization;
using Nexode.App.Services;
using Nexode.Core.Model;

namespace Nexode.App.ViewModels;

// ====================================================================== system administration

public sealed class AdminCard(AdminTool tool)
{
    public AdminTool Tool { get; } = tool;
    public string Icon => Tool.Icon;
    public string Title => Loc.T("Admin." + Tool.Id);
    public bool Admin => Tool.Admin;
    public bool Remote => Tool.Remote;
}

/// <summary>System administration page: consoles and tools as cards, optionally for another computer.</summary>
public sealed partial class SysAdminTabViewModel : TabViewModel
{
    public SysAdminTabViewModel(string? host = null)
    {
        Icon = "shield-check";
        _target = host ?? "";
        Refresh();
    }

    public override string Key => "sysadmin";
    public override TabViewModel Recreate() => new SysAdminTabViewModel(Target);

    public IReadOnlyList<AdminCard> Cards { get; private set; } = [];

    /// <summary>Target computer for remote-capable consoles; empty = this computer.</summary>
    [ObservableProperty]
    private string _target;

    public override void Refresh()
    {
        Title = Loc.T("Admin.Title");
        Cards = SysAdmin.Tools().Where(t => t.Available).Select(t => new AdminCard(t)).ToList();
        OnPropertyChanged(nameof(Cards));
    }

    /// <summary>Host of the entry selected in the tree (resolved), if any.</summary>
    public static string? SelectedHost(MainWindowViewModel? owner)
    {
        if (owner?.Window?.SelectedIds.FirstOrDefault() is not { } id || id == Guid.Empty || AppHost.Workspace.Tree.Get(id) is not { } e) return null;
        return AppHost.Workspace.Resolver.Resolve(e).Host;
    }
}

// ====================================================================== media gallery

public sealed partial class MediaItem(string path) : ObservableObject
{
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
    public bool IsVideo => Path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase);
    public DateTime Time { get; } = File.GetLastWriteTime(path);
    public string Info => $"{Time:g} · {Size(new FileInfo(Path).Length)}";

    [ObservableProperty]
    private Bitmap? _thumb;

    private static string Size(long bytes) => bytes switch
    {
        >= 1 << 30 => $"{bytes / (double)(1 << 30):0.0} GB",
        >= 1 << 20 => $"{bytes / (double)(1 << 20):0.0} MB",
        _ => $"{Math.Max(1, bytes / 1024)} KB"
    };
}

/// <summary>Screenshots and recordings made with Nexode: view, open, show in folder, delete.</summary>
public sealed partial class MediaTabViewModel : TabViewModel
{
    public MediaTabViewModel()
    {
        Icon = "images";
        Refresh();
    }

    public override string Key => "media";
    public override TabViewModel Recreate() => new MediaTabViewModel();

    public ObservableCollection<MediaItem> Items { get; } = [];

    [ObservableProperty]
    private MediaItem? _selected;

    /// <summary>0 = all, 1 = screenshots, 2 = videos.</summary>
    [ObservableProperty]
    private int _filter;

    public bool IsEmpty => Items.Count == 0;

    public event Action? Changed;

    partial void OnFilterChanged(int value) => Refresh();

    public override void Refresh()
    {
        Title = Loc.T("Media.Title");
        var files = new List<string>();
        if (Filter != 2 && Directory.Exists(Capture.ScreenshotFolder))
            files.AddRange(Directory.EnumerateFiles(Capture.ScreenshotFolder).Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)));
        if (Filter != 1 && Directory.Exists(Capture.RecordingFolder))
            files.AddRange(Directory.EnumerateFiles(Capture.RecordingFolder, "*.mp4"));
        var keep = Selected?.Path;
        Items.Clear();
        foreach (var f in files.Distinct().OrderByDescending(File.GetLastWriteTimeUtc).Take(500)) Items.Add(new MediaItem(f));
        Selected = Items.FirstOrDefault(i => i.Path == keep) ?? Items.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
        Changed?.Invoke();
        var items = Items.Where(i => !i.IsVideo).ToList();
        _ = Task.Run(() =>
        {
            foreach (var item in items)
            {
                try
                {
                    using var s = File.OpenRead(item.Path);
                    var bmp = Bitmap.DecodeToWidth(s, 320);
                    Dispatcher.UIThread.Post(() => item.Thumb = bmp);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
                {
                }
            }
        });
    }

    public static void OpenFile(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public static void Reveal(string path) => Nexode.Platform.Shell.Reveal(path);

    /// <summary>Windows: to the recycle bin; elsewhere deleted.</summary>
    public void Delete(MediaItem item)
    {
        if (OperatingSystem.IsWindows())
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(item.Path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        else File.Delete(item.Path);
        var index = Items.IndexOf(item);
        Items.Remove(item);
        Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        OnPropertyChanged(nameof(IsEmpty));
        Changed?.Invoke();
    }
}

// ====================================================================== SQLite / SQL

/// <summary>Result of one statement: columns and up to <see cref="DatabaseTabViewModel.MaxRows"/> rows, or a message.</summary>
public sealed record QueryResult(IReadOnlyList<string> Columns, IReadOnlyList<string[]> Rows, string Message, bool IsError);

/// <summary>Simple SQL tool: SQLite files (tables, queries) and .sql scripts.</summary>
public sealed partial class DatabaseTabViewModel : TabViewModel
{
    public const int MaxRows = 1000;
    private readonly Guid? _entryId;

    public DatabaseTabViewModel(Guid? entryId, string? databasePath, string? scriptPath = null)
    {
        _entryId = entryId;
        Icon = "database";
        DatabasePath = databasePath;
        ScriptPath = scriptPath;
        if (scriptPath is not null && File.Exists(scriptPath)) _sql = File.ReadAllText(scriptPath);
        else if (databasePath is not null) _sql = "SELECT name, type FROM sqlite_master ORDER BY type, name;";
        Refresh();
    }

    public override string Key => "db:" + (_entryId?.ToString() ?? DatabasePath ?? ScriptPath ?? "new");
    public override TabViewModel Recreate() => new DatabaseTabViewModel(_entryId, DatabasePath, ScriptPath);

    public string? DatabasePath { get; private set; }
    public string? ScriptPath { get; private set; }
    public bool HasDatabase => DatabasePath is not null;
    public IReadOnlyList<string> Tables { get; private set; } = [];

    [ObservableProperty]
    private string _sql = "";

    [ObservableProperty]
    private QueryResult? _result;

    [ObservableProperty]
    private bool _busy;

    public override void Refresh()
    {
        Title = _entryId is { } id && AppHost.Workspace.Tree.Get(id) is { } e ? e.Name
            : System.IO.Path.GetFileName(DatabasePath ?? ScriptPath) is { Length: > 0 } n ? n : Loc.T("Db.Title");
        LoadTables();
    }

    public void SetDatabase(string path)
    {
        DatabasePath = path;
        OnPropertyChanged(nameof(HasDatabase));
        Refresh();
    }

    public void LoadScript(string path)
    {
        ScriptPath = path;
        Sql = File.ReadAllText(path);
        Refresh();
    }

    public void SaveScript(string path)
    {
        File.WriteAllText(path, Sql);
        ScriptPath = path;
        Refresh();
    }

    private SqliteConnection Open(bool readOnly) => new(new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
        Pooling = false
    }.ToString());

    private void LoadTables()
    {
        if (DatabasePath is null || !File.Exists(DatabasePath))
        {
            Tables = [];
            OnPropertyChanged(nameof(Tables));
            return;
        }

        try
        {
            using var c = Open(readOnly: true);
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type IN ('table','view') AND name NOT LIKE 'sqlite_%' ORDER BY name";
            var list = new List<string>();
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(r.GetString(0));
            Tables = list;
        }
        catch (SqliteException ex)
        {
            Tables = [];
            Result = new QueryResult([], [], ex.Message, true);
        }

        OnPropertyChanged(nameof(Tables));
    }

    public Task ShowTableAsync(string table) => RunAsync($"SELECT * FROM \"{table.Replace("\"", "\"\"")}\" LIMIT {MaxRows};");

    /// <summary>Runs the script (or the given text); the last statement's rows are shown. Writes need a database opened read-write.</summary>
    public async Task RunAsync(string? text = null)
    {
        if (DatabasePath is null)
        {
            Result = new QueryResult([], [], Loc.T("Db.NoDatabase"), true);
            return;
        }

        var sql = text ?? Sql;
        Busy = true;
        try
        {
            Result = await Task.Run(() =>
            {
                using var c = Open(readOnly: false);
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = sql;
                var watch = Stopwatch.StartNew();
                using var r = cmd.ExecuteReader();
                QueryResult? last = null;
                do
                {
                    if (r.FieldCount == 0) continue;
                    var cols = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToList();
                    var rows = new List<string[]>();
                    var more = false;
                    while (r.Read())
                    {
                        if (rows.Count >= MaxRows)
                        {
                            more = true;
                            break;
                        }

                        rows.Add(Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "NULL" : r.GetValue(i) is byte[] b ? $"<{b.Length} bytes>" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.CurrentCulture) ?? "").ToArray());
                    }

                    last = new QueryResult(cols, rows, Loc.F(more ? "Db.RowsMore" : "Db.Rows", rows.Count, watch.ElapsedMilliseconds), false);
                } while (r.NextResult());

                return last ?? new QueryResult([], [], Loc.F("Db.Changed", r.RecordsAffected < 0 ? 0 : r.RecordsAffected, watch.ElapsedMilliseconds), false);
            });
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException or IOException)
        {
            Result = new QueryResult([], [], ex.Message, true);
        }
        finally
        {
            Busy = false;
            LoadTables();
        }
    }

    /// <summary>SQLite entry (engine "SQLite" or a database file name) → path; null for server databases.</summary>
    public static string? SqlitePath(Entry e)
    {
        var name = e.Setting(SettingKeys.DbName);
        var engine = e.Setting(SettingKeys.DbEngine) ?? "";
        if (string.IsNullOrWhiteSpace(name)) return null;
        var isFile = name.EndsWith(".db", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".sqlite", StringComparison.OrdinalIgnoreCase)
                     || name.EndsWith(".sqlite3", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".db3", StringComparison.OrdinalIgnoreCase);
        return engine.Equals("SQLite", StringComparison.OrdinalIgnoreCase) || (engine.Length == 0 && isFile) ? Environment.ExpandEnvironmentVariables(name.Trim()) : null;
    }
}
