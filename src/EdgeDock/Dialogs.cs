using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EdgeDock;

public static class Dialogs
{
    public static Brush R(string k) => (Brush)Application.Current.Resources[k];

    public static Window Frame(string title, double w)
    {
        var d = new Window
        {
            Title = title,
            Width = w,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            Background = R("Bg"),
            Foreground = R("Fg"),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
            ShowInTaskbar = false,
            UseLayoutRounding = true,
        };
        Dark(d);
        return d;
    }

    public static void Dark(Window d) =>
        d.SourceInitialized += (_, _) =>
        {
            int v = 1;
            try
            {
                Native.DwmSetWindowAttribute(new WindowInteropHelper(d).Handle, 20, ref v, 4);
            }
            catch { }
        };

    static StackPanel Buttons(Window d, string ok)
    {
        var y = new Button
        {
            Content = ok,
            IsDefault = true,
            Background = R("Acc"),
            MinWidth = 90,
        };
        y.Click += (_, _) => d.DialogResult = true;
        var n = new Button
        {
            Content = "Отмена",
            IsCancel = true,
            MinWidth = 90,
            Margin = new(8, 0, 0, 0),
        };
        var s = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new(0, 16, 0, 0),
        };
        s.Children.Add(y);
        s.Children.Add(n);
        return s;
    }

    public static string Ask(string title, string val)
    {
        var d = Frame(title, 380);
        var t = new TextBox { Text = val };
        var s = new StackPanel { Margin = new(18) };
        s.Children.Add(t);
        s.Children.Add(Buttons(d, "Сохранить"));
        d.Content = s;
        d.Loaded += (_, _) =>
        {
            d.Activate();
            t.Focus();
            t.SelectAll();
        };
        return d.ShowDialog() == true ? t.Text.Trim() : null;
    }

    public static bool Confirm(string title, string text, string ok)
    {
        var d = Frame(title, 420);
        var s = new StackPanel { Margin = new(18) };
        s.Children.Add(
            new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 20,
            }
        );
        s.Children.Add(Buttons(d, ok));
        d.Content = s;
        return d.ShowDialog() == true;
    }

    public static string PickIcon()
    {
        var f = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Выберите иконку",
            Filter = "Изображения и иконки|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.exe",
        };
        return f.ShowDialog() == true ? f.FileName : null;
    }

    /// <summary>Выбор цвета: поле насыщенность/яркость, полоса оттенка и HEX.</summary>
    public static void PickColor(UIElement at, string start, Action<string> changed)
    {
        double h,
            s,
            v;
        ToHsv(Ui.C(start), out h, out s, out v);
        bool lockHex = false;
        var pop = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = at,
            StaysOpen = false,
            AllowsTransparency = true,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            VerticalOffset = 6,
        };
        var hueFill = new Border { CornerRadius = new(8) };
        var sv = new Canvas
        {
            Width = 220,
            Height = 140,
            Background = Brushes.Transparent,
            Cursor = Cursors.Cross,
        };
        var white = new Border
        {
            CornerRadius = new(8),
            Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0),
        };
        var black = new Border
        {
            CornerRadius = new(8),
            Background = new LinearGradientBrush(Colors.Transparent, Colors.Black, 90),
        };
        var dot = new Ellipse
        {
            Width = 14,
            Height = 14,
            Stroke = Brushes.White,
            StrokeThickness = 2,
            IsHitTestVisible = false,
        };
        foreach (var b in new[] { hueFill, white, black })
        {
            b.Width = 220;
            b.Height = 140;
            sv.Children.Add(b);
        }
        sv.Children.Add(dot);
        var gs = new GradientStopCollection();
        for (int i = 0; i <= 6; i++)
            gs.Add(new GradientStop(FromHsv(i * 60 % 360, 1, 1), i / 6.0));
        var hue = new Canvas
        {
            Width = 220,
            Height = 16,
            Margin = new(0, 12, 0, 12),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
        };
        hue.Children.Add(
            new Border
            {
                Width = 220,
                Height = 16,
                CornerRadius = new(8),
                Background = new LinearGradientBrush(gs, 0),
            }
        );
        var mark = new Border
        {
            Width = 6,
            Height = 20,
            CornerRadius = new(3),
            Background = Brushes.White,
            IsHitTestVisible = false,
        };
        Canvas.SetTop(mark, -2);
        hue.Children.Add(mark);
        var hex = new TextBox { Text = start };
        void Show(bool fire)
        {
            hueFill.Background = new SolidColorBrush(FromHsv(h, 1, 1));
            Canvas.SetLeft(dot, s * 220 - 7);
            Canvas.SetTop(dot, (1 - v) * 140 - 7);
            Canvas.SetLeft(mark, h / 360 * 220 - 3);
            var c = FromHsv(h, s, v);
            var x = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            if (!lockHex)
            {
                lockHex = true;
                hex.Text = x;
                lockHex = false;
            }
            if (fire)
                changed(x);
        }
        void Drag(Canvas c, Action<Point> a)
        {
            c.MouseLeftButtonDown += (_, e) =>
            {
                c.CaptureMouse();
                a(e.GetPosition(c));
            };
            c.MouseMove += (_, e) =>
            {
                if (c.IsMouseCaptured)
                    a(e.GetPosition(c));
            };
            c.MouseLeftButtonUp += (_, _) => c.ReleaseMouseCapture();
        }
        Drag(sv, p =>
        {
            s = Math.Clamp(p.X / 220, 0, 1);
            v = 1 - Math.Clamp(p.Y / 140, 0, 1);
            Show(true);
        });
        Drag(hue, p =>
        {
            h = Math.Clamp(p.X / 220, 0, .9999) * 360;
            Show(true);
        });
        hex.TextChanged += (_, _) =>
        {
            if (lockHex || !System.Text.RegularExpressions.Regex.IsMatch(hex.Text, "^#[0-9A-Fa-f]{6}$"))
                return;
            ToHsv(Ui.C(hex.Text), out h, out s, out v);
            lockHex = true;
            Show(true);
            lockHex = false;
        };
        var sp = new StackPanel();
        sp.Children.Add(sv);
        sp.Children.Add(hue);
        sp.Children.Add(hex);
        pop.Child = new Border
        {
            Background = R("Card"),
            BorderBrush = R("Ln"),
            BorderThickness = new(1),
            CornerRadius = new(12),
            Padding = new(14),
            Child = sp,
        };
        Show(false);
        pop.IsOpen = true;
    }

    static void ToHsv(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0,
            g = c.G / 255.0,
            b = c.B / 255.0,
            mx = Math.Max(r, Math.Max(g, b)),
            mn = Math.Min(r, Math.Min(g, b)),
            d = mx - mn;
        h =
            d == 0 ? 0
            : mx == r ? 60 * ((g - b) / d)
            : mx == g ? 60 * ((b - r) / d + 2)
            : 60 * ((r - g) / d + 4);
        if (h < 0)
            h += 360;
        s = mx == 0 ? 0 : d / mx;
        v = mx;
    }

    static Color FromHsv(double h, double s, double v)
    {
        double F(double n)
        {
            double k = (n + h / 60) % 6;
            return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1));
        }
        return Color.FromRgb((byte)Math.Round(F(5) * 255), (byte)Math.Round(F(3) * 255), (byte)Math.Round(F(1) * 255));
    }
}
