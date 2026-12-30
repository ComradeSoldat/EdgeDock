using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace EdgeDock;

public class DockItem
{
    public string Path;
    public string Name;
    public ItemPref Pref;
    public ImageSource Icon;
    public event Action IconChanged;
    public double Shift; // смещение при перестановке, в шагах
    public double Pulse; // анимация запуска, 1..0
    public string Target = "";

    public void SetIcon(ImageSource s)
    {
        Icon = s;
        IconChanged?.Invoke();
    }
}

/// <summary>Ярлыки одной панели: папка, порядок, слежение за изменениями.</summary>
public class ItemSource : IDisposable
{
    static readonly string[] Ext = { ".lnk", ".url", ".exe", ".bat", ".cmd", ".appref-ms" };
    public readonly PanelConfig Panel;
    public List<DockItem> Items = new();
    public event Action Changed;
    FileSystemWatcher watcher;
    readonly System.Windows.Threading.DispatcherTimer debounce;

    public ItemSource(PanelConfig p)
    {
        Panel = p;
        debounce = new() { Interval = TimeSpan.FromMilliseconds(300) };
        debounce.Tick += (_, _) =>
        {
            debounce.Stop();
            Scan();
        };
        Scan();
        Watch();
    }

    void Watch()
    {
        try
        {
            Directory.CreateDirectory(Panel.FolderPath);
            watcher = new FileSystemWatcher(Panel.FolderPath) { EnableRaisingEvents = true };
            FileSystemEventHandler h = (_, _) =>
                debounce.Dispatcher.BeginInvoke(() =>
                {
                    debounce.Stop();
                    debounce.Start();
                });
            watcher.Created += h;
            watcher.Deleted += h;
            watcher.Changed += h;
            watcher.Renamed += (s, e) => h(s, e);
        }
        catch (Exception ex)
        {
            Store.Log(ex);
        }
    }

    public void Scan()
    {
        var files = new List<string>();
        try
        {
            files = Directory
                .EnumerateFiles(Panel.FolderPath)
                .Where(f => Ext.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();
        }
        catch (Exception ex)
        {
            Store.Log(ex);
        }
        var byName = files.ToDictionary(Path.GetFileName, f => f, StringComparer.OrdinalIgnoreCase);
        var prefs = Panel
            .Items.Where(i => i.File != null && byName.ContainsKey(i.File))
            .DistinctBy(i => i.File.ToLowerInvariant())
            .ToList();
        var known = prefs.Select(p => p.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        prefs.AddRange(
            byName
                .Keys.Where(k => !known.Contains(k))
                .OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase)
                .Select(k => new ItemPref { File = k })
        );
        Panel.Items = prefs;
        var old = Items.ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
        Items = prefs
            .Select(p =>
            {
                var path = byName[p.File];
                var it = old.TryGetValue(path, out var o) ? o : new DockItem { Path = path };
                it.Name = Clean(Path.GetFileNameWithoutExtension(path));
                it.Pref = p;
                IconLoader.Request(it);
                return it;
            })
            .ToList();
        Changed?.Invoke();
    }

    static string Clean(string s)
    {
        foreach (var x in new[] { " — ярлык", " - ярлык", " – ярлык", " - Shortcut", " – Shortcut" })
            if (s.EndsWith(x, StringComparison.OrdinalIgnoreCase))
                return s[..^x.Length];
        return s;
    }

    public void CommitOrder()
    {
        Panel.Items = Items.Select(i => i.Pref).ToList();
        App.SaveSoon();
        Changed?.Invoke();
    }

    public void Add(IEnumerable<string> paths)
    {
        foreach (var p in paths)
            try
            {
                var ext = Path.GetExtension(p).ToLowerInvariant();
                bool copy = ext is ".lnk" or ".url" or ".appref-ms";
                var name = Directory.Exists(p)
                    ? Path.GetFileName(p.TrimEnd('\\'))
                    : Path.GetFileNameWithoutExtension(p);
                if (string.IsNullOrEmpty(name))
                    name = "Диск " + p[..1];
                if (string.Equals(Path.GetDirectoryName(p), Panel.FolderPath, StringComparison.OrdinalIgnoreCase))
                    continue;
                var dst = Path.Combine(Panel.FolderPath, name + (copy ? ext : ".lnk"));
                for (int i = 2; File.Exists(dst); i++)
                    dst = Path.Combine(Panel.FolderPath, $"{name} ({i}){(copy ? ext : ".lnk")}");
                if (copy)
                    File.Copy(p, dst);
                else
                    Native.CreateLink(dst, p);
            }
            catch (Exception ex)
            {
                Store.Log(ex);
                App.Notify("Не удалось добавить ярлык", ex.Message);
            }
        Scan();
        App.SaveSoon();
    }

    public void Remove(DockItem i)
    {
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                i.Path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin
            );
        }
        catch (Exception ex)
        {
            Store.Log(ex);
            App.Notify("Не удалось убрать ярлык", ex.Message);
        }
        Scan();
        App.SaveSoon();
    }

    public void Rename(DockItem i, string name)
    {
        name = string.Join("_", name.Trim().Split(Path.GetInvalidFileNameChars())).TrimEnd('.', ' ');
        if (name.Length == 0 || name == i.Name)
            return;
        try
        {
            var dst = Path.Combine(Panel.FolderPath, name + Path.GetExtension(i.Path));
            File.Move(i.Path, dst);
            i.Pref.File = Path.GetFileName(dst);
            i.Path = dst;
            Scan();
            App.SaveSoon();
        }
        catch (Exception ex)
        {
            App.Notify("Не удалось переименовать", ex.Message);
        }
    }

    public void SetIcon(DockItem i, string file)
    {
        try
        {
            if (file == null)
                i.Pref.Icon = null;
            else
            {
                var name = Guid.NewGuid().ToString("N")[..12] + Path.GetExtension(file).ToLowerInvariant();
                File.Copy(file, Path.Combine(Store.IconsDir, name));
                i.Pref.Icon = name;
            }
            IconLoader.Request(i);
            App.SaveSoon();
        }
        catch (Exception ex)
        {
            App.Notify("Не удалось сменить иконку", ex.Message);
        }
    }

    public void Dispose()
    {
        watcher?.Dispose();
        debounce.Stop();
    }
}

public static class IconLoader
{
    const int Size = 192;
    static readonly BlockingCollection<(DockItem item, string path, string custom)> queue = new();

    static IconLoader()
    {
        var t = new Thread(() =>
        {
            foreach (var (item, path, custom) in queue.GetConsumingEnumerable())
                try
                {
                    var target =
                        Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                            ? Native.ReadLink(path).target
                        : path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? path
                        : "";
                    var img = Load(path, custom);
                    Application.Current?.Dispatcher.BeginInvoke(() =>
                    {
                        item.Target = target;
                        if (img != null)
                            item.SetIcon(img);
                    });
                }
                catch (Exception ex)
                {
                    Store.Log(ex);
                }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
        };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    public static void Request(DockItem i) => queue.Add((i, i.Path, i.Pref.Icon));

    static BitmapSource Load(string path, string custom)
    {
        var c = string.IsNullOrEmpty(custom) ? null : Path.Combine(Store.IconsDir, Path.GetFileName(custom));
        if (c != null && !File.Exists(c))
            c = null;
        var key = $"{path}|{File.GetLastWriteTimeUtc(path).Ticks}|{c}|v1";
        var cache = Path.Combine(
            Store.CacheDir,
            Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))) + ".png"
        );
        if (File.Exists(cache))
            try
            {
                return Decode(cache);
            }
            catch { }
        BitmapSource b = null;
        if (c != null)
            b = Try(() => FromFile(c, 0));
        if (b == null)
            b = Extract(path);
        if (b == null)
            return null;
        b = Trim(b);
        b.Freeze();
        try
        {
            using var fs = File.Create(cache);
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(b));
            e.Save(fs);
        }
        catch { }
        return b;
    }

    static BitmapSource Try(Func<BitmapSource> f)
    {
        try
        {
            return f();
        }
        catch
        {
            return null;
        }
    }

    static BitmapSource Extract(string path)
    {
        BitmapSource b = null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".lnk")
        {
            var (target, icon, idx) = Native.ReadLink(path);
            if (icon.Length > 0 && File.Exists(icon))
                b = Try(() => FromFile(icon, idx));
            if (b == null && File.Exists(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                b = Try(() => FromFile(target, 0));
            if (b == null && target.Length > 0)
                b = Try(() => Shell(target));
        }
        else if (ext == ".url")
        {
            var sb = new StringBuilder(1024);
            Native.GetPrivateProfileString("InternetShortcut", "IconFile", "", sb, 1024, path);
            var f = sb.ToString();
            Native.GetPrivateProfileString("InternetShortcut", "IconIndex", "0", sb, 1024, path);
            int.TryParse(sb.ToString(), out int idx);
            if (File.Exists(f))
                b = Try(() => FromFile(f, idx));
        }
        else if (ext == ".exe")
            b = Try(() => FromFile(path, 0));
        return b ?? Try(() => Shell(path));
    }

    static BitmapSource FromFile(string f, int idx)
    {
        var ext = Path.GetExtension(f).ToLowerInvariant();
        if (ext is ".exe" or ".dll" or ".ico" or ".icl" or ".cpl" or ".mun")
        {
            var h = new IntPtr[1];
            if (Native.PrivateExtractIcons(f, idx, Size, Size, h, new int[1], 1, 0) > 0 && h[0] != IntPtr.Zero)
                try
                {
                    return Imaging.CreateBitmapSourceFromHIcon(
                        h[0],
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromEmptyOptions()
                    );
                }
                finally
                {
                    Native.DestroyIcon(h[0]);
                }
            if (ext != ".ico")
                return null;
        }
        using var fs = File.OpenRead(f);
        var fr = BitmapDecoder
            .Create(fs, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.OrderByDescending(x => x.PixelWidth)
            .First();
        double k = Math.Min(1, (double)Size / Math.Max(fr.PixelWidth, fr.PixelHeight));
        return k < 1 ? new TransformedBitmap(fr, new ScaleTransform(k, k)) : fr;
    }

    static BitmapSource Shell(string path)
    {
        if (
            Native.SHCreateItemFromParsingName(
                path,
                IntPtr.Zero,
                typeof(Native.IShellItemImageFactory).GUID,
                out var fac
            ) != 0
        )
            return null;
        if (fac.GetImage(new Native.SIZE { cx = Size, cy = Size }, 0x4, out var hb) != 0)
            return null;
        try
        {
            using var bmp = System.Drawing.Image.FromHbitmap(hb);
            var r = new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height);
            var d = bmp.LockBits(r, System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
            try
            {
                return BitmapSource.Create(
                    bmp.Width,
                    bmp.Height,
                    96,
                    96,
                    bmp.PixelFormat == System.Drawing.Imaging.PixelFormat.Format32bppRgb
                        ? PixelFormats.Pbgra32
                        : PixelFormats.Bgr32,
                    null,
                    d.Scan0,
                    d.Stride * bmp.Height,
                    d.Stride
                );
            }
            finally
            {
                bmp.UnlockBits(d);
            }
        }
        finally
        {
            Native.DeleteObject(hb);
        }
    }

    /// <summary>Срезает прозрачные поля, чтобы иконки были одного визуального размера.</summary>
    static BitmapSource Trim(BitmapSource src)
    {
        var b = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
        int w = b.PixelWidth,
            h = b.PixelHeight,
            st = w * 4;
        var px = new byte[st * h];
        b.CopyPixels(px, st, 0);
        int l = w,
            t = h,
            r = -1,
            bt = -1;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            if (px[y * st + x * 4 + 3] > 12)
            {
                if (x < l)
                    l = x;
                if (x > r)
                    r = x;
                if (y < t)
                    t = y;
                if (y > bt)
                    bt = y;
            }
        if (r < 0)
            return b;
        int side = Math.Max(r - l, bt - t) + 1;
        if (side >= Math.Max(w, h) * 0.94)
            return b;
        l = Math.Clamp((l + r + 1 - side) / 2, 0, Math.Max(0, w - side));
        t = Math.Clamp((t + bt + 1 - side) / 2, 0, Math.Max(0, h - side));
        return new CroppedBitmap(b, new Int32Rect(l, t, Math.Min(side, w - l), Math.Min(side, h - t)));
    }

    static BitmapImage Decode(string f)
    {
        var i = new BitmapImage();
        i.BeginInit();
        i.CacheOption = BitmapCacheOption.OnLoad;
        i.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        i.UriSource = new Uri(f);
        i.EndInit();
        i.Freeze();
        return i;
    }
}
