using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace EdgeDock;

public class SettingsWindow : Window
{
    static AppConfig Cfg => Store.Cfg;
    static Manager Mgr => App.Mgr;

    static Brush R(string k) => Dialogs.R(k);

    readonly ListBox nav = new() { Margin = new(10, 4, 10, 10) };
    readonly StackPanel page = new() { Margin = new(26, 20, 26, 26) };
    readonly ScrollViewer scroll;
    readonly WrapPanel pick = new() { Margin = new(26, 18, 26, 0) };
    int cur;
    int tab;
    static readonly string[] Tabs =
    {
        "Панели",
        "Дизайн",
        "Ярлыки",
        "Поведение",
        "Игровой режим",
        "Горячие клавиши",
        "Пресеты",
    };
    PanelConfig P => Cfg.Panels[cur];
    ItemSource watched;

    public SettingsWindow()
    {
        Title = "EdgeDock — настройки";
        Width = 860;
        Height = 680;
        MinWidth = 720;
        MinHeight = 460;
        Background = R("Bg");
        Foreground = R("Fg");
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/app.ico"));
        Dialogs.Dark(this);
        cur = Cfg.ActivePanel;
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = new(200) });
        g.ColumnDefinitions.Add(new());
        var side = new DockPanel { Background = R("Side") };
        var head = new TextBlock
        {
            Text = "EdgeDock",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new(20, 20, 0, 12),
        };
        DockPanel.SetDock(head, Dock.Top);
        side.Children.Add(head);
        foreach (var t in Tabs)
            nav.Items.Add(new TextBlock { Text = t, FontSize = 14 });
        side.Children.Add(nav);
        g.Children.Add(side);
        var right = new DockPanel();
        Grid.SetColumn(right, 1);
        DockPanel.SetDock(pick, Dock.Top);
        right.Children.Add(pick);
        scroll = new ScrollViewer
        {
            Content = page,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
        };
        right.Children.Add(scroll);
        g.Children.Add(right);
        Content = g;
        nav.SelectionChanged += (_, _) =>
        {
            if (nav.SelectedIndex < 0)
            {
                nav.SelectedIndex = tab;
                return;
            }
            if (nav.SelectedIndex == tab && page.Children.Count > 0)
                return;
            tab = nav.SelectedIndex;
            scroll.ScrollToTop();
            Draw();
        };
        nav.SelectedIndex = 0;
        Mgr.StateChanged += OnState;
        Mgr.DisplaysChanged += OnDisplays;
        Closed += (_, _) =>
        {
            Mgr.StateChanged -= OnState;
            Mgr.DisplaysChanged -= OnDisplays;
            Unwatch();
            Mgr.Preview = null;
            Mgr.Rest();
            Store.Save();
        };
        StateChanged += (_, _) => Preview();
    }

    void OnDisplays()
    {
        if (tab == 0)
            Draw();
        else
            Preview();
    }

    void OnState()
    {
        if (tab is 4)
            Draw();
    }

    void Unwatch()
    {
        if (watched != null)
            watched.Changed -= Draw;
        watched = null;
    }

    public void PickPanel(int i)
    {
        cur = i;
        Draw();
    }

    // Пока открыты разделы панели, она показана на экране и меняется сразу
    void Preview()
    {
        Mgr.Preview = tab <= 2 && P.Enabled && WindowState != WindowState.Minimized ? P : null;
        Mgr.Rest();
    }

    void Draw()
    {
        Unwatch();
        page.Children.Clear();
        pick.Children.Clear();
        pick.Visibility = tab <= 2 ? Visibility.Visible : Visibility.Collapsed;
        cur = Math.Clamp(cur, 0, Cfg.Panels.Count - 1);
        for (int i = 0; i < Cfg.Panels.Count; i++)
        {
            int n = i;
            var p = Cfg.Panels[i];
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(
                new Path
                {
                    Data = Glyphs.Get(p.Glyph),
                    Fill = R("Fg"),
                    Width = 14,
                    Height = 14,
                    Stretch = Stretch.Uniform,
                    Margin = new(0, 0, 8, 0),
                }
            );
            sp.Children.Add(
                new TextBlock
                {
                    Text = p.Name,
                    MaxWidth = 130,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                }
            );
            var b = Btn(
                null,
                () =>
                {
                    cur = n;
                    Draw();
                },
                i == cur
            );
            b.Content = sp;
            b.Opacity = p.Enabled ? 1 : .5;
            b.Margin = new(0, 0, 8, 6);
            pick.Children.Add(b);
        }
        if (Cfg.Panels.Count < AppConfig.MaxPanels)
        {
            var add = Btn("+ Панель", () =>
                Safe(() =>
                {
                    if (Mgr.AddPanel(P) is { } np)
                    {
                        cur = Cfg.Panels.IndexOf(np);
                        nav.SelectedIndex = 0;
                        Draw();
                    }
                })
            );
            add.Margin = new(0, 0, 8, 6);
            add.ToolTip = $"Добавить панель, всего до {AppConfig.MaxPanels}";
            pick.Children.Add(add);
        }
        switch (tab)
        {
            case 0:
                PagePanels();
                break;
            case 1:
                PageDesign();
                break;
            case 2:
                PageItems();
                break;
            case 3:
                PageBehavior();
                break;
            case 4:
                PageGame();
                break;
            case 5:
                PageKeys();
                break;
            default:
                PagePresets();
                break;
        }
        Preview();
    }

    // ---------- строительные блоки ----------
    static Button Btn(string t, Action a, bool accent = false)
    {
        var b = new Button { Content = t };
        if (accent)
            b.Background = R("Acc");
        b.Click += (_, _) => a();
        return b;
    }

    static TextBlock Note(string t) =>
        new()
        {
            Text = t,
            Foreground = R("Dim"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            LineHeight = 17,
            Margin = new(0, 4, 0, 6),
        };

    StackPanel Card(string title)
    {
        page.Children.Add(
            new TextBlock
            {
                Text = title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new(0, page.Children.Count == 0 ? 0 : 20, 0, 8),
            }
        );
        var s = new StackPanel();
        page.Children.Add(
            new Border
            {
                Background = R("Card"),
                CornerRadius = new(12),
                Padding = new(18, 8, 18, 8),
                Child = s,
            }
        );
        return s;
    }

    static void Row(Panel s, string label, FrameworkElement c, string note = null)
    {
        var g = new Grid { MinHeight = 42 };
        g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var l = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 5, 16, 5) };
        l.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap });
        if (note != null)
            l.Children.Add(
                new TextBlock
                {
                    Text = note,
                    Foreground = R("Dim"),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new(0, 2, 0, 0),
                }
            );
        c.VerticalAlignment = VerticalAlignment.Center;
        c.Margin = new(0, 5, 0, 5);
        Grid.SetColumn(c, 1);
        g.Children.Add(l);
        g.Children.Add(c);
        s.Children.Add(g);
    }

    static CheckBox Check(bool v, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = v };
        c.Click += (_, _) =>
        {
            set(c.IsChecked == true);
            App.SaveSoon();
        };
        return c;
    }

    static FrameworkElement Slide(
        double min,
        double max,
        double step,
        double v,
        Func<double, string> fmt,
        Action<double> set
    )
    {
        var t = new TextBlock
        {
            Text = fmt(v),
            Width = 62,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = R("Dim"),
        };
        var s = new Slider
        {
            Minimum = min,
            Maximum = max,
            Width = 200,
            TickFrequency = step,
            IsSnapToTickEnabled = true,
            Value = v,
            SmallChange = step,
            LargeChange = step * 5,
        };
        s.ValueChanged += (_, _) =>
        {
            t.Text = fmt(s.Value);
            set(s.Value);
            App.SaveSoon();
        };
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(s);
        p.Children.Add(t);
        return p;
    }

    static ComboBox Combo(string[] names, int v, Action<int> set)
    {
        var c = new ComboBox { Width = 262 };
        foreach (var n in names)
            c.Items.Add(n);
        c.SelectedIndex = v;
        c.SelectionChanged += (_, _) =>
        {
            if (c.SelectedIndex >= 0)
            {
                set(c.SelectedIndex);
                App.SaveSoon();
            }
        };
        return c;
    }

    static FrameworkElement Colour(string v, Action<string> set)
    {
        var b = new Border
        {
            Width = 54,
            Height = 26,
            CornerRadius = new(7),
            BorderBrush = R("Ln"),
            BorderThickness = new(1),
            Background = Ui.B(v),
            Cursor = Cursors.Hand,
        };
        b.MouseLeftButtonUp += (_, _) => Dialogs.PickColor(b, v, x =>
            {
                v = x;
                b.Background = Ui.B(x);
                set(x);
                App.SaveSoon();
            });
        return b;
    }

    static FrameworkElement KeyBox(string v, Action<string> set)
    {
        var t = new TextBox
        {
            Text = v,
            Width = 180,
            IsReadOnly = true,
            IsReadOnlyCaretVisible = false,
            TextAlignment = TextAlignment.Center,
            Cursor = Cursors.Hand,
        };
        void Show() => t.Text = string.IsNullOrEmpty(v) ? "не задано" : v;
        Show();
        void Set(string x)
        {
            v = x;
            set(x);
            App.SaveSoon();
            Keyboard.ClearFocus();
        }
        t.GotKeyboardFocus += (_, _) =>
        {
            Mgr.SuspendKeys();
            t.Text = "нажмите клавиши…";
        };
        t.LostKeyboardFocus += (_, _) =>
        {
            Show();
            Mgr.BindKeys();
        };
        t.PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            var m = Keyboard.Modifiers;
            if (
                k
                is Key.LeftCtrl
                    or Key.RightCtrl
                    or Key.LeftAlt
                    or Key.RightAlt
                    or Key.LeftShift
                    or Key.RightShift
                    or Key.LWin
                    or Key.RWin
                    or Key.ImeProcessed
                    or Key.DeadCharProcessed
            )
                return;
            if (k == Key.Escape && m == 0)
            {
                Keyboard.ClearFocus();
                return;
            }
            if (k is Key.Back or Key.Delete && m == 0)
            {
                Set("");
                return;
            }
            if ((m & ~ModifierKeys.Shift) == 0 && !(k >= Key.F1 && k <= Key.F24))
            {
                t.Text = "добавьте Ctrl, Alt или Win";
                return;
            }
            Set(HotkeyHost.Format(k, m));
        };
        var x = Btn("×", () =>
        {
            Set("");
            Show();
            Mgr.BindKeys();
        });
        x.Padding = new(10, 5, 10, 6);
        x.Margin = new(6, 0, 0, 0);
        x.ToolTip = "Очистить";
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(t);
        p.Children.Add(x);
        return p;
    }

    static WrapPanel Line(params UIElement[] e)
    {
        var w = new WrapPanel { Margin = new(0, 6, 0, 6) };
        foreach (var x in e)
        {
            if (x is FrameworkElement f)
                f.Margin = new(0, 0, 8, 6);
            w.Children.Add(x);
        }
        return w;
    }

    // ---------- разделы ----------
    void PagePanels()
    {
        var s = Card("Расположение");
        Row(s, "Вид", Combo(new[] { "Одна панель с переключением", "Панели друг под другом" }, (int)Cfg.Layout, i =>
            {
                Cfg.Layout = (DockLayout)i;
                Mgr.Rebuild();
            }));
        var ds = Displays.All();
        var names = ds.Select(d => d.Name).Prepend("Основной экран Windows").ToList();
        int di = ds.FindIndex(d => Cfg.Display.Length > 0 && d.Id == Cfg.Display) + 1;
        bool lost = Cfg.Display.Length > 0 && di == 0;
        if (lost)
        {
            names.Add("Выбранный экран отключён");
            di = names.Count - 1;
        }
        Row(s, "Экран", Combo(names.ToArray(), di, i =>
            {
                if (i <= ds.Count)
                    Dispatcher.BeginInvoke(() => Mgr.MoveTo(i == 0 ? "" : ds[i - 1].Id, Cfg.Side));
            }), lost ? "Пока панель на основном экране, вернётся после подключения" : null);
        Row(
            s,
            "Сторона",
            Combo(new[] { "Правый край", "Левый край" }, (int)Cfg.Side, i =>
                Dispatcher.BeginInvoke(() => Mgr.MoveTo(Cfg.Display, (DockSide)i))
            )
        );
        Row(
            s,
            "Положение по высоте",
            Slide(
                0,
                100,
                5,
                Cfg.VerticalPos,
                v => v == 50 ? "центр" : $"{v:0}%",
                v =>
                {
                    Cfg.VerticalPos = v;
                    Mgr.Realign();
                }
            )
        );
        s = Card($"Панель «{P.Name}»");
        Row(s, "Использовать эту панель", Check(P.Enabled, v =>
            {
                if (!v && Cfg.Panels.Count(p => p.Enabled) == 1)
                {
                    Draw();
                    return;
                }
                P.Enabled = v;
                Cfg.Normalize();
                Mgr.Rebuild();
                Draw();
            }));
        var name = new TextBox
        {
            Text = P.Name,
            Width = 262,
            MaxLength = 40,
        };
        name.LostKeyboardFocus += (_, _) =>
        {
            if (name.Text.Trim().Length > 0 && name.Text.Trim() != P.Name)
            {
                P.Name = name.Text.Trim();
                App.SaveSoon();
                Mgr.Restyle();
                Dispatcher.BeginInvoke(Draw);
            }
        };
        Row(s, "Название", name);
        var gl = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var g in Glyphs.All)
        {
            var b = Btn(
                null,
                () =>
                {
                    P.Glyph = g.Id;
                    App.SaveSoon();
                    Mgr.Restyle();
                    Draw();
                },
                g.Id == P.Glyph
            );
            b.Content = new Path
            {
                Data = Glyphs.Get(g.Id),
                Fill = R("Fg"),
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
            };
            b.Padding = new(7);
            b.Margin = new(3, 0, 0, 0);
            b.ToolTip = g.Name;
            gl.Children.Add(b);
        }
        Row(s, "Значок", gl);
        Row(
            s,
            "Режим показа",
            Combo(new[] { "Поверх окон", "Автоскрытие у края экрана", "Только по горячей клавише" }, (int)P.Mode, i =>
            {
                P.Mode = (PanelMode)i;
                Mgr.Restyle();
            }),
            "Горячая клавиша работает в любом режиме"
        );
        Row(s, "Горячая клавиша", KeyBox(P.Hotkey, v => P.Hotkey = v));
        Row(
            s,
            "Это панель с играми",
            Check(P.IsGames, v => P.IsGames = v),
            "Запуск отсюда сразу включает игровой режим"
        );
        s.Children.Add(
            Line(Btn("Открыть папку ярлыков", () => App.OpenFolder(P.FolderPath)), Btn("Применить режим ко всем", () =>
                {
                    foreach (var p in Cfg.Panels)
                        p.Mode = P.Mode;
                    App.SaveSoon();
                    Mgr.Restyle();
                    Done("Режим применён ко всем панелям");
                }))
        );
        if (Cfg.Panels.Count > 1)
            s.Children.Add(Line(Btn("Удалить панель", () =>
                    {
                        if (
                            !Dialogs.Confirm(
                                "Удалить панель?",
                                $"Панель «{P.Name}» и её настройки будут удалены. Ярлыки останутся в папке «{P.Folder}».",
                                "Удалить"
                            )
                        )
                            return;
                        Mgr.RemovePanel(P);
                        cur = Cfg.ActivePanel;
                        Draw();
                    })));
    }

    void Done(string t)
    {
        Title = "EdgeDock — " + t;
        var d = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        d.Tick += (_, _) =>
        {
            d.Stop();
            Title = "EdgeDock — настройки";
        };
        d.Start();
    }

    // Способ размытия меняется только у закрытой панели: прячем её и показываем снова
    void Reopen()
    {
        Mgr.Preview = null;
        foreach (var x in Mgr.Windows)
            x.Close(false);
        Mgr.Restyle();
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            if (IsLoaded)
                Preview();
        };
        t.Start();
    }

    void PageDesign()
    {
        var st = P.Style;
        void Up() => Mgr.Restyle();
        var s = Card("Тема");
        var w = new WrapPanel { Margin = new(0, 8, 0, 4) };
        foreach (var (n, apply) in PanelStyle.Themes)
        {
            var d = new PanelStyle();
            apply(d);
            var sw = new Border
            {
                Width = 104,
                Height = 46,
                CornerRadius = new(10),
                Background = new LinearGradientBrush(Ui.C(d.Background), Ui.C(d.Accent), 0),
                BorderThickness = new(2),
                BorderBrush = n == st.Theme ? Brushes.White : R("Ln"),
            };
            var c = new StackPanel
            {
                Margin = new(0, 0, 10, 8),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
            };
            c.Children.Add(sw);
            c.Children.Add(
                new TextBlock
                {
                    Text = n,
                    FontSize = 12,
                    Margin = new(0, 5, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center,
                }
            );
            if (d.Frost)
                sw.Child = new Border { CornerRadius = new(8), Background = PanelWindow.Grain(1) };
            c.MouseLeftButtonUp += (_, _) =>
            {
                var was = st.Blur;
                apply(st);
                st.Theme = n;
                App.SaveSoon();
                if (was != st.Blur)
                    Reopen();
                else
                    Up();
                Draw();
            };
            w.Children.Add(c);
        }
        s.Children.Add(w);
        s = Card("Цвет и стекло");
        Row(s, "Цвет панели", Colour(st.Background, v =>
            {
                st.Background = v;
                Up();
            }));
        Row(s, "Акцент", Colour(st.Accent, v =>
            {
                st.Accent = v;
                Up();
            }));
        Row(s, "Цвет текста", Colour(st.Text, v =>
            {
                st.Text = v;
                Up();
            }));
        Row(
            s,
            "Непрозрачность",
            Slide(
                0,
                100,
                1,
                st.Opacity,
                v => $"{v:0}%",
                v =>
                {
                    st.Opacity = v;
                    Up();
                }
            ),
            "Меньше — прозрачнее"
        );
        Row(
            s,
            "Размытие фона",
            Combo(new[] { "Авто", "Живое, системное", "Снимок фона", "Выключено" }, (int)st.Blur, i =>
            {
                st.Blur = (BlurKind)i;
                Reopen();
            }),
            "Снимок даёт гладкие углы, живое следит за окнами под панелью"
        );
        Row(s, "Матовое стекло", Check(st.Frost, v =>
            {
                st.Frost = v;
                Up();
            }), "Сильное размытие, мелкое зерно и светлая кромка");
        Row(s, "Глянцевый блик Aero", Check(st.Gloss, v =>
            {
                st.Gloss = v;
                Up();
            }));
        Row(s, "Светящаяся рамка", Check(st.Glow, v =>
            {
                st.Glow = v;
                Up();
            }));
        s = Card("Форма и анимация");
        Row(
            s,
            "Видимых иконок, не больше",
            Slide(
                1,
                20,
                1,
                st.MaxRows,
                v => $"{v:0}",
                v =>
                {
                    st.MaxRows = (int)v;
                    Up();
                }
            ),
            "Остальные листаются колесом"
        );
        Row(
            s,
            "Размер иконок",
            Slide(
                32,
                88,
                2,
                st.IconSize,
                v => $"{v:0}",
                v =>
                {
                    st.IconSize = v;
                    Up();
                }
            )
        );
        Row(
            s,
            "Расстояние",
            Slide(
                8,
                40,
                1,
                st.Spacing,
                v => $"{v:0}",
                v =>
                {
                    st.Spacing = v;
                    Up();
                }
            )
        );
        Row(
            s,
            "Увеличение при наведении",
            Slide(
                1,
                1.6,
                .05,
                st.HoverScale,
                v => $"×{v:0.00}",
                v =>
                {
                    st.HoverScale = v;
                    Up();
                }
            )
        );
        Row(
            s,
            "Скругление",
            Slide(
                0,
                50,
                1,
                st.Radius,
                v => $"{v:0}",
                v =>
                {
                    st.Radius = v;
                    Up();
                }
            )
        );
        Row(
            s,
            "Отступ от края экрана",
            Slide(
                0,
                30,
                1,
                st.EdgeGap,
                v => $"{v:0}",
                v =>
                {
                    st.EdgeGap = v;
                    Up();
                }
            )
        );
        Row(
            s,
            "Скорость анимации",
            Slide(
                0,
                2,
                .1,
                st.AnimSpeed,
                v => v == 0 ? "выкл." : $"×{v:0.0}",
                v =>
                {
                    st.AnimSpeed = v;
                    Up();
                }
            )
        );
        Row(s, "Подписи под иконками", Check(st.Labels, v =>
            {
                st.Labels = v;
                Up();
            }), "Полное название всегда видно при наведении");
        Row(s, "Подложка под иконками", Check(st.Plate, v =>
            {
                st.Plate = v;
                Up();
            }));
        page.Children.Add(
            Line(
                Btn(
                    "Применить дизайн ко всем панелям",
                    () =>
                    {
                        foreach (var p in Cfg.Panels)
                            if (p != P)
                                p.Style = st.Clone();
                        App.SaveSoon();
                        Up();
                        Done("Дизайн применён ко всем панелям");
                    },
                    true
                )
            )
        );
    }

    void PageItems()
    {
        var src = Mgr.Source(P);
        watched = src;
        src.Changed += Draw;
        var s = Card($"Ярлыки «{P.Name}»");
        s.Children.Add(
            Note(
                "Порядок можно менять кнопками, перетаскиванием здесь или прямо на панели. Новые ярлыки кладите в папку либо перетащите сюда."
            )
        );
        s.Children.Add(
            Line(
                Btn(
                    "Добавить…",
                    () =>
                    {
                        var f = new Microsoft.Win32.OpenFileDialog
                        {
                            Multiselect = true,
                            DereferenceLinks = false,
                            Title = "Выберите ярлыки или программы",
                            Filter = "Ярлыки и программы|*.lnk;*.url;*.exe;*.bat;*.cmd|Все файлы|*.*",
                        };
                        if (f.ShowDialog(this) == true)
                            src.Add(f.FileNames);
                    },
                    true
                ),
                Btn("Открыть папку", () => App.OpenFolder(P.FolderPath)),
                Btn("По алфавиту", () =>
                {
                    src.Items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
                    src.CommitOrder();
                })
            )
        );
        for (int i = 0; i < src.Items.Count; i++)
        {
            int n = i;
            var it = src.Items[i];
            var g = new Grid
            {
                Background = Brushes.Transparent,
                Height = 50,
                AllowDrop = true,
                Cursor = Cursors.SizeNS,
            };
            g.ColumnDefinitions.Add(new() { Width = new(46) });
            g.ColumnDefinitions.Add(new());
            g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var im = new Image
            {
                Width = 32,
                Height = 32,
                Source = it.Icon,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            it.IconChanged += () => im.Source = it.Icon;
            g.Children.Add(im);
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            tx.Children.Add(new TextBlock { Text = it.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            if (!string.IsNullOrEmpty(it.Pref.Hotkey))
                tx.Children.Add(
                    new TextBlock
                    {
                        Text = it.Pref.Hotkey,
                        FontSize = 11,
                        Foreground = R("Dim"),
                    }
                );
            Grid.SetColumn(tx, 1);
            g.Children.Add(tx);
            void Mv(int to)
            {
                if (to < 0 || to >= src.Items.Count || to == n)
                    return;
                src.Items.RemoveAt(n);
                src.Items.Insert(to, it);
                src.CommitOrder();
            }
            Button B(string t, string tip, Action a)
            {
                var b = Btn(t, a);
                b.Padding = new(9, 4, 9, 5);
                b.Margin = new(4, 0, 0, 0);
                b.ToolTip = tip;
                return b;
            }
            var bt = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            bt.Children.Add(B("↑", "Выше", () => Mv(n - 1)));
            bt.Children.Add(B("↓", "Ниже", () => Mv(n + 1)));
            bt.Children.Add(B("Иконка", "Сменить иконку", () =>
                {
                    var f = Dialogs.PickIcon();
                    if (f != null)
                        src.SetIcon(it, f);
                }));
            bt.Children.Add(B("Клавиша", "Назначить горячую клавишу", () =>
                {
                    var d = Dialogs.Frame("Горячая клавиша: " + it.Name, 340);
                    d.Content = new Border
                    {
                        Padding = new(24),
                        Child = KeyBox(it.Pref.Hotkey, v => it.Pref.Hotkey = v),
                    };
                    d.Owner = this;
                    d.ShowDialog();
                    Mgr.BindKeys();
                    Draw();
                }));
            bt.Children.Add(B("Убрать", "Переместить ярлык в корзину", () => src.Remove(it)));
            Grid.SetColumn(bt, 2);
            g.Children.Add(bt);
            Point st = default;
            g.MouseLeftButtonDown += (_, e) => st = e.GetPosition(null);
            g.MouseMove += (_, e) =>
            {
                if (
                    e.LeftButton == MouseButtonState.Pressed
                    && Math.Abs(e.GetPosition(null).Y - st.Y) > 6
                    && e.OriginalSource is not Button
                )
                    DragDrop.DoDragDrop(g, new DataObject("edgeitem", n), DragDropEffects.Move);
            };
            g.DragEnter += (_, e) =>
            {
                if (e.Data.GetDataPresent("edgeitem"))
                    g.Background = Ui.B("#7C5CFF", .3);
            };
            g.DragLeave += (_, _) => g.Background = Brushes.Transparent;
            g.Drop += (_, e) =>
            {
                if (e.Data.GetData("edgeitem") is int from && from != n)
                {
                    var x = src.Items[from];
                    src.Items.RemoveAt(from);
                    src.Items.Insert(n, x);
                    e.Handled = true;
                    Dispatcher.BeginInvoke(src.CommitOrder);
                }
            };
            s.Children.Add(g);
        }
        if (src.Items.Count == 0)
            s.Children.Add(Note("Пока пусто."));
        page.AllowDrop = true;
        page.Drop -= DropFiles;
        page.Drop += DropFiles;
    }

    void DropFiles(object o, DragEventArgs e)
    {
        if (tab == 2 && e.Data.GetData(DataFormats.FileDrop) is string[] f)
        {
            e.Handled = true;
            Mgr.Source(P).Add(f);
        }
    }

    void PageBehavior()
    {
        var s = Card("Край экрана");
        Row(
            s,
            "Задержка перед открытием",
            Slide(0, 1000, 20, Cfg.EdgeDelay, v => $"{v:0} мс", v => Cfg.EdgeDelay = (int)v),
            "Защищает от случайного открытия"
        );
        Row(
            s,
            "Ширина чувствительной зоны",
            Slide(1, 20, 1, Cfg.EdgeZone, v => $"{v:0} пкс", v => Cfg.EdgeZone = (int)v),
            "Если за этим краем стоит другой монитор, используется не меньше 8 пкс"
        );
        if (Native.Monitors().Count > 1)
            Row(
                s,
                "Открывать при переходе на соседний экран",
                Check(Cfg.EdgeCross, v => Cfg.EdgeCross = v),
                "Если панель стоит на границе двух экранов"
            );
        Row(
            s,
            "Задержка перед скрытием",
            Slide(100, 3000, 50, Cfg.HideDelay, v => $"{v:0} мс", v => Cfg.HideDelay = (int)v)
        );
        s = Card("Запуск");
        Row(
            s,
            "Скрывать панель после запуска ярлыка",
            Check(Cfg.HideAfterLaunch, v => Cfg.HideAfterLaunch = v),
            "Не касается режима «Поверх окон»"
        );
        Row(s, "Запускать EdgeDock вместе с Windows", Check(Autostart.On, v => Autostart.On = v));
        page.Children.Add(
            Line(Btn("Папка программы", () => App.OpenFolder(Store.Root)), Btn("Закрыть EdgeDock", App.Quit))
        );
    }

    void PageGame()
    {
        var s = Card("Игровой режим");
        Row(s, "Скрывать панели во время игры", Check(Cfg.GameMode, v =>
            {
                Cfg.GameMode = v;
                Mgr.Rest();
                Draw();
            }), "Панель вернётся после выхода; горячие клавиши продолжают работать");
        Row(
            s,
            "Передавать панели управление в игре",
            Check(Cfg.FocusInGame, v => Cfg.FocusInGame = v),
            "Освобождает мышь при открытии по клавише. Выключите, если игра сворачивается"
        );
        s.Children.Add(Note(Mgr.InGame ? $"Сейчас: активен ({Mgr.GameName})" : "Сейчас: не активен"));
        var last = Mgr.LastBlock;
        if (last is { } b)
            s.Children.Add(Note($"В {b.At:HH:mm:ss} панель не открылась у края: {b.Name}"));
        var proc = Mgr.InGame && Mgr.GameProcess.Length > 0 ? Mgr.GameProcess : last?.Process ?? "";
        if (proc.Length > 0)
            s.Children.Add(Line(Btn($"«{proc}» не игра", () =>
                    {
                        Mgr.NotGame(proc);
                        Draw();
                    })));
        s = Card("Исключения");
        s.Children.Add(Note("Имена процессов без .exe, по одному в строке."));
        TextBox Box(List<string> l)
        {
            var t = new TextBox
            {
                Text = string.Join("\n", l),
                AcceptsReturn = true,
                Height = 130,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top,
            };
            t.TextChanged += (_, _) =>
            {
                l.Clear();
                l.AddRange(t.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));
                App.SaveSoon();
            };
            return t;
        }
        s.Children.Add(new TextBlock { Text = "Всегда считать игрой", Margin = new(0, 6, 0, 6) });
        s.Children.Add(Box(Cfg.AlwaysGame));
        s.Children.Add(new TextBlock { Text = "Никогда не считать игрой", Margin = new(0, 14, 0, 6) });
        s.Children.Add(Box(Cfg.NeverGame));
        s.Children.Add(Line(Btn("Вернуть стандартный список", () =>
                {
                    Cfg.NeverGame.Clear();
                    Cfg.NeverGame.AddRange(AppConfig.DefaultNever);
                    App.SaveSoon();
                    Draw();
                })));
    }

    void PageKeys()
    {
        var s = Card("Глобальные клавиши");
        s.Children.Add(Note("Щёлкните поле и нажмите сочетание. Delete очищает, Esc отменяет."));
        foreach (var p in Cfg.Panels.Where(p => p.Enabled))
            Row(s, $"Панель «{p.Name}»", KeyBox(p.Hotkey, v => p.Hotkey = v));
        Row(s, "Последняя открытая панель", KeyBox(Cfg.HotkeyLast, v => Cfg.HotkeyLast = v));
        Row(s, "Настройки", KeyBox(Cfg.HotkeySettings, v => Cfg.HotkeySettings = v));
        Row(s, "Скрыть или вернуть панели", KeyBox(Cfg.HotkeyPause, v => Cfg.HotkeyPause = v));
        if (Mgr.HotkeyErrors.Count > 0)
        {
            var t = Note("Не удалось назначить, сочетание занято: " + string.Join("; ", Mgr.HotkeyErrors));
            t.Foreground = Ui.B("#FFB46B");
            s.Children.Add(t);
        }
        s = Card("На открытой панели");
        foreach (
            var (k, d) in new[]
            {
                ("↑ ↓", "выбор ярлыка"),
                ("Enter", "запуск"),
                ("← → Tab", "другая панель"),
                ("Буквы", "поиск по названию"),
                ("Esc", "закрыть"),
                ("Ctrl + колесо", "другая панель"),
            }
        )
            Row(s, d, new TextBlock { Text = k, Foreground = R("Dim") });
    }

    void PagePresets()
    {
        var s = Card("Сохранить текущее состояние");
        var name = new TextBox
        {
            Text = "Мой пресет",
            Width = 262,
            MaxLength = 60,
        };
        Row(s, "Название", name);
        var ic = new CheckBox { IsChecked = true };
        var pn = new CheckBox { IsChecked = true };
        var ds = new CheckBox { IsChecked = true };
        Row(s, "Иконки и их порядок", ic);
        Row(s, "Панели, режимы и клавиши", pn);
        Row(s, "Дизайн", ds);
        s.Children.Add(
            Line(
                Btn(
                    "Сохранить пресет",
                    () =>
                    {
                        bool a = ic.IsChecked == true,
                            b = pn.IsChecked == true,
                            c = ds.IsChecked == true;
                        if (!a && !b && !c || name.Text.Trim().Length == 0)
                            return;
                        if (
                            Presets.List().Any(p => p.Name.Equals(name.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                            && !Dialogs.Confirm(
                                "Заменить пресет?",
                                $"Пресет «{name.Text.Trim()}» уже есть.",
                                "Заменить"
                            )
                        )
                            return;
                        Safe(() => Presets.Save(name.Text.Trim(), a, b, c));
                        Draw();
                    },
                    true
                ),
                Btn("Импорт…", () =>
                {
                    var f = new Microsoft.Win32.OpenFileDialog { Filter = "Пресет EdgeDock|*" + Presets.Ext };
                    if (f.ShowDialog(this) == true)
                    {
                        Safe(() => Presets.Import(f.FileName));
                        Draw();
                    }
                })
            )
        );
        s = Card("Сохранённые пресеты");
        var l = Presets.List();
        if (l.Count == 0)
            s.Children.Add(Note("Пока нет сохранённых пресетов."));
        foreach (var p in l)
            Row(s, p.Name, Line(Btn("Применить", () =>
                    {
                        if (
                            p.Icons
                            && !Dialogs.Confirm(
                                "Применить пресет?",
                                "Ярлыки на панелях будут заменены. Текущие сохранятся в папке «Данные\\Резервные копии».",
                                "Применить"
                            )
                        )
                            return;
                        Safe(() => Presets.Apply(p));
                        Mgr.Reload();
                        Draw();
                    }), Btn("Экспорт…", () =>
                    {
                        var f = new Microsoft.Win32.SaveFileDialog
                        {
                            FileName = p.Name + Presets.Ext,
                            Filter = "Пресет EdgeDock|*" + Presets.Ext,
                        };
                        if (f.ShowDialog(this) == true)
                            Safe(() => File.Copy(p.File, f.FileName, true));
                    }), Btn("Удалить", () =>
                    {
                        if (Dialogs.Confirm("Удалить пресет?", $"Пресет «{p.Name}» будет удалён.", "Удалить"))
                        {
                            Safe(() => File.Delete(p.File));
                            Draw();
                        }
                    })), p.Describe());
    }

    static void Safe(Action a)
    {
        try
        {
            a();
        }
        catch (Exception ex)
        {
            Store.Log(ex);
            App.Notify("Не получилось", ex.Message);
        }
    }
}
