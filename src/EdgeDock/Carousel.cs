using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace EdgeDock;

public static class Ui
{
    public static Color C(string hex, double a = 1)
    {
        Color c;
        try
        {
            c = (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            c = Colors.Gray;
        }
        c.A = (byte)Math.Round(255 * Math.Clamp(a, 0, 1));
        return c;
    }

    public static SolidColorBrush B(string hex, double a = 1)
    {
        var b = new SolidColorBrush(C(hex, a));
        b.Freeze();
        return b;
    }

    public static double Lum(string hex)
    {
        var c = C(hex);
        return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
    }

    public static int Mod(long a, int n) => (int)(((a % n) + n) % n);

    /// <summary>Плавное приближение; возвращает true, пока движение не закончено.</summary>
    public static bool Go(ref double v, double to, double k, double eps)
    {
        if (v == to)
            return false;
        v += (to - v) * k;
        if (Math.Abs(to - v) < eps)
        {
            v = to;
        }
        return true;
    }
}

/// <summary>Вертикальная бесконечная карусель. Создаёт только видимые ячейки.</summary>
public class Carousel : Canvas
{
    const double Pad = 8;

    class Slot
    {
        public Grid El;
        public Border Hl;
        public Image Img;
        public Border Plate;
        public TextBlock Lbl;
        public ScaleTransform S = new(1, 1);
        public TranslateTransform T = new();
        public double Scale = 1,
            Alpha;
        public long L = long.MinValue;
        public DockItem Item;
        public Action OnIcon;
    }

    public PanelStyle St;
    ItemSource src;
    List<DockItem> items = new();
    readonly List<Slot> slots = new();
    int visible = 1;
    double off,
        offTo,
        idle;
    bool infinite,
        over;
    Point mouse;
    long pressed = long.MinValue;
    Point pressAt;
    bool dragging;
    long dragL;
    public long Selected = long.MinValue;
    long hover = long.MinValue;
    public event Action<DockItem> Launch;
    public event Action<DockItem> Menu;
    public event Action<DockItem, double> Hover;
    public event Action NeedTick;
    public bool Dragging => dragging;
    public double Step => StepOf(St);

    public static double StepOf(PanelStyle s) => s.IconSize + s.Spacing + (s.Labels ? 16 : 0);

    public int Count => items.Count;
    public List<DockItem> Items => items;

    public static double HeightFor(int rows, double step) => rows * step + Pad * 2;

    public Carousel()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;
        MouseEnter += (_, e) =>
        {
            over = true;
            mouse = e.GetPosition(this);
            Selected = long.MinValue;
            NeedTick?.Invoke();
        };
        MouseLeave += (_, _) =>
        {
            over = false;
            NeedTick?.Invoke();
        };
        MouseMove += Move;
        MouseLeftButtonDown += (_, e) =>
        {
            pressAt = e.GetPosition(this);
            pressed = At(pressAt.Y);
            if (pressed != long.MinValue)
                CaptureMouse();
            NeedTick?.Invoke();
        };
        MouseLeftButtonUp += (_, e) =>
        {
            var p = pressed;
            bool d = dragging;
            pressed = long.MinValue;
            dragging = false;
            ReleaseMouseCapture();
            if (d)
                src.CommitOrder();
            else if (p != long.MinValue && At(e.GetPosition(this).Y) == p && IsMouseOver)
                Fire(p);
            NeedTick?.Invoke();
        };
        LostMouseCapture += (_, _) =>
        {
            if (dragging)
            {
                dragging = false;
                src.CommitOrder();
            }
            pressed = long.MinValue;
        };
        MouseRightButtonUp += (_, e) =>
        {
            var l = At(e.GetPosition(this).Y);
            Menu?.Invoke(l == long.MinValue ? null : ItemAt(l));
            e.Handled = true;
        };
    }

    DockItem ItemAt(long l) => items.Count == 0 ? null : items[Ui.Mod(l, items.Count)];

    public void Fire(long l)
    {
        var it = ItemAt(l);
        if (it == null)
            return;
        it.Pulse = 1;
        Launch?.Invoke(it);
        NeedTick?.Invoke();
    }

    public void FireSelected()
    {
        if (Selected != long.MinValue)
            Fire(Selected);
    }

    long At(double y)
    {
        if (items.Count == 0)
            return long.MinValue;
        long l = (long)Math.Floor((y - Pad) / Step + off);
        return !infinite && (l < 0 || l >= items.Count) ? long.MinValue : l;
    }

    void Move(object s, MouseEventArgs e)
    {
        mouse = e.GetPosition(this);
        Selected = long.MinValue;
        if (pressed != long.MinValue && !dragging && Math.Abs(mouse.Y - pressAt.Y) > 10 && items.Count > 1)
        {
            dragging = true;
            dragL = pressed;
        }
        if (dragging)
        {
            var l = At(Math.Clamp(mouse.Y, Pad, ActualHeight - Pad - 1));
            while (l != long.MinValue && l != dragL)
            {
                long n = dragL + Math.Sign(l - dragL);
                int a = Ui.Mod(dragL, items.Count),
                    b = Ui.Mod(n, items.Count);
                (items[a], items[b]) = (items[b], items[a]);
                items[a].Shift += n - dragL;
                items[b].Shift -= n - dragL;
                dragL = n;
                foreach (var x in slots)
                    x.L = long.MinValue;
            }
        }
        NeedTick?.Invoke();
    }

    public void Wheel(int delta)
    {
        if (!infinite)
            return;
        offTo -= delta / 120.0;
        idle = 0;
        Selected = long.MinValue;
        NeedTick?.Invoke();
    }

    public void Select(int dir)
    {
        if (items.Count == 0)
            return;
        if (Selected == long.MinValue)
            Selected = dir > 0 ? (long)Math.Round(offTo) : (long)Math.Round(offTo) + Math.Min(visible, items.Count) - 1;
        else
            Selected += dir;
        Reveal();
    }

    public void SelectIndex(int i)
    {
        long b = (long)Math.Round(offTo);
        Selected = infinite ? b + Ui.Mod(i - b, items.Count) : i;
        Reveal();
    }

    void Reveal()
    {
        if (!infinite)
            Selected = Math.Clamp(Selected, 0, items.Count - 1);
        else if (Selected < offTo)
            offTo = Selected;
        else if (Selected > offTo + visible - 1)
            offTo = Selected - visible + 1;
        NeedTick?.Invoke();
    }

    public void SetSource(ItemSource s, PanelStyle st, int rows, bool reset)
    {
        src = s;
        St = st;
        items = s.Items;
        visible = Math.Max(1, rows);
        infinite = items.Count > visible;
        if (reset || !infinite)
        {
            off = offTo = 0;
            Selected = long.MinValue;
        }
        int need = infinite ? visible + 2 : items.Count;
        foreach (var x in slots)
            Unbind(x);
        Children.Clear();
        slots.Clear();
        for (int i = 0; i < need; i++)
        {
            var x = Make();
            slots.Add(x);
            Children.Add(x.El);
        }
        OpacityMask = infinite
            ? new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Colors.Transparent, 0),
                    new(Colors.Black, 0.035),
                    new(Colors.Black, 0.965),
                    new(Colors.Transparent, 1),
                },
                90
            )
            : null;
        NeedTick?.Invoke();
    }

    Slot Make()
    {
        double w = Width,
            sz = St.IconSize;
        var x = new Slot();
        x.Img = new Image
        {
            Width = St.Plate ? sz * 0.72 : sz,
            Height = St.Plate ? sz * 0.72 : sz,
            Stretch = Stretch.Uniform,
        };
        RenderOptions.SetBitmapScalingMode(x.Img, BitmapScalingMode.HighQuality);
        x.Plate = new Border
        {
            Width = sz,
            Height = sz,
            Child = x.Img,
            CornerRadius = new(sz * 0.24),
            Background = St.Plate ? Ui.B(St.Text, 0.14) : null,
        };
        x.Hl = new Border
        {
            Width = sz + 8,
            Height = sz + 8,
            CornerRadius = new((sz + 8) * 0.26),
            Background = Ui.B(St.Accent, 0.34),
            BorderBrush = Ui.B(St.Accent, 0.85),
            BorderThickness = new(1),
            Opacity = 0,
        };
        var icon = new Grid
        {
            Height = sz,
            Width = w,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = x.S,
            RenderTransformOrigin = new(0.5, 0.5),
        };
        x.Hl.Margin = new(0, -4, 0, -4);
        icon.Children.Add(x.Hl);
        icon.Children.Add(x.Plate);
        x.El = new Grid
        {
            Width = w,
            Height = Step,
            RenderTransform = x.T,
            IsHitTestVisible = false,
        };
        icon.Margin = new(0, St.Spacing / 2, 0, 0);
        x.El.Children.Add(icon);
        x.Lbl = new TextBlock
        {
            Foreground = Ui.B(St.Text),
            FontSize = 12,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new(6, 0, 6, St.Spacing / 2 - 5),
            Visibility = St.Labels ? Visibility.Visible : Visibility.Collapsed,
        };
        x.El.Children.Insert(0, x.Lbl);
        x.OnIcon = () => x.Img.Source = x.Item?.Icon;
        return x;
    }

    void Unbind(Slot x)
    {
        if (x.Item != null)
            x.Item.IconChanged -= x.OnIcon;
        x.Item = null;
    }

    /// <summary>Шаг анимации. Возвращает true, если нужен следующий кадр.</summary>
    public bool Tick(double dt, double k)
    {
        if (St == null)
            return false;
        bool more = false;
        int n = items.Count;
        if (infinite && offTo != Math.Round(offTo))
        {
            idle += dt;
            if (idle > 0.16)
                offTo = Math.Round(offTo);
            more = true;
        }
        more |= Ui.Go(ref off, offTo, k, 0.002);
        long hv =
            dragging ? dragL
            : over && pressed == long.MinValue || over && pressed != long.MinValue ? At(mouse.Y)
            : Selected;
        double sel = double.NaN;
        foreach (var it in items)
        {
            more |= Ui.Go(ref it.Shift, 0, k, 0.004);
            if (it.Pulse > 0)
            {
                it.Pulse = Math.Max(0, it.Pulse - dt / 0.45);
                more = true;
            }
        }
        long first = infinite ? (long)Math.Floor(off) : 0;
        double step = Step;
        for (int i = 0; i < slots.Count; i++)
        {
            long l = first + i;
            var x = slots[infinite ? Ui.Mod(l, slots.Count) : i];
            if (x.L != l || x.Item == null)
            {
                bool fresh = x.L == long.MinValue && x.Item != null;
                Unbind(x);
                x.L = l;
                x.Item = ItemAt(l);
                if (x.Item == null)
                    continue;
                x.Item.IconChanged += x.OnIcon;
                x.OnIcon();
                x.Lbl.Text = x.Item.Name;
                if (!fresh)
                {
                    x.Scale = 1;
                    x.Alpha = 0;
                }
            }
            double y = Pad + (l - off - x.Item.Shift) * step;
            double to =
                l == hv ? St.HoverScale
                : hv != long.MinValue && Math.Abs(l - hv) == 1 ? 1 + (St.HoverScale - 1) * 0.22
                : 1;
            if (l == pressed && !dragging)
                to *= 0.9;
            more |= Ui.Go(ref x.Scale, to, k, 0.002);
            more |= Ui.Go(ref x.Alpha, l == hv ? 1 : 0, k, 0.01);
            double edge = 1;
            if (infinite)
            {
                double d = Math.Min(1, Math.Abs((l - off + 0.5) / visible * 2 - 1));
                edge = 1 - 0.14 * d * d * d;
            }
            double p = 1 + 0.2 * Math.Sin(Math.PI * x.Item.Pulse);
            x.S.ScaleX = x.S.ScaleY = x.Scale * edge * p;
            x.T.Y = y;
            x.Hl.Opacity = x.Alpha;
            x.Lbl.Opacity = 0.9 * (1 - x.Alpha);
            SetZIndex(x.El, l == hv ? 2 : 0);
            if (l == hv)
                sel = y + (St.Spacing + St.IconSize) / 2;
        }
        if (hv != hover || (hv != long.MinValue && more))
        {
            hover = hv;
            Hover?.Invoke(hv == long.MinValue || double.IsNaN(sel) ? null : ItemAt(hv), sel);
        }
        return more;
    }
}
