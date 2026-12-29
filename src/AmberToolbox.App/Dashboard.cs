using AmberToolbox.Core;
using System.ComponentModel;
using System.Text.RegularExpressions;

namespace AmberToolbox.App;

public record MenuItem(string Key, string Label, string Shape, int Gap = 0)
{
    public string Number => Key switch
    {
        "home" => "01",
        "check" => "02",
        "live" => "03",
        "hardware" => "04",
        "smart" => "05",
        "devices" => "06",
        "extra" => "07",
        "bench" => "08",
        "tools" => "09",
        "history" => "10",
        _ => "11"
    };
    public string Caption => Key switch
    {
        "home" => "OVERVIEW",
        "check" => "DIAGNOSTICS",
        "live" => "MONITOR",
        "hardware" => "INVENTORY",
        "smart" => "STORAGE",
        "devices" => "DEVICES",
        "extra" => "PLATFORM",
        "bench" => "BENCHMARK",
        "tools" => "PERIPHERALS",
        "history" => "HISTORY",
        "options" => "SETTINGS",
        "storage" => "SSD / HDD",
        "memory" => "RAM",
        "board" => "MAINBOARD",
        "system" => "OS",
        _ => Key.ToUpperInvariant()
    };
}
public record Card(MenuItem Link, string Title, string Subtitle, string Ink, string Tint);
public record Fact(string Key, string Value);
public record Detail(string Name, string Shape, string Index, Fact[] Fields);

public class Dashboard : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    public Snapshot? Current { get; private set; }
    public bool Busy { get; private set; }
    public bool CanScan => !Busy;
    public bool CanSave => !Busy && Current != null;
    public string Version => "v" + Inventory.Version;
    public string Timestamp => Busy ? "正在读取本机硬件…" : Current == null ? "等待扫描" :
        $"上次扫描   {Current.CapturedAt:HH:mm:ss}     ·     用时 {Current.ElapsedMs / 1000d:0.00} 秒";
    public string ScanText => Busy ? "扫描中" : "重新扫描";
    public MenuItem[] Menu { get; } =
    [
        new("home", "硬件概览", "M2,2 H9 V9 H2 Z M15,2 H22 V9 H15 Z M2,15 H9 V22 H2 Z M15,15 H22 V22 H15 Z"),
        new("devices", "设备异常", "M12,2 L23,21 H1 Z M12,9 V14 M12,17 L12,17.2"),
        new("cpu","处理器","M5,5 H19 V19 H5 Z M9,9 H15 V15 H9 Z M8,2 V5 M12,2 V5 M16,2 V5 M8,19 V22 M12,19 V22 M16,19 V22 M2,8 H5 M2,12 H5 M2,16 H5 M19,8 H22 M19,12 H22 M19,16 H22",18),
        new("gpu","显卡","M1,3 H4 V20 M4,6 H23 V18 H4 M8,18 V21 H16 V18 M9,12 A3.5,3.5 0 1 1 16,12 A3.5,3.5 0 1 1 9,12 M19,10 V14"),
        new("memory","内存","M1,5 H23 V17 H1 Z M2,17 V20 H10 V17 M14,17 V20 H22 V17 M6,9 V13 M10,9 V13 M14,9 V13 M18,9 V13"),
        new("storage","物理硬盘","M2,13 L6,4 H18 L22,13 V20 H2 Z M2,13 H22 M6,16.5 H6.2 M10,16.5 H10.2"),
        new("volumes","磁盘分区","M2,4 H22 V20 H2 Z M2,10 H22 M9,10 V20 M15,10 V20"),
        new("board","主板","M3,2 H21 V22 H3 Z M7,6 H13 V12 H7 Z M17,6 V12 M7,16 H17 M7,19 H15"),
        new("network","网络适配器","M9,2 H15 V8 H9 Z M2,16 H8 V22 H2 Z M16,16 H22 V22 H16 Z M12,8 V12 M5,16 V12 H19 V16"),
        new("display","显示器","M2,3 H22 V17 H2 Z M12,17 V21 M7,21 H17"),
        new("system","操作系统","M2,5 L10,4 V11 H2 Z M14,3 L22,2 V11 H14 Z M2,14 H10 V20 L2,19 Z M14,14 H22 V22 L14,21 Z")
    ];
    public MenuItem[] HardwareTabs => Menu.Skip(2).ToArray();
    public MenuItem[] Sidebar { get; }
    public Dashboard()
    {
        Sidebar = [
            Menu[0],
            new("check","一键体检","M4,3 H20 V22 H4 Z M9,1 H15 V5 H9 Z M8,13 L11,16 L17,9"),
            new("live","实时监控","M1,12 H6 L10,2 L14,22 L18,12 H23"),
            new("hardware","硬件详情",Menu[2].Shape,18),
            new("smart","硬盘健康",Menu[5].Shape),
            Menu[1],
            new("extra","驱动与平台","M12,2 L23,8 12,14 1,8 Z M1,13 L12,19 23,13 M1,18 L12,24 23,18"),
            new("bench","性能与压力","M3,19 A10,10 0 1 1 21,19 M12,14 L18,8 M6,14 H3 M12,4 V7 M9,19 H15",18),
            new("tools","网络与外设","M2,2 H22 V16 H2 Z M8,21 H16 M12,16 V21 M6,7 H10 V11 H6 Z M14,7 H18 M14,11 H18"),
            new("history","历史对比","M3,10 A9,9 0 1 1 5,18 M2,4 V10 H8 M12,7 V13 L16,15"),
            new("options","设置与帮助","M2,6 H8 M14,6 H22 M8,3 H14 V9 H8 Z M2,18 H12 M18,18 H22 M12,15 H18 V21 H12 Z")
        ];
    }
    public MenuItem SidebarSelection
    {
        get => IsHardware ? Sidebar[3] : Selected;
        set { if (value == null || value == SidebarSelection) return; Selected = value.Key == "hardware" ? Menu[2] : value; }
    }
    public event Action? PageChanged;
    private MenuItem? _selected;
    public MenuItem Selected
    {
        get => _selected ?? Menu[0];
        set { if (value == null || value == Selected) return; _selected = value; Changed(); PageChanged?.Invoke(); }
    }
    public void Go(string key) => Selected = Menu.Concat(Sidebar).First(m => m.Key == key);
    public bool IsHardware => Menu.Skip(2).Contains(Selected);
    public bool IsClassic => Menu.Contains(Selected);
    public bool IsTool => !IsClassic;
    public bool IsHome => Selected.Key == "home";
    public bool IsDetail => !IsHome && IsClassic;
    private Section? Result(string key) => Current?.Sections.GetValueOrDefault(key);
    private Item? First(string key) => Result(key)?.Items.FirstOrDefault();
    private string Value(string key, string field) => First(key) is { } entry
        ? Catalog.Get(key).Display(entry, field) : "未提供";
    private static string Join(params string?[] parts) => string.Join("    ·    ",
        parts.Where(p => !string.IsNullOrWhiteSpace(p) && p != "未提供"));
    public string SystemName => First("system")?.Name.Replace("Microsoft ", "") ??
        (Busy ? "正在识别系统" : "系统信息不可用");
    public string SystemLine => First("system") == null ? Result("system")?.Message ?? "正在连接 Windows 硬件接口" :
        Join(Value("system", "architecture"), "版本 " + Value("system", "version"),
            "运行 " + Regex.Replace(Value("system", "uptimeSeconds"), "^0 天 ", ""));
    public string Completion => Current == null ? "本机硬件" :
        $"已采集   {Current.Sections.Count(pair => pair.Value.Status == "ok")} / {Current.Sections.Count} 项";
    public string CompletionColor => Current?.Status == "complete" ? "#63D5B1" : "#FFBE55";
    public string? Notice => Current == null || Current.Status == "complete" ? null :
        "数据不完整    " + string.Join("、", Current.Sections.Where(p => p.Value.Status != "ok")
            .Select(p => Catalog.Get(p.Key).Title)) + "。请在对应分类查看原因。";
    public bool ShowNotice => Notice != null;
    public string? IssueCount => Result("devices") is { Status: "ok" } devices
        ? devices.Items.Sum(item => item.Number("count") ?? 0).ToString() : null;
    public string AlertTitle => IssueCount switch
    {
        null => Busy ? "正在检查设备状态" : "无法读取设备异常信息",
        "0" => "在用设备未报告错误代码",
        _ => $"发现 {IssueCount} 个设备异常条目"
    };
    public string AlertNote => IssueCount switch
    {
        null => Result("devices")?.Message ?? "正在查询 Windows 设备管理器",
        "0" => "此结果仅反映设备管理器状态",
        _ => "来自 Windows 设备管理器，按错误代码和硬件类型分组"
    };
    public string AlertColor => IssueCount == "0" ? "#137762" : "#9D5910";
    public string AlertFill => IssueCount == "0" ? "#EBF8F4" : "#FFF6E4";
    public string AlertShape => IssueCount == "0" ? "M2,12 L9,19 L22,5" : Menu[1].Shape;

    public Card[] Cards
    {
        get
        {
            Card Make(string key, string? title, string note, string ink, string tint)
                => new(Menu.First(m => m.Key == key), title ?? (Busy ? "正在读取…" : "暂无数据"),
                    title == null ? Result(key)?.Message ?? "等待采集" : note, ink, tint);
            var cpu = First("cpu");
            var dims = Result("memory")?.Items ?? [];
            var ram = dims.Length > 0 && dims.All(d => d.Number("capacityBytes") > 0)
                ? Inventory.Format(new("", "", "bytes"), dims.Sum(i => i.Number("capacityBytes"))) : null;
            var gpu = First("gpu");
            var disk = First("storage");
            var cpuName = cpu == null ? null : Regex.Replace(cpu.Name, @"\s+(\d+-Core\s+)?Processor$", "");
            string? Specs(string key, string fieldKey, string unit) =>
                First(key)?.Number(fieldKey) is long n ? $"{n} {unit}" : null;
            return
            [
                Make("cpu",cpuName, Join(Specs("cpu","cores","核"), Specs("cpu","threads","线程"),
                    cpu?.Number("maxClockMHz") is long hz ? $"{hz/1000d:0.00} GHz" : null), "#2662C3","#EAF1FF"),
                Make("gpu",gpu?.Name,Join(Value("gpu","vramBytes"),Value("gpu","resolution"),Value("gpu","refreshHz")),
                    "#7550C1","#F1EBFD"),
                Make("memory",ram == null ? First("memory")?.Name : ram + "  " + (First("memory")?.Values["type"] ?? ""),
                    Join($"{dims.Length} 条内存",Value("memory","configuredMTs"), Specs("memory","systemSlots","个插槽")),
                    "#087D73","#E2F6F1"),
                Make("storage",disk?.Name,Join(Value("storage","bus"), Value("storage","media"), Value("storage","sizeBytes")),
                    "#A65B09","#FFF1D7")
            ];
        }
    }
    public string DetailNote
    {
        get
        {
            if (!IsDetail) return "";
            if (Result(Selected.Key)?.Message is string message) return message;
            return Selected.Key switch
            {
                "devices" => AlertNote + "。错误代码本身不能证明硬件损坏。",
                "storage" => "容量按十进制显示。设备状态来自 Windows，未执行完整 SMART 诊断。",
                "memory" => "每条记录代表一个已安装的内存模块，插槽数量由固件报告。",
                "gpu" => "显存容量来自驱动的 64 位字段。未连接显示器的适配器可能没有输出参数。",
                "network" => "仅显示硬件总线上的物理网卡。连接速率为链路协商值。",
                "cpu" => "频率来自 Windows 处理器信息，可能与实时频率不同。",
                _ => "数据来源    " + Catalog.Get(Selected.Key).Source
            };
        }
    }
    public Detail[] Details
    {
        get
        {
            if (IsHome || Result(Selected.Key) is not { } section) return [];
            var module = Catalog.Get(Selected.Key);
            return section.Items.Select((item, index) => new Detail(item.Name, Selected.Shape, $"{index + 1:00}",
                module.Fields.Select(f => new Fact(f.Label, module.Display(item, f.Key))).ToArray())).ToArray();
        }
    }
    public bool Empty => IsDetail && !Busy && Result(Selected.Key) is { Items.Length: 0, Status: "ok" };

    public async Task Refresh()
    {
        if (Busy) return;
        Busy = true;
        Changed();
        try { Current = await Inventory.ScanAsync(Catalog.All); }
        finally { Busy = false; Changed(); }
    }
}
