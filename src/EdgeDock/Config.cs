using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeDock;

public enum PanelMode
{
    Topmost,
    AutoHide,
    Hotkey,
}

public enum DockLayout
{
    Single,
    Stack,
}

public enum DockSide
{
    Right,
    Left,
}

public enum BlurKind
{
    Auto,
    Live,
    Snapshot,
    Off,
}

public class PanelStyle
{
    public string Theme { get; set; } = "Тёмное стекло";
    public string Background { get; set; } = "#1E1F26";
    public string Accent { get; set; } = "#7C5CFF";
    public string Text { get; set; } = "#FFFFFF";
    public double Opacity { get; set; } = 62;
    public BlurKind Blur { get; set; } = BlurKind.Auto;
    public double Radius { get; set; } = 30;
    public double IconSize { get; set; } = 52;
    public double Spacing { get; set; } = 18;
    public double HoverScale { get; set; } = 1.25;
    public int MaxRows { get; set; } = 8;
    public double AnimSpeed { get; set; } = 1;
    public double EdgeGap { get; set; } = 8;
    public bool Labels { get; set; } = true;
    public bool Plate { get; set; } = false;
    public bool Gloss { get; set; } = false;
    public bool Glow { get; set; } = false;
    public bool Frost { get; set; } = false;

    public PanelStyle Clone() =>
        JsonSerializer.Deserialize<PanelStyle>(JsonSerializer.Serialize(this, Store.Json), Store.Json);

    public static readonly (string Name, Action<PanelStyle> Apply)[] Themes =
    {
        ("Тёмное стекло", s => Set(s, "#1E1F26", "#7C5CFF", "#FFFFFF", 62, 30, false, false)),
        ("Aero", s => Set(s, "#4F93D2", "#A6DCFF", "#FFFFFF", 36, 14, true, false)),
        ("Светлое стекло", s => Set(s, "#F4F6FA", "#2F7CF6", "#1B1D24", 66, 30, false, false)),
        ("Неон", s => Set(s, "#0C0716", "#FF2BD6", "#F6EAFF", 74, 22, false, true)),
        ("Матовое стекло", s =>
        {
            Set(s, "#5A6678", "#8FD3FF", "#FFFFFF", 40, 32, false, false);
            s.Frost = true;
            if (s.Blur == BlurKind.Off)
                s.Blur = BlurKind.Auto;
        }),
        ("Графит", s => Set(s, "#2B2D31", "#FFB020", "#F2F2F2", 97, 18, false, false)),
    };

    static void Set(PanelStyle s, string bg, string ac, string tx, double op, double r, bool gloss, bool glow)
    {
        s.Background = bg;
        s.Accent = ac;
        s.Text = tx;
        s.Opacity = op;
        s.Radius = r;
        s.Gloss = gloss;
        s.Glow = glow;
        s.Frost = false;
    }
}

public class ItemPref
{
    public string File { get; set; }
    public string Icon { get; set; } // имя файла в «Данные\Иконки»
    public string Hotkey { get; set; } = "";
}

public class PanelConfig
{
    public string Name { get; set; } = "Панель";
    public string Folder { get; set; } = "";
    public string Glyph { get; set; } = "apps";
    public bool Enabled { get; set; } = true;
    public bool IsGames { get; set; }
    public PanelMode Mode { get; set; } = PanelMode.AutoHide;
    public string Hotkey { get; set; } = "";
    public PanelStyle Style { get; set; } = new();
    public List<ItemPref> Items { get; set; } = new();

    [JsonIgnore]
    public string FolderPath => Path.IsPathRooted(Folder) ? Folder : Path.Combine(Store.Root, Folder);
}

public class AppConfig
{
    public const int MaxPanels = 5;
    public DockLayout Layout { get; set; } = DockLayout.Single;
    public DockSide Side { get; set; } = DockSide.Right;
    public string Display { get; set; } = ""; // пусто: основной экран Windows
    public double VerticalPos { get; set; } = 50;
    public int EdgeDelay { get; set; } = 120;
    public int EdgeZone { get; set; } = 2;
    public bool EdgeCross { get; set; } = true;
    public int HideDelay { get; set; } = 450;
    public bool HideAfterLaunch { get; set; } = true;
    public bool GameMode { get; set; } = true;
    public bool FocusInGame { get; set; } = true;
    public string HotkeyLast { get; set; } = "Ctrl+Alt+Space";
    public string HotkeySettings { get; set; } = "";
    public string HotkeyPause { get; set; } = "";
    public int ActivePanel { get; set; }
    public List<string> AlwaysGame { get; set; } = new();
    public List<string> NeverGame { get; set; } = new(DefaultNever);
    public List<PanelConfig> Panels { get; set; } = new();

    public static readonly string[] DefaultNever =
    {
        "chrome",
        "msedge",
        "firefox",
        "opera",
        "browser",
        "vivaldi",
        "brave",
        "comet",
        "vlc",
        "mpc-hc64",
        "mpc-be64",
        "potplayermini64",
        "powerpnt",
        "mstsc",
        "vmware",
        "vmconnect",
        "virtualboxvm",
        "obs64",
        "wallpaper32",
        "wallpaper64",
        "vrmonitor",
        "vrserver",
        "steam",
        "steamwebhelper",
        "epicgameslauncher",
        "galaxyclient",
        "battle.net",
        "riotclientservices",
        "riotclientux",
        "upc",
        "ubisoftconnect",
        "eadesktop",
        "ealauncher",
        "snippingtool",
        "screenclippinghost",
        "sharex",
        "lightshot",
    };

    /// <summary>Новая панель: свободная папка, значок и клавиша; дизайн и режим берутся у образца.</summary>
    public PanelConfig AddPanel(PanelConfig like, string name = null)
    {
        if (Panels.Count >= MaxPanels)
            return null;
        int n = Panels.Count + 1;
        while (Panels.Any(p => p.Name == $"Панель {n}"))
            n++;
        name ??= $"Панель {n}";
        var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        if (safe.Length == 0)
            safe = $"Панель {n}";
        string folder = Path.Combine("Ярлыки", safe);
        bool Busy(string f)
        {
            var full = Path.Combine(Store.Root, f);
            return Panels.Any(p => string.Equals(p.FolderPath, full, StringComparison.OrdinalIgnoreCase))
                || Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any();
        }
        for (int i = 2; Busy(folder); i++)
            folder = Path.Combine("Ярлыки", $"{safe} ({i})");
        var used = Panels
            .Select(p => p.Hotkey)
            .Concat(Panels.SelectMany(p => p.Items).Select(i => i.Hotkey))
            .Concat(new[] { HotkeyLast, HotkeySettings, HotkeyPause })
            .ToHashSet();
        var np = new PanelConfig
        {
            Name = name,
            Folder = folder,
            Mode = like.Mode,
            Style = like.Style.Clone(),
            Glyph = new[] { "star", "folder", "code", "music", "heart", "apps" }.First(g =>
                g == "apps" || Panels.All(p => p.Glyph != g)
            ),
            Hotkey = Enumerable.Range(1, 9).Select(i => $"Ctrl+Alt+{i}").FirstOrDefault(k => !used.Contains(k)) ?? "",
        };
        Directory.CreateDirectory(np.FolderPath);
        Panels.Add(np);
        return np;
    }

    public void Normalize()
    {
        Panels ??= new();
        (string n, string g, bool games)[] d =
        {
            ("Игры", "game", true),
            ("Программы", "apps", false),
            ("Работа", "work", false),
        };
        if (Panels.Count == 0)
            while (Panels.Count < 3)
            {
                int i = Panels.Count;
                Panels.Add(
                    new PanelConfig
                    {
                        Name = d[i].n,
                        Folder = Path.Combine("Ярлыки", d[i].n),
                        Glyph = d[i].g,
                        IsGames = d[i].games,
                        Hotkey = $"Ctrl+Alt+{i + 1}",
                    }
                );
            }
        if (Panels.Count > MaxPanels)
            Panels.RemoveRange(MaxPanels, Panels.Count - MaxPanels);
        foreach (var p in Panels)
        {
            p.Style ??= new();
            p.Items ??= new();
        }
        Display ??= "";
        AlwaysGame ??= new();
        NeverGame ??= new();
        if (!Panels.Any(p => p.Enabled))
            Panels[0].Enabled = true;
        ActivePanel = Math.Clamp(ActivePanel, 0, Panels.Count - 1);
        if (!Panels[ActivePanel].Enabled)
            ActivePanel = Panels.FindIndex(p => p.Enabled);
    }
}

public static class Store
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Root { get; private set; }
    public static string Data => Path.Combine(Root, "Данные");
    public static string IconsDir => Path.Combine(Data, "Иконки");
    public static string CacheDir => Path.Combine(Data, "Кэш");
    public static string BackupDir => Path.Combine(Data, "Резервные копии");
    public static string PresetsDir => Path.Combine(Root, "Пресеты");
    static string FilePath => Path.Combine(Data, "settings.json");
    public static AppConfig Cfg { get; private set; }
    public static bool Fallback { get; private set; }

    public static void Init()
    {
        Root = Path.GetDirectoryName(Environment.ProcessPath);
        try
        {
            Directory.CreateDirectory(Data);
            var t = Path.Combine(Data, ".w");
            File.WriteAllText(t, "");
            File.Delete(t);
        }
        catch
        {
            Fallback = true;
            Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EdgeDock");
        }
        foreach (var d in new[] { Data, IconsDir, CacheDir, PresetsDir })
            Directory.CreateDirectory(d);
        Cfg = Read(FilePath) ?? Read(FilePath + ".bak") ?? new AppConfig();
        Cfg.Normalize();
        EnsureFolders();
    }

    static AppConfig Read(string f)
    {
        try
        {
            return File.Exists(f) ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(f), Json) : null;
        }
        catch (Exception ex)
        {
            Log(ex);
            return null;
        }
    }

    public static void EnsureFolders()
    {
        foreach (var p in Cfg.Panels)
            try
            {
                Directory.CreateDirectory(p.FolderPath);
            }
            catch (Exception ex)
            {
                Log(ex);
            }
    }

    public static void Save()
    {
        try
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Cfg, Json));
            if (File.Exists(FilePath))
                File.Copy(FilePath, FilePath + ".bak", true);
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex)
        {
            Log(ex);
        }
    }

    public static void Log(Exception ex)
    {
        try
        {
            var f = Path.Combine(Data, "log.txt");
            if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024)
                File.Delete(f);
            File.AppendAllText(f, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }
}
