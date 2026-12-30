using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace EdgeDock;

/// <summary>Пресет — один файл .edgedock (zip): настройки, ярлыки и свои иконки.</summary>
public class PresetInfo
{
    public string Name { get; set; }
    public bool Icons { get; set; }
    public bool Panels { get; set; }
    public bool Design { get; set; }
    public DockLayout Layout { get; set; }
    public DockSide? Side { get; set; }
    public double VerticalPos { get; set; } = 50;
    public List<PanelConfig> Data { get; set; } = new();

    [System.Text.Json.Serialization.JsonIgnore]
    public string File;

    public string Describe() =>
        string.Join(
            ", ",
            new[]
            {
                Icons ? "иконки и порядок" : null,
                Panels ? "панели и режимы" : null,
                Design ? "дизайн" : null,
            }.Where(x => x != null)
        );
}

public static class Presets
{
    public const string Ext = ".edgedock";

    public static List<PresetInfo> List()
    {
        var l = new List<PresetInfo>();
        foreach (var f in Directory.EnumerateFiles(Store.PresetsDir, "*" + Ext).OrderBy(x => x))
            try
            {
                l.Add(ReadInfo(f));
            }
            catch (Exception ex)
            {
                Store.Log(ex);
            }
        return l;
    }

    static PresetInfo ReadInfo(string f)
    {
        using var z = ZipFile.OpenRead(f);
        using var s = (z.GetEntry("preset.json") ?? throw new InvalidDataException("Это не пресет EdgeDock")).Open();
        var p = JsonSerializer.Deserialize<PresetInfo>(s, Store.Json);
        if (
            p?.Data is not { Count: >= 1 and <= AppConfig.MaxPanels }
            || p.Data.Any(x => x?.Style == null || x.Items == null)
        )
            throw new InvalidDataException("Пресет повреждён");
        p.File = f;
        return p;
    }

    public static void Save(string name, bool icons, bool panels, bool design)
    {
        var safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim();
        if (safe.Length == 0)
            safe = "Пресет";
        var c = Store.Cfg;
        var info = new PresetInfo
        {
            Name = name,
            Icons = icons,
            Panels = panels,
            Design = design,
            Layout = c.Layout,
            Side = c.Side,
            VerticalPos = c.VerticalPos,
            Data = c.Panels,
        };
        var dst = Path.Combine(Store.PresetsDir, safe + Ext);
        var tmp = dst + ".tmp";
        File.Delete(tmp);
        using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            using (var s = z.CreateEntry("preset.json").Open())
                JsonSerializer.Serialize(s, info, Store.Json);
            var done = new HashSet<string>();
            if (icons)
                for (int i = 0; i < c.Panels.Count; i++)
                {
                    foreach (var it in c.Panels[i].Items)
                    {
                        var f = Path.Combine(c.Panels[i].FolderPath, it.File);
                        if (File.Exists(f))
                            z.CreateEntryFromFile(f, $"links/{i}/{it.File}");
                        var ic = it.Icon == null ? null : Path.Combine(Store.IconsDir, it.Icon);
                        if (ic != null && File.Exists(ic) && done.Add(it.Icon))
                            z.CreateEntryFromFile(ic, $"icons/{it.Icon}");
                    }
                }
        }
        File.Move(tmp, dst, true);
    }

    public static void Apply(PresetInfo p)
    {
        var c = Store.Cfg;
        if (p.Icons || p.Panels)
            while (c.Panels.Count < p.Data.Count)
            {
                var s = p.Data[c.Panels.Count];
                var a = c.AddPanel(s, s.Name);
                a.Glyph = s.Glyph;
                a.Enabled = s.Enabled;
                a.IsGames = s.IsGames;
            }
        int count = Math.Min(c.Panels.Count, p.Data.Count);
        if (p.Icons)
        {
            // Сначала распаковка во временную папку, потом замена; прежние ярлыки уходят в резервную копию
            var tmp = Path.Combine(Store.Data, "tmp_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                using (var z = ZipFile.OpenRead(p.File))
                    z.ExtractToDirectory(tmp); // проверяет выход за пределы папки
                var bak = Path.Combine(Store.BackupDir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
                for (int i = 0; i < count; i++)
                {
                    var dir = c.Panels[i].FolderPath;
                    Directory.CreateDirectory(dir);
                    var b = Path.Combine(bak, $"{i + 1}");
                    Directory.CreateDirectory(b);
                    foreach (var it in c.Panels[i].Items)
                    {
                        var f = Path.Combine(dir, it.File);
                        if (File.Exists(f))
                            File.Move(f, Path.Combine(b, it.File), true);
                    }
                    var src = Path.Combine(tmp, "links", i.ToString());
                    if (Directory.Exists(src))
                        foreach (var f in Directory.GetFiles(src))
                            File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), true);
                    c.Panels[i].Items = p.Data[i].Items;
                }
                var ic = Path.Combine(tmp, "icons");
                if (Directory.Exists(ic))
                    foreach (var f in Directory.GetFiles(ic))
                        File.Copy(f, Path.Combine(Store.IconsDir, Path.GetFileName(f)), true);
            }
            finally
            {
                try
                {
                    Directory.Delete(tmp, true);
                }
                catch { }
            }
        }
        for (int i = 0; i < count; i++)
        {
            var d = c.Panels[i];
            var s = p.Data[i];
            if (p.Panels)
            {
                d.Name = s.Name;
                d.Glyph = s.Glyph;
                d.Enabled = s.Enabled;
                d.IsGames = s.IsGames;
                d.Mode = s.Mode;
                d.Hotkey = s.Hotkey;
            }
            if (p.Design)
                d.Style = s.Style.Clone();
        }
        if (p.Panels)
            for (int i = count; i < c.Panels.Count; i++)
                c.Panels[i].Enabled = false; // лишние панели выключаем, но не удаляем
        if (p.Panels)
        {
            c.Layout = p.Layout;
            c.Side = p.Side ?? c.Side;
            c.VerticalPos = p.VerticalPos;
        }
        c.Normalize();
        Store.Save();
    }

    public static void Import(string f)
    {
        ReadInfo(f);
        var dst = Path.Combine(Store.PresetsDir, Path.GetFileNameWithoutExtension(f) + Ext);
        for (int i = 2; File.Exists(dst); i++)
            dst = Path.Combine(Store.PresetsDir, $"{Path.GetFileNameWithoutExtension(f)} ({i}){Ext}");
        File.Copy(f, dst);
    }
}
