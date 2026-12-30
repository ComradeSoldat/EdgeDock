using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace EdgeDock;

/// <summary>Режимы показа, край экрана, горячие клавиши и запуск.</summary>
public class Manager
{
    readonly Dictionary<PanelConfig, ItemSource> sources = new();
    public readonly List<PanelWindow> Windows = new();
    public double[] Heights = new double[AppConfig.MaxPanels];
    readonly DispatcherTimer timer = new(DispatcherPriority.Input),
        gameTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly HotkeyHost keys = new();
    readonly GameDetector game;
    DateTime? edgeAt;
    bool building,
        clickWas;
    public bool Paused { get; private set; }
    public PanelConfig Preview;
    public event Action StateChanged,
        DisplaysChanged;
    static AppConfig Cfg => Store.Cfg;
    public bool Stacked => Cfg.Layout == DockLayout.Stack;
    public bool Tabbed => !Stacked && Cfg.Panels.Count(p => p.Enabled) > 1;
    public bool InGame => Cfg.GameMode && game.Active;
    bool Blocked => InGame || Paused;
    public IReadOnlyList<string> HotkeyErrors => keys.Errors;
    public string GameName => game.Name;
    public string GameProcess => game.Process;

    /// <summary>Когда и из-за чего панель последний раз не открылась у края.</summary>
    public (DateTime At, string Name, string Process)? LastBlock { get; private set; }

    /// <summary>Заносит программу в исключения и сразу возвращает панель.</summary>
    public void NotGame(string process)
    {
        Cfg.AlwaysGame.RemoveAll(x => GameDetector.Same(x, process));
        if (!Cfg.NeverGame.Any(x => GameDetector.Same(x, process)))
            Cfg.NeverGame.Add(process);
        LastBlock = null;
        game.Forget();
        App.SaveSoon();
        Rest();
        StateChanged?.Invoke();
    }

    public Manager()
    {
        game = new GameDetector(this);
        foreach (var p in Cfg.Panels)
            sources[p] = new ItemSource(p);
        timer.Tick += (_, _) => Tick();
        gameTimer.Tick += (_, _) =>
        {
            if (Displays.Changed())
            {
                Rebuild();
                DisplaysChanged?.Invoke();
            }
            GameTick();
        };
        gameTimer.Start();
        timer.Interval = TimeSpan.FromMilliseconds(40);
        timer.Start();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) =>
            timer.Dispatcher.BeginInvoke(() =>
            {
                Rebuild();
                DisplaysChanged?.Invoke();
            });
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == Microsoft.Win32.UserPreferenceCategory.Desktop)
                timer.Dispatcher.BeginInvoke(Restyle);
        };
        Rebuild();
    }

    public ItemSource Source(PanelConfig p) => sources[p];

    /// <summary>Полная перезагрузка после применения пресета.</summary>
    public void Reload()
    {
        foreach (var w in Windows)
            w.Destroy();
        Windows.Clear();
        foreach (var s in sources.Values)
            s.Dispose();
        sources.Clear();
        Preview = null;
        foreach (var p in Cfg.Panels)
            sources[p] = new ItemSource(p);
        Rebuild();
    }

    /// <summary>Перенос панелей на другой экран или край.</summary>
    public void MoveTo(string display, DockSide side)
    {
        Cfg.Display = display ?? "";
        Cfg.Side = side;
        Rebuild();
        App.SaveSoon();
        DisplaysChanged?.Invoke();
        if (Blocked)
            return;
        foreach (var w in Windows)
            if (!w.Shown)
            {
                w.Open(ShowReason.Edge);
                w.LeftAt = DateTime.Now.AddSeconds(1.5);
            } // показать новое место
        Rest();
    }

    public PanelConfig AddPanel(PanelConfig like)
    {
        var p = Cfg.AddPanel(like);
        if (p == null)
            return null;
        sources[p] = new ItemSource(p);
        Rebuild();
        App.SaveSoon();
        return p;
    }

    /// <summary>Убирает панель; ярлыки остаются в её папке.</summary>
    public void RemovePanel(PanelConfig p)
    {
        if (Cfg.Panels.Count < 2)
            return;
        var active = Cfg.Panels[Cfg.ActivePanel];
        Cfg.Panels.Remove(p);
        Cfg.ActivePanel = Math.Max(0, Cfg.Panels.IndexOf(active));
        Cfg.Normalize();
        Preview = null;
        Rebuild();
        if (sources.Remove(p, out var s))
            s.Dispose();
        try
        {
            if (Directory.Exists(p.FolderPath) && !Directory.EnumerateFileSystemEntries(p.FolderPath).Any())
                Directory.Delete(p.FolderPath);
        }
        catch (Exception ex)
        {
            Store.Log(ex);
        }
        App.SaveSoon();
    }

    public void Rebuild()
    {
        Displays.Accept();
        building = true;
        foreach (var w in Windows)
            w.Destroy();
        Windows.Clear();
        if (Stacked)
        {
            var l = Cfg.Panels.Where(p => p.Enabled).ToList();
            for (int i = 0; i < l.Count; i++)
                Windows.Add(new PanelWindow(this, l[i], i, l.Count));
        }
        else
            Windows.Add(new PanelWindow(this, Cfg.Panels[Cfg.ActivePanel], 0, 1));
        building = false;
        Realign();
        BindKeys();
        Rest();
        StateChanged?.Invoke();
    }

    public void Restyle()
    {
        foreach (var w in Windows.ToList())
            w.Restyle();
        Rest();
    }

    /// <summary>Делит высоту экрана между панелями столбика: по одной строке по кругу, пока хватает места.</summary>
    public Dictionary<PanelConfig, int> StackRows(double avail, int count, double extra)
    {
        var l = Cfg.Panels.Where(p => p.Enabled).ToList();
        var rows = l.ToDictionary(p => p, _ => 1);
        double H(PanelConfig p) => extra + Carousel.HeightFor(rows[p], Carousel.StepOf(p.Style));
        double Total() => l.Sum(H) + 10 * (count - 1);
        for (bool grew = true; grew; )
        {
            grew = false;
            foreach (var p in l)
            {
                if (rows[p] >= Math.Min(Source(p).Items.Count, p.Style.MaxRows))
                    continue;
                rows[p]++;
                if (Total() > avail)
                    rows[p]--;
                else
                    grew = true;
            }
        }
        return rows;
    }

    public void Realign()
    {
        if (building || Windows.Count == 0)
            return;
        double h = Windows[0].Height,
            sum = Heights.Take(Windows.Count).Sum() + 10 * (Windows.Count - 1),
            y = 12 + Math.Max(0, h - 24 - sum) * Cfg.VerticalPos / 100;
        for (int i = 0; i < Windows.Count; i++)
        {
            Windows[i].SetTop(y);
            y += Heights[i] + 10;
        }
    }

    // ---- состояние покоя: панели «поверх окон» ----
    PanelConfig RestFor(PanelWindow w)
    {
        if (Blocked)
            return null;
        if (Stacked)
            return w.Panel.Mode == PanelMode.Topmost ? w.Panel : null;
        var a = Cfg.Panels[Cfg.ActivePanel];
        return a.Mode == PanelMode.Topmost
            ? a
            : Cfg.Panels.FirstOrDefault(p => p.Enabled && p.Mode == PanelMode.Topmost);
    }

    public void Rest()
    {
        foreach (var w in Windows)
        {
            if (Preview is { Enabled: true } pv && (!Stacked || w.Panel == pv))
            {
                w.SetPanel(pv);
                w.Open(ShowReason.Preview);
                continue;
            }
            var r = RestFor(w);
            if (w.Reason == ShowReason.Preview && w.Shown)
            {
                if (r == null)
                    w.Close(false);
                else
                    w.Reason = ShowReason.Resting;
            }
            if (r != null && !w.Shown)
            {
                w.SetPanel(r);
                w.Open(ShowReason.Resting);
            }
            else if (r == null && w.Shown && w.Reason == ShowReason.Resting)
                w.Close(false);
            else if (Blocked && w.Shown && w.Reason == ShowReason.Edge)
                w.Close(false);
        }
        bool fast =
            Windows.Any(w => w.Shown && w.Reason is ShowReason.Edge or ShowReason.Hotkey)
            || !Blocked && Cfg.Panels.Any(p => p.Enabled && p.Mode == PanelMode.AutoHide);
        timer.Interval = TimeSpan.FromMilliseconds(fast ? 40 : 250);
    }

    void Finish(PanelWindow w, bool focus)
    {
        var r = RestFor(w);
        if (r == null)
        {
            w.Close(focus);
            return;
        }
        if (focus)
            w.Release();
        w.SetPanel(r);
        w.Reason = ShowReason.Resting;
        w.LeftAt = null;
    }

    public void Dismiss(PanelWindow w)
    {
        Finish(w, true);
        Rest();
    }

    public void SwitchTo(PanelWindow w, PanelConfig p)
    {
        if (Stacked || w.Panel == p)
            return;
        Cfg.ActivePanel = Cfg.Panels.IndexOf(p);
        w.SetPanel(p);
        if (w.Reason is ShowReason.Resting or ShowReason.Edge)
        {
            w.Reason = p.Mode == PanelMode.Topmost && !Blocked ? ShowReason.Resting : ShowReason.Edge;
            w.Entered = true;
        }
        App.SaveSoon();
        Rest();
    }

    Native.POINT? lastPos;

    void Tick()
    {
        Native.GetCursorPos(out var c);
        var r = Displays.Current(out _).rcMonitor;
        bool left = Cfg.Side == DockSide.Left;
        var now = DateTime.Now;
        bool lmb = Native.GetAsyncKeyState(1) < 0,
            rmb = Native.GetAsyncKeyState(2) < 0;
        int zone = Math.Max(1, Cfg.EdgeZone);
        if (Displays.HasNeighbour(r, left))
            zone = Math.Max(zone, 8); // курсор не упирается в край, если рядом другой монитор
        bool edge = (left ? c.X >= r.L && c.X < r.L + zone : c.X >= r.R - zone && c.X < r.R) && c.Y >= r.T && c.Y < r.B;
        if (edge && !lmb && !rmb && !Paused)
        {
            edgeAt ??= now;
            if ((now - edgeAt.Value).TotalMilliseconds >= Cfg.EdgeDelay)
            {
                if (InGame)
                    LastBlock = (now, game.Name, game.Process);
                else
                    OpenEdge();
            }
        }
        else
            edgeAt = null;
        // Край общий с соседним экраном: курсор не останавливается, а пролетает дальше. Такой переход тоже считается прижатием
        if (
            Cfg.EdgeCross
            && lastPos is { } was
            && !lmb
            && !rmb
            && !Blocked
            && was.X >= r.L
            && was.X < r.R
            && was.Y >= r.T
            && was.Y < r.B
            && (left ? c.X < r.L : c.X >= r.R)
            && c.Y >= r.T
            && c.Y < r.B
        )
        {
            OpenEdge();
            foreach (var w in Windows)
                if (w.Shown && w.Reason == ShowReason.Edge && !w.Entered)
                    w.LeftAt = now.AddSeconds(0.8); // время вернуться к панели
        }
        lastPos = c;
        bool click = (lmb || rmb) && !clickWas;
        clickWas = lmb || rmb;
        bool changed = false;
        bool insideAny = Windows.Any(w => w.Shown && w.Hit(c, 14));
        foreach (var w in Windows)
        {
            w.CheckDrag();
            if (!w.Shown || w.Reason is ShowReason.Resting or ShowReason.Preview)
                continue;
            if (w.Busy)
            {
                w.LeftAt = null;
                continue;
            }
            if (insideAny || edge)
            {
                w.Entered = true;
                w.LeftAt = null;
                continue;
            }
            if (click)
            {
                Finish(w, false);
                changed = true;
                continue;
            }
            if (!w.Entered && w.Reason == ShowReason.Hotkey)
                continue;
            w.LeftAt ??= now;
            if ((now - w.LeftAt.Value).TotalMilliseconds >= Cfg.HideDelay)
            {
                Finish(w, true);
                changed = true;
            }
        }
        if (changed)
            Rest();
    }

    void OpenEdge()
    {
        bool any = false;
        foreach (var w in Windows)
        {
            if (w.Shown)
                continue;
            var p = w.Panel;
            if (!Stacked)
            {
                p = Cfg.Panels[Cfg.ActivePanel];
                if (p.Mode != PanelMode.AutoHide)
                    p = Cfg.Panels.FirstOrDefault(x => x.Enabled && x.Mode == PanelMode.AutoHide);
            }
            if (p == null || p.Mode != PanelMode.AutoHide)
                continue;
            w.SetPanel(p);
            w.Open(ShowReason.Edge);
            any = true;
        }
        if (any)
            Rest();
    }

    public void ToggleByKey(PanelConfig p)
    {
        if (!p.Enabled)
            return;
        var w = Stacked ? Windows.FirstOrDefault(x => x.Panel == p) : Windows[0];
        if (w == null)
            return;
        if (w.Shown && w.Panel == p)
        {
            if (w.Reason is ShowReason.Resting or ShowReason.Preview)
            {
                if (w.IsActive)
                    w.Release();
                else
                    w.Grab();
            }
            else
                Dismiss(w);
            return;
        }
        Cfg.ActivePanel = Cfg.Panels.IndexOf(p);
        w.SetPanel(p);
        w.Open(ShowReason.Hotkey);
        if (!InGame || Cfg.FocusInGame)
            w.Grab();
        Rest();
        App.SaveSoon();
    }

    public void BindKeys()
    {
        keys.Clear();
        var c = Cfg;
        foreach (var p in c.Panels.Where(p => p.Enabled))
            keys.Add(p.Hotkey, $"панель «{p.Name}»", () => ToggleByKey(p));
        keys.Add(c.HotkeyLast, "последняя панель", () => ToggleByKey(c.Panels[c.ActivePanel]));
        keys.Add(c.HotkeySettings, "настройки", () => App.OpenSettings(-1));
        keys.Add(c.HotkeyPause, "скрыть панели", TogglePause);
        foreach (var p in c.Panels.Where(p => p.Enabled))
        foreach (var i in p.Items.Where(i => !string.IsNullOrEmpty(i.Hotkey)))
        {
            var pref = i;
            keys.Add(i.Hotkey, $"ярлык «{System.IO.Path.GetFileNameWithoutExtension(i.File)}»", () =>
            {
                var it = Source(p).Items.FirstOrDefault(x => x.Pref == pref);
                if (it != null)
                    Start(p, it, false);
            });
        }
        StateChanged?.Invoke();
    }

    public void SuspendKeys() => keys.Clear();

    public void TogglePause()
    {
        Paused = !Paused;
        Rest();
        StateChanged?.Invoke();
    }

    public void Launch(PanelWindow w, DockItem i, bool admin)
    {
        if (!Start(w.Panel, i, admin))
            return;
        w.PrevFocus = IntPtr.Zero;
        if (Cfg.HideAfterLaunch && w.Reason is ShowReason.Edge or ShowReason.Hotkey)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                if (w.Shown)
                {
                    Finish(w, false);
                    Rest();
                }
            };
            t.Start();
        }
    }

    bool Start(PanelConfig p, DockItem i, bool admin)
    {
        try
        {
            Process
                .Start(
                    new ProcessStartInfo(i.Path)
                    {
                        UseShellExecute = true,
                        WorkingDirectory = p.FolderPath,
                        Verb = admin ? "runas" : "",
                    }
                )
                ?.Dispose();
            if (p.IsGames)
            {
                game.Expect();
                GameTick();
            }
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return false;
        }
        catch (Exception ex)
        {
            Store.Log(ex);
            App.Notify($"Не удалось запустить «{i.Name}»", ex.Message);
            return false;
        }
    }

    void GameTick()
    {
        bool was = InGame;
        game.Update();
        if (was == InGame)
            return;
        Rest();
        StateChanged?.Invoke();
    }

    public IEnumerable<string> GameTargets() =>
        Cfg
            .Panels.Where(p => p.IsGames)
            .SelectMany(p => Source(p).Items)
            .Select(i => i.Target)
            .Where(t => t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
}

public class GameDetector
{
    readonly Manager m;
    IntPtr hwnd;
    DateTime expectUntil;
    public bool Active { get; private set; }
    public string Name { get; private set; } = "";
    public string Process { get; private set; } = "";

    /// <summary>Программы, уже замеченные как накладки поверх экрана.</summary>
    readonly HashSet<string> overlays = new(StringComparer.OrdinalIgnoreCase);
    static readonly int me = Environment.ProcessId;
    static readonly HashSet<string> shell = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer",
        "shellexperiencehost",
        "searchhost",
        "searchapp",
        "startmenuexperiencehost",
        "lockapp",
        "logonui",
        "textinputhost",
        "dwm",
        "taskmgr",
        "edgedock",
    };

    /// <summary>Не игры, хотя лежат в папках игр: питомцы, обои, накладки. Список «Всегда считать игрой» важнее.</summary>
    static readonly string[] notGames =
    {
        "bongocat",
        "wallpaper32",
        "wallpaper64",
        "wallpaperservice32",
        "nvidia overlay",
        "gameoverlayui",
        "gameoverlayui64",
    };
    static readonly string[] gameDirs =
    {
        @"\steamapps\common\",
        @"\Epic Games\",
        @"\GOG Galaxy\Games\",
        @"\XboxGames\",
        @"\Riot Games\",
    };

    public GameDetector(Manager m) => this.m = m;

    /// <summary>Игра запущена с панели: скрываемся сразу, не дожидаясь окна.</summary>
    public void Expect() => expectUntil = DateTime.Now.AddSeconds(30);

    /// <summary>Забыть текущую игру: пользователь отметил, что это не игра.</summary>
    public void Forget()
    {
        hwnd = IntPtr.Zero;
        expectUntil = default;
        Active = false;
    }

    /// <summary>Прозрачное для мыши или служебное окно поверх экрана: питомцы, счётчики, накладки видеокарты.</summary>
    static bool Overlay(IntPtr h)
    {
        int ex = Native.GetWindowLong(h, -20);
        return (ex & 0x80000) != 0 && (ex & 0x20) != 0 // LAYERED + TRANSPARENT
            || (ex & 0x80) != 0 // TOOLWINDOW
            || (ex & 0x8000000) != 0; // NOACTIVATE
    }

    bool Alive() =>
        hwnd != IntPtr.Zero && Native.IsWindow(hwnd) && Native.IsWindowVisible(hwnd) && !Native.IsIconic(hwnd);

    static bool ShellSurface(IntPtr h) =>
        Native.ClassOf(h)
            is "Progman"
                or "WorkerW"
                or "Shell_TrayWnd"
                or "Shell_SecondaryTrayWnd"
                or "Windows.UI.Core.CoreWindow"
                or "XamlExplorerHostIslandWindow"
                or "MultitaskingViewFrame"
                or "ForegroundStaging";

    public static bool Same(string entry, string process) =>
        string.Equals(
            entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? entry[..^4] : entry,
            process,
            StringComparison.OrdinalIgnoreCase
        );

    public void Update()
    {
        if (!Store.Cfg.GameMode)
        {
            Active = false;
            hwnd = IntPtr.Zero;
            return;
        }
        var f = Native.GetForegroundWindow();
        if (f == IntPtr.Zero)
            return;
        Native.GetWindowThreadProcessId(f, out int pid);
        // Накладка могла ненадолго стать обычным окном, пока на неё навели курсор: перепроверяем и запоминаем
        if (hwnd != IntPtr.Zero && Native.IsWindow(hwnd) && !IsGame(hwnd, out _))
            Forget();
        if (pid != me)
        {
            if (IsGame(f, out var n))
            {
                hwnd = f;
                Name = Process = n;
                Active = true;
                expectUntil = default;
                return;
            }
            // Панель задач, «Пуск», Alt+Tab и рабочий стол состояние не меняют: игра под ними продолжается
            if (Active && Alive() && ShellSurface(f))
                return;
            // Игра остаётся на своём мониторе, а пользователь работает на другом
            bool still = Alive() && Native.MonitorFromWindow(f, 2) != Native.MonitorFromWindow(hwnd, 2);
            if (still)
            {
                Active = true;
                return;
            }
            hwnd = IntPtr.Zero; // на экране игры уже другое окно: из игры вышли, и блокировка не должна вернуться сама
            Active = false;
        }
        else if (Active && hwnd != IntPtr.Zero && !Native.IsWindow(hwnd))
        {
            hwnd = IntPtr.Zero;
            Active = false;
        }
        if (DateTime.Now < expectUntil)
        {
            Active = true;
            Name = "игра запускается";
            Process = "";
        }
        else if (hwnd == IntPtr.Zero)
            Active = false;
    }

    bool IsGame(IntPtr h, out string name)
    {
        var path = Native.ProcessPath(h);
        name = Path.GetFileNameWithoutExtension(path);
        var n = name;
        bool In(IEnumerable<string> l) => l.Any(x => Same(x, n));
        if (n.Length > 0)
        {
            if (In(Store.Cfg.AlwaysGame))
                return true;
            if (shell.Contains(n) || In(Store.Cfg.NeverGame) || In(notGames))
                return false;
        }
        if (path.Length > 0 && overlays.Contains(path))
            return false;
        if (Overlay(h))
        {
            if (path.Length > 0 && (Native.GetWindowLong(h, -20) & 0x20) != 0)
                overlays.Add(path);
            return false;
        }
        if (path.Length > 0)
        {
            if (
                gameDirs.Any(d => path.Contains(d, StringComparison.OrdinalIgnoreCase))
                && !n.Contains("launcher", StringComparison.OrdinalIgnoreCase)
            )
                return true;
            if (m.GameTargets().Any(t => t.Equals(path, StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return FullScreen(h);
    }

    static bool FullScreen(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || !Native.GetWindowRect(h, out var r))
            return false;
        if (
            Native.ClassOf(h)
            is "Progman"
                or "WorkerW"
                or "Windows.UI.Core.CoreWindow"
                or "XamlExplorerHostIslandWindow"
                or "ForegroundStaging"
        )
            return false;
        var m = Native.InfoOf(Native.MonitorFromWindow(h, 2)).rcMonitor;
        if (r.L > m.L || r.T > m.T || r.R < m.R || r.B < m.B)
            return false;
        return !Native.IsZoomed(h); // развёрнутое окно, в том числе без рамки (Telegram, Discord, Steam), не игра
    }
}

public class HotkeyHost
{
    readonly HwndSource src = new(
        new HwndSourceParameters("EdgeDockKeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 }
    );
    readonly Dictionary<int, Action> map = new();
    int next = 1;
    public List<string> Errors { get; } = new();

    public HotkeyHost() =>
        src.AddHook(
            (IntPtr h, int m, IntPtr w, IntPtr l, ref bool hd) =>
            {
                if (m == 0x312 && map.TryGetValue((int)w, out var a))
                {
                    hd = true;
                    a();
                }
                return IntPtr.Zero;
            }
        );

    public void Clear()
    {
        foreach (var i in map.Keys)
            Native.UnregisterHotKey(src.Handle, i);
        map.Clear();
        Errors.Clear();
    }

    public void Add(string text, string what, Action a)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        if (!Parse(text, out var mod, out var vk) || !Native.RegisterHotKey(src.Handle, next, mod | 0x4000, vk))
        {
            Errors.Add($"{text} — {what}");
            return;
        }
        map[next++] = a;
    }

    static bool Parse(string t, out uint mod, out uint vk)
    {
        mod = 0;
        vk = 0;
        foreach (var p in t.Split('+'))
            switch (p)
            {
                case "Ctrl":
                    mod |= 2;
                    break;
                case "Alt":
                    mod |= 1;
                    break;
                case "Shift":
                    mod |= 4;
                    break;
                case "Win":
                    mod |= 8;
                    break;
                default:
                    if (!Enum.TryParse<Key>(p.Length == 1 && char.IsDigit(p[0]) ? "D" + p : p, out var k))
                        return false;
                    vk = (uint)KeyInterop.VirtualKeyFromKey(k);
                    break;
            }
        return vk != 0;
    }

    public static string Format(Key k, ModifierKeys m)
    {
        var s = "";
        if (m.HasFlag(ModifierKeys.Control))
            s += "Ctrl+";
        if (m.HasFlag(ModifierKeys.Alt))
            s += "Alt+";
        if (m.HasFlag(ModifierKeys.Shift))
            s += "Shift+";
        if (m.HasFlag(ModifierKeys.Windows))
            s += "Win+";
        var n = k.ToString();
        if (n.Length == 2 && n[0] == 'D' && char.IsDigit(n[1]))
            n = n[1..];
        return s + n;
    }
}
