using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace EdgeDock;

public static class Glyphs
{
    public static readonly (string Id, string Name, string Data)[] All =
    {
        (
            "game",
            "Геймпад",
            "M21.58,16.09l-1.09-7.66C20.21,6.46,18.52,5,16.53,5H7.47C5.48,5,3.79,6.46,3.51,8.43l-1.09,7.66C2.2,17.63,3.39,19,4.94,19h0c0.68,0,1.32-0.27,1.8-0.75L9,16h6l2.25,2.25c0.48,0.48,1.13,0.75,1.8,0.75h0C20.61,19,21.8,17.63,21.58,16.09z M11,11H9v2H8v-2H6v-1h2V8h1v2h2V11z M15,10c-0.55,0-1-0.45-1-1c0-0.55,0.45-1,1-1s1,0.45,1,1C16,9.55,15.55,10,15,10z M17,13c-0.55,0-1-0.45-1-1c0-0.55,0.45-1,1-1s1,0.45,1,1C18,12.55,17.55,13,17,13z"
        ),
        (
            "apps",
            "Сетка",
            "M4 8h4V4H4v4zm6 12h4v-4h-4v4zm-6 0h4v-4H4v4zm0-6h4v-4H4v4zm6 0h4v-4h-4v4zm6-10v4h4V4h-4zm-6 4h4V4h-4v4zm6 6h4v-4h-4v4zm0 6h4v-4h-4v4z"
        ),
        (
            "work",
            "Портфель",
            "M20 6h-4V4c0-1.11-.89-2-2-2h-4c-1.11 0-2 .89-2 2v2H4c-1.11 0-1.99.89-1.99 2L2 19c0 1.11.89 2 2 2h16c1.11 0 2-.89 2-2V8c0-1.11-.89-2-2-2zm-6 0h-4V4h4v2z"
        ),
        ("star", "Звезда", "M12 17.27L18.18 21l-1.64-7.03L22 9.24l-7.19-.61L12 2 9.19 8.63 2 9.24l5.46 4.73L5.82 21z"),
        (
            "folder",
            "Папка",
            "M10 4H4c-1.1 0-1.99.9-1.99 2L2 18c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V8c0-1.1-.9-2-2-2h-8l-2-2z"
        ),
        ("code", "Код", "M9.4 16.6L4.8 12l4.6-4.6L8 6l-6 6 6 6 1.4-1.4zm5.2 0l4.6-4.6-4.6-4.6L16 6l6 6-6 6-1.4-1.4z"),
        ("music", "Музыка", "M12 3v10.55c-.59-.34-1.27-.55-2-.55-2.21 0-4 1.79-4 4s1.79 4 4 4 4-1.79 4-4V7h4V3h-6z"),
        (
            "heart",
            "Сердце",
            "M12 21.35l-1.45-1.32C5.4 15.36 2 12.28 2 8.5 2 5.42 4.42 3 7.5 3c1.74 0 3.41.81 4.5 2.09C13.09 3.81 14.76 3 16.5 3 19.58 3 22 5.42 22 8.5c0 3.78-3.4 6.86-8.55 11.54L12 21.35z"
        ),
    };

    public static Geometry Get(string id) =>
        Geometry.Parse((All.FirstOrDefault(g => g.Id == id) is { Data: not null } g ? g : All[1]).Data);
}

public enum ShowReason
{
    Resting,
    Edge,
    Hotkey,
    Preview,
}

/// <summary>Окно панели. Занимает всю высоту рабочей области; прозрачные места пропускают мышь.</summary>
public class PanelWindow : Window
{
    readonly Manager m;
    readonly Canvas root = new();
    readonly Grid shell = new();
    readonly TranslateTransform slideT = new();
    readonly Border back = new(),
        tint = new(),
        grain = new(),
        gloss = new(),
        stroke = new();
    readonly StackPanel tabs = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly Rectangle line = new() { Height = 1 };
    readonly TextBlock hint = new();
    readonly Carousel car = new();
    readonly LabelWindow label = new();
    readonly TranslateTransform carT = new();
    ImageBrush snap;
    IntPtr hwnd;
    double scale = 1;
    Native.MONITORINFO mon;
    double slide = 1,
        slideTo = 1,
        top,
        topTo,
        height = 100,
        heightTo = 100,
        enter = 1;
    bool ticking;
    TimeSpan last;
    bool live;
    readonly int slotIndex,
        slotCount;
    string typed = "";
    DateTime typedAt;
    public int ClosingGuard;

    public PanelConfig Panel { get; private set; }
    public ShowReason Reason;
    public bool Shown => slideTo == 0;
    public bool Entered;
    public DateTime? LeftAt;
    public IntPtr PrevFocus;
    public bool MenuOpen { get; private set; }
    public bool Busy => MenuOpen || car.Dragging || fileDrag;
    bool fileDrag;
    DateTime fileDragAt;

    public PanelWindow(Manager mgr, PanelConfig p, int slot, int count)
    {
        m = mgr;
        Panel = p;
        slotIndex = slot;
        slotCount = count;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Title = "EdgeDock";
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI");
        WindowStartupLocation = WindowStartupLocation.Manual;
        AllowDrop = true;
        Content = root;
        root.RenderTransform = slideT;
        root.Children.Add(shell);
        foreach (var b in new[] { back, tint, grain, gloss, stroke })
            shell.Children.Add(b);
        var body = new DockPanel { LastChildFill = true };
        var head = new StackPanel();
        head.Children.Add(tabs);
        head.Children.Add(line);
        DockPanel.SetDock(head, Dock.Top);
        body.Children.Add(head);
        car.RenderTransform = carT;
        car.VerticalAlignment = VerticalAlignment.Top;
        car.HorizontalAlignment = HorizontalAlignment.Left;
        var mid = new Grid();
        mid.Children.Add(hint);
        mid.Children.Add(car);
        body.Children.Add(mid);
        shell.Children.Add(body);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.TextAlignment = TextAlignment.Center;
        hint.FontSize = 11.5;
        hint.Margin = new(8);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Text = "Перетащите сюда ярлыки";
        hint.IsHitTestVisible = false;

        car.NeedTick += Wake;
        car.Launch += Launch;
        car.Menu += ShowMenu;
        car.Hover += (it, y) =>
        {
            if (it == null || slideTo != 0)
            {
                label.Off();
                return;
            }
            var c = car.TranslatePoint(new Point(0, y), this);
            label.On(
                typed.Length > 0 ? $"{it.Name}  ·  «{typed}»" : it.Name,
                Panel.Style,
                LabelX,
                Top + c.Y,
                OnLeft,
                monH,
                mon
            );
        };
        PreviewMouseWheel += (_, e) =>
        {
            if (tabs.IsMouseOver || Keyboard.Modifiers == ModifierKeys.Control)
                SwitchBy(-Math.Sign(e.Delta));
            else
                car.Wheel(e.Delta);
            e.Handled = true;
        };
        shell.MouseRightButtonUp += (_, e) =>
        {
            ShowMenu(null);
            e.Handled = true;
        };
        PreviewKeyDown += Keys;
        TextInput += Type;
        DragEnter += FileOver;
        DragOver += FileOver;
        DragLeave += (_, _) => fileDrag = false;
        Drop += (_, e) =>
        {
            fileDrag = false;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] f)
                m.Source(Panel).Add(f);
            e.Handled = true;
        };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
            HwndSource
                .FromHwnd(hwnd)
                .AddHook(
                    (IntPtr h, int msg, IntPtr w, IntPtr l, ref bool hd) =>
                    {
                        if (msg == 0x21 && !IsActive)
                        {
                            hd = true;
                            return 3;
                        }
                        return IntPtr.Zero;
                    }
                );
            Place();
        };
        m.Source(p).Changed += OnSource;
        new WindowInteropHelper(this).EnsureHandle();
        Restyle();
    }

    void FileOver(object s, DragEventArgs e)
    {
        fileDrag = true;
        fileDragAt = DateTime.Now;
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? (e.AllowedEffects & DragDropEffects.Copy) != 0
                ? DragDropEffects.Copy
                : DragDropEffects.Link
            : DragDropEffects.None;
        e.Handled = true;
    }

    double PanelWidth =>
        Math.Max(Panel.Style.IconSize * Math.Max(1.15, Panel.Style.HoverScale) + 26, m.Tabbed ? 92 : 76);

    static bool OnLeft => Store.Cfg.Side == DockSide.Left;
    double ShellX => OnLeft ? Panel.Style.EdgeGap : 0; // отступ всегда со стороны края экрана
    double LabelX => OnLeft ? Left + ShellX + PanelWidth + 8 : Left + Width - PanelWidth - Panel.Style.EdgeGap - 8;
    IntPtr monH;
    bool placing;

    protected override void OnDpiChanged(DpiScale o, DpiScale n)
    {
        base.OnDpiChanged(o, n);
        if (!placing)
            Dispatcher.BeginInvoke(() =>
            {
                if (!closed)
                    Restyle();
            });
    }

    public void Place()
    {
        if (placing)
            return;
        placing = true;
        try
        {
            PlaceCore();
        }
        finally
        {
            placing = false;
        }
    }

    void PlaceCore()
    {
        mon = Displays.Current(out monH);
        Native.ToMonitor(hwnd, monH, mon);
        scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (scale <= 0)
            scale = 1;
        Width = PanelWidth + Panel.Style.EdgeGap;
        Height = mon.rcWork.H / scale;
        Left = OnLeft ? mon.rcWork.L / scale : mon.rcWork.R / scale - Width;
        Top = mon.rcWork.T / scale;
    }

    /// <summary>Полностью перечитывает стиль, размеры и список.</summary>
    public void Restyle() => Restyle(false);

    void OnSource()
    {
        if (m.Stacked)
            m.Restyle();
        else
            Restyle();
    } // в столбике высота общая

    void Restyle(bool switched)
    {
        var st = Panel.Style;
        var items = m.Source(Panel).Items;
        Place();
        double w = PanelWidth,
            avail = Height - 24;
        shell.Width = w;
        Canvas.SetLeft(shell, ShellX);
        tabs.Children.Clear();
        bool tabbed = m.Tabbed;
        if (tabbed)
            foreach (var g in TabRows(w))
            {
                var row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new(0, tabs.Children.Count > 0 ? 4 : 0, 0, 0),
                };
                foreach (var p in g)
                    row.Children.Add(Tab(p));
                tabs.Children.Add(row);
            }
        tabs.Margin = tabbed ? new(0, 12, 0, 8) : new(0, 4, 0, 0);
        line.Visibility = tabbed ? Visibility.Visible : Visibility.Collapsed;
        line.Fill = Ui.B(st.Text, 0.14);
        line.Margin = new(14, 0, 14, 0);
        double headH = tabbed ? 12 + 30 * tabs.Children.Count - 4 + 8 + 1 : 4,
            foot = 6;
        car.St = st;
        car.Width = w;
        double step = car.Step;
        int fit = Math.Max(1, (int)((avail - headH - foot - 16) / step)),
            rows = m.Stacked
                ? m.StackRows(avail, slotCount, headH + foot).GetValueOrDefault(Panel, 1)
                : Math.Clamp(items.Count, 1, Math.Min(fit, Math.Max(1, st.MaxRows)));
        car.Height = Carousel.HeightFor(rows, step);
        car.SetSource(m.Source(Panel), st, rows, switched);
        hint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        hint.Foreground = Ui.B(st.Text, 0.75);
        heightTo = headH + foot + car.Height;
        m.Heights[slotIndex] = heightTo;
        m.Realign();

        bool dark = Ui.Lum(st.Background) < 0.6;
        double op = st.Opacity / 100;
        var r = new CornerRadius(Math.Min(st.Radius, w / 2));
        foreach (var b in new[] { back, tint, grain, gloss, stroke })
            b.CornerRadius = r;
        var c1 = Ui.C(st.Background, op);
        var c2 = Ui.C(st.Background, Math.Min(1, op * 1.12));
        c1 = Color.FromArgb(
            c1.A,
            Mix(c1.R, 255, dark ? .10 : .25),
            Mix(c1.G, 255, dark ? .10 : .25),
            Mix(c1.B, 255, dark ? .10 : .25)
        );
        tint.Background = new LinearGradientBrush(c1, c2, 90);
        gloss.Background = !st.Gloss
            ? null
            : new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Color.FromArgb(120, 255, 255, 255), 0),
                    new(Color.FromArgb(46, 255, 255, 255), .42),
                    new(Color.FromArgb(8, 255, 255, 255), .45),
                    new(Color.FromArgb(30, 255, 255, 255), 1),
                },
                new Point(0, 0),
                new Point(1, .12)
            );
        grain.Background = st.Frost ? Grain(scale) : null;
        if (st.Frost && !st.Gloss)
            gloss.Background = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Color.FromArgb(44, 255, 255, 255), 0),
                    new(Color.FromArgb(12, 255, 255, 255), .3),
                    new(Color.FromArgb(0, 255, 255, 255), .6),
                    new(Color.FromArgb(22, 255, 255, 255), 1),
                },
                new Point(0, 0),
                new Point(.35, 1)
            );
        stroke.BorderThickness = new(st.Glow ? 1.6 : 1.1);
        stroke.BorderBrush = st.Glow
            ? new LinearGradientBrush(Ui.C(st.Accent, 1), Ui.C(st.Accent, .45), 90)
            : new LinearGradientBrush(
                Color.FromArgb(
                    (byte)(
                        st.Gloss ? 210
                        : st.Frost ? 170
                        : 96
                    ),
                    255,
                    255,
                    255
                ),
                Color.FromArgb(
                    (byte)(
                        st.Gloss ? 120
                        : st.Frost ? 70
                        : 34
                    ),
                    255,
                    255,
                    255
                ),
                90
            );

        live = st.Blur == BlurKind.Live || st.Blur == BlurKind.Auto && Panel.Mode == PanelMode.Topmost;
        Native.SetAccent(hwnd, live && Shown);
        if (!live)
            Native.SetWindowRgn(hwnd, IntPtr.Zero, true);
        if (live || st.Blur == BlurKind.Off)
        {
            snap = null;
            raw = null;
            back.Background = null;
        }
        else if (raw != null && snapFrost != st.Frost)
            BuildSnap();
        if (switched)
            enter = 0;
        Wake();
    }

    // Значки панелей в одну или две строки, чтобы капсула не становилась шире
    static IEnumerable<PanelConfig[]> TabRows(double w)
    {
        var l = Store.Cfg.Panels.Where(p => p.Enabled).ToList();
        int per = Math.Max(1, (int)((w - 6) / 28));
        if (l.Count > per)
            per = Math.Min(per, (l.Count + 1) / 2);
        return l.Chunk(per);
    }

    // Мелкое зерно матового стекла: один раз рисуется и повторяется плиткой, пиксель в пиксель
    static BitmapSource grainBmp;

    public static Brush Grain(double scale)
    {
        const int n = 128;
        if (grainBmp == null)
        {
            var rnd = new Random(7);
            var px = new byte[n * n * 4];
            for (int i = 0; i < px.Length; i += 4)
            {
                double v = rnd.NextDouble() + rnd.NextDouble() - 1;
                px[i] = px[i + 1] = px[i + 2] = (byte)(v > 0 ? 255 : 0);
                px[i + 3] = (byte)(Math.Abs(v) * 46);
            }
            grainBmp = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4);
            grainBmp.Freeze();
        }
        var b = new ImageBrush(grainBmp)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, n / scale, n / scale),
            Stretch = Stretch.Fill,
        };
        RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.NearestNeighbor);
        b.Freeze();
        return b;
    }

    static byte Mix(byte a, int b, double k) => (byte)(a + (b - a) * k);

    public void SetTop(double t)
    {
        topTo = t;
        if (!IsVisible)
        {
            top = t;
            height = heightTo;
        }
        Wake();
    }

    Border Tab(PanelConfig p)
    {
        bool on = p == Panel;
        var st = Panel.Style;
        var b = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new(9),
            Margin = new(1, 0, 1, 0),
            Cursor = Cursors.Hand,
            Background = on ? Ui.B(st.Accent, .9) : Brushes.Transparent,
            Child = new Path
            {
                Data = Glyphs.Get(p.Glyph),
                Fill = on ? (Ui.Lum(st.Accent) > .65 ? Brushes.Black : Brushes.White) : Ui.B(st.Text, .7),
                Stretch = Stretch.Uniform,
                Width = 15,
                Height = 15,
            },
        };
        b.MouseEnter += (_, _) =>
        {
            if (!on)
                b.Background = Ui.B(st.Text, .14);
            var c = b.TranslatePoint(new Point(0, 13), this);
            label.On(p.Name, st, LabelX, Top + c.Y, OnLeft, monH, mon);
            Wake();
        };
        b.MouseLeave += (_, _) =>
        {
            if (!on)
                b.Background = Brushes.Transparent;
            label.Off();
            Wake();
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            m.SwitchTo(this, p);
            e.Handled = true;
        };
        b.AllowDrop = true;
        b.DragEnter += (_, _) =>
        {
            if (!on)
                m.SwitchTo(this, p);
        };
        return b;
    }

    void SwitchBy(int d)
    {
        if (!m.Tabbed || d == 0)
            return;
        var l = Store.Cfg.Panels.Where(p => p.Enabled).ToList();
        m.SwitchTo(this, l[Ui.Mod(l.IndexOf(Panel) + d, l.Count)]);
    }

    public void SetPanel(PanelConfig p)
    {
        if (p == Panel)
            return;
        m.Source(Panel).Changed -= OnSource;
        Panel = p;
        m.Source(p).Changed += OnSource;
        label.Off();
        Restyle(true);
    }

    // ---------- показ / скрытие ----------
    public void Open(ShowReason why)
    {
        Reason = why;
        LeftAt = null;
        Entered = false;
        if (Shown)
            return;
        Place();
        if (!IsVisible)
        {
            slide = 1;
            top = topTo;
            height = heightTo;
            if (!live && Panel.Style.Blur != BlurKind.Off)
                TakeSnapshot();
            slideTo = 0;
            Apply();
            Show(); // цель задаётся до Show: кадр может сработать внутри него
        }
        if (live)
            Native.SetAccent(hwnd, true);
        slideTo = 0;
        Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13);
        Wake();
    }

    public void Close(bool restoreFocus)
    {
        if (!Shown)
            return;
        slideTo = 1;
        label.Off();
        typed = "";
        car.Selected = long.MinValue;
        fileDrag = false;
        if (restoreFocus && IsActive && PrevFocus != IntPtr.Zero)
            Native.SetForegroundWindow(PrevFocus);
        PrevFocus = IntPtr.Zero;
        Wake();
    }

    public void Grab()
    {
        var f = Native.GetForegroundWindow();
        if (f != hwnd)
            PrevFocus = f;
        Focusable = true;
        Native.ForceForeground(hwnd);
        Activate();
        Focus();
        int tries = 0;
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) }; // Windows иногда отдаёт фокус не с первого раза
        t.Tick += (_, _) =>
        {
            if (!Shown || Native.GetForegroundWindow() == hwnd || ++tries > 4)
            {
                t.Stop();
                return;
            }
            Native.ForceForeground(hwnd);
            Activate();
            Focus();
        };
        t.Start();
    }

    public void Release()
    {
        if (IsActive && PrevFocus != IntPtr.Zero)
            Native.SetForegroundWindow(PrevFocus);
        car.Selected = long.MinValue;
        Wake();
    }

    byte[] raw;
    int rawW,
        rawH;
    bool snapFrost;

    void TakeSnapshot()
    {
        try
        {
            int w = (int)Math.Round(Width * scale),
                h = mon.rcWork.H,
                x = OnLeft ? mon.rcWork.L : mon.rcWork.R - w,
                y = mon.rcWork.T;
            var hb = Native.Capture(x, y, w, h);
            BitmapSource b;
            try
            {
                b = Imaging.CreateBitmapSourceFromHBitmap(
                    hb,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions()
                );
            }
            finally
            {
                Native.DeleteObject(hb);
            }
            var sm = new FormatConvertedBitmap(
                new TransformedBitmap(b, new ScaleTransform(1 / 6.0, 1 / 6.0)),
                PixelFormats.Bgr32,
                null,
                0
            );
            rawW = sm.PixelWidth;
            rawH = sm.PixelHeight;
            raw = new byte[rawW * 4 * rawH];
            sm.CopyPixels(raw, rawW * 4, 0);
            BuildSnap();
        }
        catch (Exception ex)
        {
            Store.Log(ex);
            raw = null;
            back.Background = null;
        }
    }

    void BuildSnap()
    {
        int sw = rawW,
            sh = rawH,
            st = sw * 4;
        var px = (byte[])raw.Clone();
        snapFrost = Panel.Style.Frost;
        int r = snapFrost ? 8 : 4;
        double lift = Ui.Lum(Panel.Style.Text) > .5 ? 24 : 120;
        for (int i = 0; i < 3; i++)
        {
            Blur(px, sw, sh, 4, st, r);
            Blur(px, sh, sw, st, 4, r);
        }
        if (snapFrost) // чуть насыщеннее и с меньшим контрастом, чтобы подписи читались на любом фоне
            for (int i = 0; i < px.Length; i += 4)
            {
                double l = .114 * px[i] + .587 * px[i + 1] + .299 * px[i + 2];
                for (int c = 0; c < 3; c++)
                    px[i + c] = (byte)Math.Clamp((l + (px[i + c] - l) * 1.45) * .46 + lift, 0, 255);
            }
        var o = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, px, st);
        o.Freeze();
        snap = new ImageBrush(o) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute };
        RenderOptions.SetBitmapScalingMode(snap, BitmapScalingMode.HighQuality);
        back.Background = snap;
    }

    // box-blur по одной оси: n — длина строки, dp — шаг пикселя, dl — шаг линии
    static void Blur(byte[] p, int n, int lines, int dp, int dl, int r)
    {
        var tmp = new byte[n];
        for (int l = 0; l < lines; l++)
        for (int c = 0; c < 3; c++)
        {
            int o = l * dl + c,
                sum = 0;
            for (int i = -r; i <= r; i++)
                sum += p[o + Math.Clamp(i, 0, n - 1) * dp];
            for (int i = 0; i < n; i++)
            {
                tmp[i] = (byte)(sum / (2 * r + 1));
                sum += p[o + Math.Min(i + r + 1, n - 1) * dp] - p[o + Math.Max(i - r, 0) * dp];
            }
            for (int i = 0; i < n; i++)
                p[o + i * dp] = tmp[i];
        }
    }

    // ---------- анимация ----------
    void Wake()
    {
        if (ticking)
            return;
        ticking = true;
        last = TimeSpan.Zero;
        CompositionTarget.Rendering += Frame;
    }

    void Frame(object s, EventArgs e)
    {
        var t = ((RenderingEventArgs)e).RenderingTime;
        if (t == last)
            return;
        double dt = last == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (t - last).TotalSeconds);
        last = t;
        double sp = Panel.Style.AnimSpeed;
        double K(double v) => sp <= 0 ? 1 : 1 - Math.Exp(-v * sp * dt);
        bool more = Ui.Go(ref slide, slideTo, K(13), slideTo == 1 ? 0.02 : 0.002);
        more |= Ui.Go(ref top, topTo, K(14), 0.3);
        more |= Ui.Go(ref height, heightTo, K(14), 0.3);
        more |= Ui.Go(ref enter, 1, K(11), 0.005);
        Apply();
        more |= car.Tick(dt, K(15));
        more |= label.Tick(K(16));
        if (slide == 1 && slideTo == 1 && IsVisible)
        {
            Hide();
            snap = null;
            raw = null;
            back.Background = null;
            if (live)
                Native.SetAccent(hwnd, false);
        }
        if (!more)
        {
            ticking = false;
            CompositionTarget.Rendering -= Frame;
        }
    }

    void Apply()
    {
        slideT.X = (OnLeft ? -slide : slide) * (Width + 4);
        shell.Opacity = 1 - 0.35 * slide;
        Canvas.SetTop(shell, top);
        shell.Height = Math.Max(20, height);
        carT.Y = (1 - enter) * 26;
        car.Opacity = enter;
        if (snap != null)
            snap.Viewport = new Rect(-slideT.X - ShellX, -top, Math.Max(1, Width), Math.Max(1, Height));
        if (live && hwnd != IntPtr.Zero)
        {
            int P(double v) => (int)Math.Round(v * scale);
            int d = P(Math.Min(Panel.Style.Radius, PanelWidth / 2) * 2);
            Native.SetWindowRgn(
                hwnd,
                Native.CreateRoundRectRgn(
                    P(slideT.X + ShellX),
                    P(top),
                    P(slideT.X + ShellX + PanelWidth) + 1,
                    P(top + shell.Height) + 1,
                    d,
                    d
                ),
                true
            );
        }
    }

    public bool Hit(Native.POINT p, double pad)
    {
        double x = p.X / scale,
            y = p.Y / scale;
        return x >= Left - (OnLeft ? 1 : pad)
            && x <= Left + Width + (OnLeft ? pad : 1)
            && y >= Top + top - pad
            && y <= Top + top + height + pad;
    }

    public void CheckDrag()
    {
        if (fileDrag && (DateTime.Now - fileDragAt).TotalSeconds > 1.5)
            fileDrag = false;
    }

    // ---------- действия ----------
    void Launch(DockItem i) => m.Launch(this, i, false);

    void Keys(object s, KeyEventArgs e)
    {
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Down:
                typed = "";
                car.Select(1);
                break;
            case Key.Up:
                typed = "";
                car.Select(-1);
                break;
            case Key.Left:
                SwitchBy(-1);
                break;
            case Key.Right:
            case Key.Tab:
                SwitchBy(1);
                break;
            case Key.Enter:
                car.FireSelected();
                break;
            case Key.Escape:
                if (typed.Length > 0)
                {
                    typed = "";
                    Wake();
                }
                else
                    m.Dismiss(this);
                break;
            case Key.Back:
                if (typed.Length > 0)
                {
                    typed = typed[..^1];
                    Find();
                }
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    void Type(object s, TextCompositionEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
            return;
        if ((DateTime.Now - typedAt).TotalSeconds > 2)
            typed = "";
        typedAt = DateTime.Now;
        typed = (typed + e.Text).TrimStart();
        Find();
    }

    void Find()
    {
        if (typed.Length == 0)
            return;
        var l = car.Items;
        int i = l.FindIndex(x => x.Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase));
        if (i < 0)
            i = l.FindIndex(x => x.Name.Contains(typed, StringComparison.CurrentCultureIgnoreCase));
        if (i >= 0)
            car.SelectIndex(i);
    }

    void ShowMenu(DockItem it)
    {
        var src = m.Source(Panel);
        var menu = new ContextMenu { Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        void Add(string t, Action a)
        {
            var i = new MenuItem { Header = t };
            i.Click += (_, _) => Dispatcher.BeginInvoke(a);
            menu.Items.Add(i);
        }
        if (it != null)
        {
            Add("Запустить", () => m.Launch(this, it, false));
            Add("Запустить от имени администратора", () => m.Launch(this, it, true));
            Add("Показать файл", () => App.Reveal(File.Exists(it.Target) ? it.Target : it.Path));
            menu.Items.Add(new Separator());
            Add("Переименовать…", () =>
            {
                var n = Dialogs.Ask("Название ярлыка", it.Name);
                if (n != null)
                    src.Rename(it, n);
            });
            Add("Сменить иконку…", () =>
            {
                var f = Dialogs.PickIcon();
                if (f != null)
                    src.SetIcon(it, f);
            });
            if (!string.IsNullOrEmpty(it.Pref.Icon))
                Add("Вернуть исходную иконку", () => src.SetIcon(it, null));
            Add("Убрать с панели", () => src.Remove(it));
            menu.Items.Add(new Separator());
        }
        Add("Открыть папку ярлыков", () => App.OpenFolder(Panel.FolderPath));
        Add("Настройки…", () => App.OpenSettings(Store.Cfg.Panels.IndexOf(Panel)));
        menu.Items.Add(new Separator());
        var side = Store.Cfg.Side;
        Add(OnLeft ? "Перенести на правый край" : "Перенести на левый край", () =>
            m.MoveTo(Store.Cfg.Display, OnLeft ? DockSide.Right : DockSide.Left)
        );
        var all = Displays.All();
        var now = Displays.Chosen(all);
        foreach (var d in all)
            if (d != now)
                Add("Перенести: " + d.Name, () => m.MoveTo(d.Primary ? "" : d.Id, side));
        MenuOpen = true;
        label.Off();
        if (!IsActive)
        {
            var f = Native.GetForegroundWindow();
            if (f != hwnd)
                PrevFocus = f;
            Activate();
        }
        menu.PlacementTarget = this;
        menu.Closed += (_, _) =>
        {
            MenuOpen = false;
            LeftAt = null;
            Entered = true;
        };
        menu.IsOpen = true;
    }

    bool closed;

    public void Destroy()
    {
        closed = true;
        m.Source(Panel).Changed -= OnSource;
        if (ticking)
            CompositionTarget.Rendering -= Frame;
        ticking = true;
        label.Close();
        base.Close();
    }
}

/// <summary>Плашка с полным названием сбоку от панели; мышь её не замечает.</summary>
public class LabelWindow : Window
{
    readonly Border box = new()
    {
        CornerRadius = new(11),
        Padding = new(13, 6, 13, 7),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
        BorderThickness = new(1),
    };
    readonly TextBlock text = new()
    {
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    readonly TranslateTransform t = new();
    double alpha,
        alphaTo,
        y,
        yTo;
    PanelStyle style;
    string sig;
    bool left;

    public LabelWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = 380;
        Height = 44;
        IsHitTestVisible = false;
        Title = "EdgeDock";
        FontFamily = new FontFamily("Segoe UI");
        box.Child = text;
        box.RenderTransform = t;
        Content = box;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x08000000 | 0x80 | 0x20);
        };
    }

    public void On(string s, PanelStyle st, double x, double cy, bool toRight, IntPtr monH, Native.MONITORINFO mon)
    {
        Native.ToMonitor(new WindowInteropHelper(this).EnsureHandle(), monH, mon);
        left = toRight; // toRight: панель слева, плашка справа от неё
        box.HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        text.Text = s;
        var g = st.Background + st.Text + st.Accent;
        if (g != sig || style != st)
        {
            sig = g;
            style = st;
            box.Background = Ui.B(st.Background, .94);
            text.Foreground = Ui.B(st.Text);
            box.BorderBrush = Ui.B(st.Accent, .75);
        }
        Left = left ? x : x - Width;
        yTo = cy - Height / 2;
        if (alpha < 0.05)
        {
            y = yTo;
            Top = y;
        }
        alphaTo = 1;
        if (!IsVisible)
        {
            box.Opacity = 0;
            Show();
        }
    }

    public void Off() => alphaTo = 0;

    public bool Tick(double k)
    {
        bool more = Ui.Go(ref alpha, alphaTo, k, 0.01);
        more |= Ui.Go(ref y, yTo, k, 0.3);
        box.Opacity = alpha;
        t.X = (1 - alpha) * (left ? -14 : 14);
        if (IsVisible && Math.Abs(Top - y) > 0.1)
            Top = y;
        if (alpha == 0 && alphaTo == 0 && IsVisible)
            Hide();
        return more;
    }
}
