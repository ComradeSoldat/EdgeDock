using System;
using System.Collections.Generic;
using System.Linq;

namespace EdgeDock;

/// <summary>Подключённые экраны и тот, на котором живёт панель.</summary>
public static class Displays
{
    public record Info(string Id, string Name, bool Primary, IntPtr Handle);

    static IntPtr current;
    static string seen = "";

    static string Layout() =>
        string.Join(
            ";",
            Native.Monitors().Select(m => $"{m.Handle} {m.Bounds.L} {m.Bounds.T} {m.Bounds.R} {m.Bounds.B} {m.Primary}")
        );

    /// <summary>Вызывается только при полной перестройке панелей.</summary>
    public static void Accept()
    {
        seen = Layout();
        Refresh();
    }

    /// <summary>Изменился ли состав экранов с последней расстановки: уведомление системы иногда теряется.</summary>
    public static bool Changed()
    {
        var now = Layout();
        return now.Length > 0 && now != seen;
    }

    public static List<Info> All()
    {
        var mons = Native.Monitors();
        var main = mons.FirstOrDefault(m => m.Primary).Bounds;
        var l = new List<Info>();
        int n = 0;
        foreach (var s in mons)
        {
            n++;
            var b = s.Bounds;
            var digits = new string(s.Device.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
            string where =
                s.Primary ? "основной"
                : b.L >= main.R ? "справа"
                : b.R <= main.L ? "слева"
                : b.T >= main.B ? "снизу"
                : b.B <= main.T ? "сверху"
                : "дополнительный";
            l.Add(
                new(
                    Native.MonitorId(s.Device),
                    $"Экран {(digits.Length > 0 ? digits : n)}, {where}, {b.W}×{b.H}",
                    s.Primary,
                    s.Handle
                )
            );
        }
        return l;
    }

    /// <summary>Выбранный экран; если он отключён, временно основной.</summary>
    public static Info Chosen(List<Info> all) =>
        all.FirstOrDefault(d => Store.Cfg.Display.Length > 0 && d.Id == Store.Cfg.Display)
        ?? all.FirstOrDefault(d => d.Primary);

    public static void Refresh()
    {
        var a = All();
        current = Chosen(a)?.Handle ?? IntPtr.Zero;
    }

    public static Native.MONITORINFO Current(out IntPtr handle)
    {
        if (!Native.TryInfo(current, out var i))
        {
            Refresh();
            if (!Native.TryInfo(current, out i))
            {
                current = Native.MonitorFromPoint(new Native.POINT(), 1);
                i = Native.InfoOf(current);
            }
        }
        handle = current;
        return i;
    }

    /// <summary>Есть ли вплотную к краю другой экран: курсор тогда не упирается в границу.</summary>
    public static bool HasNeighbour(Native.RECT r, bool left) =>
        Native
            .Monitors()
            .Any(s =>
                (left ? Math.Abs(s.Bounds.R - r.L) < 4 : Math.Abs(s.Bounds.L - r.R) < 4)
                && s.Bounds.T < r.B
                && s.Bounds.B > r.T
            );
}
