using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Text;
using System.Text.Json;

namespace AmberToolbox.Core;

public static class Reports
{
    public static readonly string[] Formats = ["html", "pdf", "json", "md", "txt", "csv"];
    private sealed record Line(string Text, int Level = 0);
    public static string Severity(string level) => level switch { "high" => "优先处理", "warning" => "需检查", _ => "留意" };
    private static IEnumerable<Line> Lines(HealthCheck check)
    {
        var data = check.Hardware;
        yield return new("AmberToolbox   /   电脑体检报告", 1);
        yield return new($"{data.CapturedAt:yyyy-MM-dd HH:mm:ss zzz}   ·   v{data.Version}   ·   {check.Status}   ·   最近 {check.Events.Days} 天");
        yield return new($"发现 {check.Findings.Length} 项需要关注的情况", 2);
        yield return new("此报告来自硬件接口与日志快照。未执行压力测试。未出现警报不能证明部件正常。");
        foreach (var f in check.Findings)
        {
            yield return new($"[{Severity(f.Level)}]   {f.Title}", 3);
            yield return new(f.Evidence);
            yield return new(f.Action);
        }
        yield return new("传感器快照", 2);
        if (check.Sensors == null) yield return new("传感器不可用");
        else foreach (var (key, value) in check.Sensors.Values)
        {
            var m = Telemetry.Metrics[key];
            yield return new(m.Label + "    " + (value == null ? "未提供" : value + " " + m.Unit));
        }
        yield return new("系统事件记录", 2);
        yield return new($"匹配事件 {check.Events.Items.Length} 条    {check.Events.Status}    {check.Events.Message}");
        foreach (var evt in check.Events.Items)
            yield return new($"{evt.At:yyyy-MM-dd HH:mm:ss}    {evt.Provider} / {evt.Id}" + (evt.Port == null ? "" : $"    RaidPort{evt.Port}"));
        foreach (var (key, section) in data.Sections.OrderBy(p => p.Key == "drivers" ? 2 : p.Key == "peripherals" ? 1 : 0))
        {
            var module = Catalog.Get(key);
            yield return new($"{module.Title}    ·    {section.Items.Length} 组", 2);
            if (section.Message != null) yield return new(section.Message);
            foreach (var item in section.Items)
            {
                yield return new(item.Name, 3);
                yield return new(string.Join("     ", module.Fields.Select(f => f.Label + "  " + module.Display(item, f.Key))));
            }
        }
    }

    private static string Csv(string str)
    {
        string value = str.TrimStart();
        if (value.Length > 0 && "=+-@".Contains(value[0])) str = "'" + str;
        return "\"" + str.Replace("\"", "\"\"") + "\"";
    }
    public static string Render(HealthCheck check, string format)
    {
        if (format == "json") return Inventory.Json(check);
        var lines = Lines(check);
        if (format == "csv") return "level,text\r\n" + string.Join("\r\n", lines.Select(l => l.Level + "," + Csv(l.Text)));
        if (format == "txt") return string.Join("\n", lines.Select(l => (l.Level > 0 ? "\n" : "") + l.Text));
        if (format == "md") return string.Join("\n\n", lines.Select(l => (l.Level == 0 ? "" : new string('#', l.Level) + " ") +
            WebUtility.HtmlEncode(l.Text).Replace("[", @"\[").Replace("]", @"\]").Replace("\u0060", "&#96;")));
        if (format != "html") throw new ArgumentException("不支持的报告格式。");
        const string head = """
            <!doctype html><html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline'">
            <title>AmberToolbox · 电脑体检</title><style>
            body{margin:0;background:#edf1f6;font:15px/1.65 system-ui,'Microsoft YaHei',sans-serif;color:#213049}
            main{max-width:920px;margin:24px auto;background:white;padding:30px 5%;border-top:5px solid #fdad2f;overflow-wrap:anywhere}
            h1{margin:0;font-size:26px}h2{font-size:19px;margin:26px 0 12px;border-bottom:1px solid #cad5e2;padding-bottom:6px}
            h3{margin:15px 0 3px;color:#21656c;font-size:16px}p{margin:3px 0;white-space:pre-wrap}h3:first-of-type{color:#955009}
            summary{cursor:pointer;font-size:18px;color:#174351;font-weight:600}details{background:#f1f6fa;padding:14px 18px;margin:12px 0}
            summary::after{content:"   展开明细";font-size:13px;color:#5b6d7e}details[open]>summary::after{content:"   收起明细"}
            @media print{body{background:white}main{margin:0;padding:0}h2,h3{break-after:avoid}p{break-inside:avoid}}
            </style></head><body><main>
            """;
        var html = new StringBuilder(head);
        bool collapsed = false;
        foreach (var line in lines)
        {
            if (line.Level == 2 && collapsed) { html.AppendLine("</details>"); collapsed = false; }
            string text = WebUtility.HtmlEncode(line.Text);
            if (line.Level == 2 && (line.Text.StartsWith("设备驱动    ·", StringComparison.Ordinal)
                || line.Text.StartsWith("外设清单    ·", StringComparison.Ordinal)))
            {
                html.AppendLine($"<details><summary>{text}</summary>");
                collapsed = true;
                continue;
            }
            string tag = line.Level == 0 ? "p" : "h" + line.Level;
            html.AppendLine($"<{tag}>{text}</{tag}>");
        }
        if (collapsed) html.AppendLine("</details>");
        return html.Append("</main></body></html>").ToString();
    }
    public static void Export(HealthCheck check, string format, string path)
    {
        if (format != "pdf") { Inventory.SaveNew(path, Render(check, format)); return; }
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        Pdf(file, Lines(check));
    }

    // Use the installed Windows fonts and stream one raster page at a time.
    private static void Pdf(Stream file, IEnumerable<Line> lines)
    {
        using var page = new Bitmap(1240, 1754, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(page);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var normal = new Font("Microsoft YaHei UI", 21, FontStyle.Regular, GraphicsUnit.Pixel);
        using var title = new Font("Microsoft YaHei UI", 34, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sub = new Font("Microsoft YaHei UI", 24, FontStyle.Bold, GraphicsUnit.Pixel);
        using var ink = new SolidBrush(Color.FromArgb(27, 45, 70));
        using var green = new SolidBrush(Color.FromArgb(14, 104, 95));
        var offsets = new SortedDictionary<int, long>();
        var pages = new List<int>();
        void Put(string s) => file.Write(Encoding.ASCII.GetBytes(s));
        void Obj(int id) { offsets[id] = file.Position; Put($"{id} 0 obj\n"); }
        int y = 0;
        void Begin() { g.Clear(Color.White); g.FillRectangle(Brushes.Orange, 68, 46, 1104, 6); y = 84; }
        void Flush()
        {
            int id = 3 + pages.Count * 3;
            pages.Add(id);
            g.DrawString($"AmberToolbox   /   {pages.Count}", normal, Brushes.Gray, 68, 1676);
            using var jpg = new MemoryStream();
            page.Save(jpg, ImageFormat.Jpeg);
            Obj(id); Put($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /I {id + 1} 0 R >> >> /Contents {id + 2} 0 R >>\nendobj\n");
            Obj(id + 1); Put($"<< /Type /XObject /Subtype /Image /Width 1240 /Height 1754 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpg.Length} >>\nstream\n");
            jpg.Position = 0; jpg.CopyTo(file); Put("\nendstream\nendobj\n");
            const string paint = "q 595 0 0 842 0 0 cm /I Do Q\n";
            Obj(id + 2); Put($"<< /Length {paint.Length} >>\nstream\n{paint}endstream\nendobj\n");
        }
        Put("%PDF-1.4\n"); Begin();
        foreach (var l in lines)
        {
            var font = l.Level == 1 ? title : l.Level > 0 ? sub : normal;
            int h = (int)Math.Ceiling(g.MeasureString(l.Text, font, 1100).Height) + 8;
            if (y + h + (l.Level > 0 ? 75 : 0) > 1640) { Flush(); Begin(); }
            if (l.Level > 0) y += 14;
            g.DrawString(l.Text, font, l.Level > 1 ? green : ink, new RectangleF(68, y, 1100, h)); y += h;
        }
        Flush();
        Obj(1); Put("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Obj(2); Put($"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ", pages.Select(i => i + " 0 R"))}] >>\nendobj\n");
        long start = file.Position;
        Put($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets.Values) Put($"{offset:0000000000} 00000 n \n");
        Put($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
    }
}
