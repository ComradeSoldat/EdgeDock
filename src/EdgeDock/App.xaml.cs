using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace EdgeDock;

public partial class App : Application
{
    static Mutex mutex;
    static EventWaitHandle wake;
    static WF.NotifyIcon tray;
    static SettingsWindow settings;
    static DispatcherTimer saver;
    public static Manager Mgr { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        mutex = new Mutex(true, @"Local\EdgeDock.Single", out bool first);
        wake = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\EdgeDock.Wake");
        if (!first)
        {
            wake.Set();
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, a) =>
        {
            Store.Log(a.Exception);
            a.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) =>
        {
            if (a.ExceptionObject is Exception x)
                Store.Log(x);
        };
        try
        {
            Store.Init();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Не удалось создать файлы программы:\n" + ex.Message, "EdgeDock");
            Shutdown();
            return;
        }
        saver = new() { Interval = TimeSpan.FromMilliseconds(500) };
        saver.Tick += (_, _) =>
        {
            saver.Stop();
            Store.Save();
        };
        bool fresh = !File.Exists(Path.Combine(Store.Data, "settings.json"));
        // после запуска цикла сообщений, иначе первое окно не отрисуется
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Begin(fresh)));
        SessionEnding += (_, _) => Store.Save();
    }

    void Begin(bool fresh)
    {
        Mgr = new Manager();
        Tray();
        Autostart.Refresh();
        new Thread(() =>
        {
            while (wake.WaitOne())
                Dispatcher.BeginInvoke(() => OpenSettings(-1));
        })
        {
            IsBackground = true,
        }.Start();
        if (fresh)
        {
            Store.Save();
            OpenSettings(0);
        }
        if (Store.Fallback)
            Notify("Папка программы защищена от записи", "Настройки и ярлыки хранятся в " + Store.Root);
    }

    static void Tray()
    {
        tray = new WF.NotifyIcon { Visible = true, Text = "EdgeDock" };
        using (var s = GetResourceStream(new Uri("app.ico", UriKind.Relative)).Stream)
            tray.Icon = new System.Drawing.Icon(s, WF.SystemInformation.SmallIconSize);
        var m = new WF.ContextMenuStrip();
        m.Items.Add("Настройки", null, (_, _) => OpenSettings(-1));
        var pause = new WF.ToolStripMenuItem("Скрыть панели", null, (_, _) => Mgr.TogglePause());
        m.Items.Add(pause);
        var game = new WF.ToolStripMenuItem("Игровой режим", null, (_, _) =>
        {
            Store.Cfg.GameMode = !Store.Cfg.GameMode;
            SaveSoon();
            Mgr.Rest();
        });
        m.Items.Add(game);
        m.Items.Add("Папка программы", null, (_, _) => OpenFolder(Store.Root));
        m.Items.Add(new WF.ToolStripSeparator());
        m.Items.Add("Выход", null, (_, _) => Quit());
        m.Opening += (_, _) =>
        {
            pause.Checked = Mgr.Paused;
            game.Checked = Store.Cfg.GameMode;
        };
        tray.ContextMenuStrip = m;
        tray.MouseClick += (_, a) =>
        {
            if (a.Button == WF.MouseButtons.Left)
                OpenSettings(-1);
        };
    }

    public static void Quit()
    {
        Store.Save();
        tray.Visible = false;
        tray.Dispose();
        Mgr.SuspendKeys();
        Current.Shutdown();
    }

    public static void SaveSoon()
    {
        saver.Stop();
        saver.Start();
    }

    public static void Notify(string t, string s) =>
        tray?.ShowBalloonTip(5000, t, string.IsNullOrEmpty(s) ? " " : s, WF.ToolTipIcon.Warning);

    public static void OpenFolder(string f)
    {
        try
        {
            Process.Start(new ProcessStartInfo(f) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            Notify("Не удалось открыть папку", ex.Message);
        }
    }

    public static void Reveal(string f)
    {
        try
        {
            Process.Start("explorer.exe", $"/select,\"{f}\"")?.Dispose();
        }
        catch (Exception ex)
        {
            Notify("Не удалось открыть папку", ex.Message);
        }
    }

    public static void OpenSettings(int panel)
    {
        if (settings == null)
        {
            settings = new SettingsWindow();
            settings.Closed += (_, _) => settings = null;
            settings.Show();
        }
        if (settings.WindowState == WindowState.Minimized)
            settings.WindowState = WindowState.Normal;
        if (panel >= 0)
            settings.PickPanel(panel);
        settings.Activate();
    }
}

public static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool On
    {
        get
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
                return k?.GetValue("EdgeDock") != null;
            }
            catch
            {
                return false;
            }
        }
        set
        {
            try
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
                if (value)
                    k.SetValue("EdgeDock", $"\"{Environment.ProcessPath}\"");
                else
                    k.DeleteValue("EdgeDock", false);
            }
            catch (Exception ex)
            {
                App.Notify("Не удалось изменить автозапуск", ex.Message);
            }
        }
    }

    public static void Refresh()
    {
        if (On)
            On = true;
    } // программу могли перенести в другую папку
}
