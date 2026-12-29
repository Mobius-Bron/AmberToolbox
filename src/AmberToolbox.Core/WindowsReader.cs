using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace AmberToolbox.Core;

internal static partial class WindowsReader
{
    private sealed record Row(Dictionary<string, object?> Data)
    {
        public string? S(string key)
        {
            var raw = Data.GetValueOrDefault(key)?.ToString()?.Trim();
            return string.IsNullOrEmpty(raw) || raw is "Default string" or "To Be Filled By O.E.M."
                ? null : Regex.Replace(raw, @"[\p{Cc}\p{Cf}]+", " ");
        }
        public long? N(string key) => long.TryParse(S(key), out var v) ? v : null;
        public long? Positive(string key) => N(key) is > 0 and var v ? v : null;
        public DateTime? Date(string key)
        {
            if (S(key) is not { } s) return null;
            try { return ManagementDateTimeConverter.ToDateTime(s); }
            catch (ArgumentException) { return null; }
        }
        public string? Decode(string key) => Data.GetValueOrDefault(key) is ushort[] bytes
            ? new string(bytes.TakeWhile(c => c != 0).Where(c => c is >= 32 and <= 126)
                .Select(c => (char)c).ToArray()).Trim() : null;
    }

    // Only fixed queries are allowed. No host names, scripts or WQL come from callers.
    private static Row[] Query(string query, string scope = @"root\cimv2")
    {
        using var search = new ManagementObjectSearcher(scope, query);
        search.Options.Timeout = TimeSpan.FromSeconds(12);
        search.Options.ReturnImmediately = true;
        search.Options.Rewindable = false;
        using var result = search.Get();
        var rows = new List<Row>();
        foreach (ManagementObject instance in result)
        {
            using (instance)
            {
                var data = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (PropertyData field in instance.Properties) data[field.Name] = field.Value;
                rows.Add(new Row(data));
            }
        }
        return rows.ToArray();
    }

    private static (Row[] Rows, string? Error) Optional(string query, string scope = @"root\cimv2")
    {
        try { return (Query(query, scope), null); }
        catch (Exception e) { return ([], Inventory.Reason(e)); }
    }

    public static Section Cpu()
    {
        var cpu = Catalog.Get("cpu");
        return new(Query("SELECT Name,Manufacturer,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,L2CacheSize,L3CacheSize,SocketDesignation,Status FROM Win32_Processor")
            .Select(r => cpu.Row(r.S("Name") ?? "处理器", r.S("Manufacturer"), r.Positive("NumberOfCores"),
                r.Positive("NumberOfLogicalProcessors"), r.Positive("MaxClockSpeed"), r.Positive("L2CacheSize"),
                r.Positive("L3CacheSize"), r.S("SocketDesignation"), r.S("Status"))).ToArray());
    }

    public static Section Memory()
    {
        var mem = Catalog.Get("memory");
        var dimms = Query("SELECT Manufacturer,PartNumber,Capacity,SMBIOSMemoryType,ConfiguredClockSpeed,Speed,BankLabel,DeviceLocator,DataWidth,TotalWidth FROM Win32_PhysicalMemory");
        var (arrays, error) = Optional("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray");
        var slots = arrays.Sum(a => a.Positive("MemoryDevices") ?? 0);
        string? MemoryType(long? type) => type switch
        {
            18 => "DDR",
            19 => "DDR2",
            24 => "DDR3",
            26 => "DDR4",
            27 => "LPDDR",
            28 => "LPDDR2",
            29 => "LPDDR3",
            30 => "LPDDR4",
            34 => "DDR5",
            35 => "LPDDR5",
            _ => null
        };
        return new(dimms.Select(r =>
        {
            var name = $"{r.S("Manufacturer")} {r.S("PartNumber")}".Trim();
            return mem.Row(name.Length == 0 ? "内存条" : name, r.Positive("Capacity"),
                MemoryType(r.N("SMBIOSMemoryType")), r.Positive("ConfiguredClockSpeed"), r.Positive("Speed"),
                r.S("BankLabel"), r.S("DeviceLocator"), r.Positive("DataWidth"), r.Positive("TotalWidth"),
                slots == 0 ? null : (long?)slots);
        }).ToArray(), error == null ? "ok" : "partial", error);
    }

    // AdapterRAM is a 32-bit field. Never report its truncated 4 GiB value as dedicated VRAM.
    private static long? Vram(string? id)
    {
        if (id is null) return null;
        try
        {
            const string root = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\";
            if (Registry.GetValue(root + @"Enum\" + id, "Driver", null) is not string driver) return null;
            var bytes = Registry.GetValue(root + @"Control\Class\" + driver, "HardwareInformation.qwMemorySize", null);
            return bytes is long n && n > 0 ? n : null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        { return null; }
    }

    public static Section Gpu()
    {
        var gpu = Catalog.Get("gpu");
        return new(Query("SELECT Name,PNPDeviceID,DriverVersion,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate,ConfigManagerErrorCode FROM Win32_VideoController")
            .OrderByDescending(r => r.Positive("CurrentHorizontalResolution").HasValue)
            .ThenBy(r => r.N("ConfigManagerErrorCode") ?? 999)
            .Select(r => gpu.Row(r.S("Name") ?? "显示适配器", Vram(r.S("PNPDeviceID")), r.S("DriverVersion"),
                r.Positive("CurrentHorizontalResolution") is long w && r.Positive("CurrentVerticalResolution") is long h
                    ? $"{w} × {h}" : null, r.N("CurrentRefreshRate") is > 1 ? r.N("CurrentRefreshRate") : null,
                r.N("ConfigManagerErrorCode"))).ToArray());
    }

    public static Section Storage()
    {
        var disk = Catalog.Get("storage");
        var (physical, _) = Optional("SELECT FriendlyName,Size,MediaType,BusType,FirmwareVersion,HealthStatus FROM MSFT_PhysicalDisk",
            @"root\Microsoft\Windows\Storage");
        if (physical.Any(r => r.Positive("Size") != null))
        {
            return new(physical.Where(r => r.Positive("Size") != null)
                .Select(r => disk.Row(r.S("FriendlyName") ?? "磁盘", r.Positive("Size"),
                    r.N("MediaType") switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => null },
                    r.N("BusType") switch
                    {
                        1 => "SCSI",
                        3 => "ATA",
                        7 => "USB",
                        8 => "RAID",
                        10 => "SAS",
                        11 => "SATA",
                        14 => "Virtual",
                        16 => "Storage Spaces",
                        17 => "NVMe",
                        _ => null
                    },
                    r.S("FirmwareVersion"), r.N("HealthStatus") switch
                    { 0 => "正常", 1 => "警告", 2 => "不健康", _ => null })).ToArray());
        }
        var fallback = Query("SELECT Model,Size,FirmwareRevision,InterfaceType,Status FROM Win32_DiskDrive")
            .Where(r => r.Positive("Size") != null)
            .Select(r => disk.Row(r.S("Model") ?? "磁盘", r.Positive("Size"), null, r.S("InterfaceType"),
                r.S("FirmwareRevision"), r.S("Status"))).ToArray();
        return fallback.Length == 0 ? Section.Missing("未取得有容量的硬盘信息。")
            : new(fallback, "partial", "物理磁盘接口不可用，已改用基础磁盘信息。");
    }

    public static Section Volumes() => new(Query("SELECT DeviceID,FileSystem,Size,FreeSpace FROM Win32_LogicalDisk WHERE DriveType=3")
        .Select(r => Catalog.Get("volumes").Row(r.S("DeviceID") ?? "本地卷", r.S("FileSystem"),
            r.Positive("Size"), r.N("FreeSpace"))).ToArray());

    public static Section Board()
    {
        var rows = Query("SELECT Manufacturer,Product,Version FROM Win32_BaseBoard");
        var (bios, error) = Optional("SELECT Manufacturer,SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS");
        var first = bios.FirstOrDefault();
        return new(rows.Select(r => Catalog.Get("board").Row(r.S("Product") ?? "主板",
            r.S("Manufacturer"), r.S("Version"), first?.S("Manufacturer"), first?.S("SMBIOSBIOSVersion"),
            first?.Date("ReleaseDate")?.ToString("yyyy-MM-dd"))).ToArray(), error == null ? "ok" : "partial", error);
    }

    public static Section Network() => new(Query("SELECT Name,Manufacturer,NetConnectionStatus,Speed,ConfigManagerErrorCode,PNPDeviceID FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True")
        .Where(r => r.S("PNPDeviceID")?.Split('\\')[0].ToUpperInvariant() is "PCI" or "USB" or "PCMCIA" or "SD" or "ACPI")
        .OrderByDescending(r => r.N("NetConnectionStatus") == 2)
        .Select(r => Catalog.Get("network").Row(r.S("Name") ?? "网络适配器", r.S("Manufacturer"),
            r.N("NetConnectionStatus") switch { 2 => "已连接", 0 or 7 => "未连接", 1 => "正在连接", 5 => "已禁用", _ => null },
            r.N("NetConnectionStatus") == 2 ? r.Positive("Speed") : null, r.N("ConfigManagerErrorCode"))).ToArray());

    public static Section SystemInfo() => new(Query("SELECT Caption,OSArchitecture,Version,BuildNumber,LastBootUpTime,TotalVisibleMemorySize,FreePhysicalMemory FROM Win32_OperatingSystem")
        .Select(r =>
        {
            var boot = r.Date("LastBootUpTime");
            return Catalog.Get("system").Row(r.S("Caption") ?? "Windows", r.S("OSArchitecture"),
                r.S("Version"), r.S("BuildNumber"), boot?.ToString("yyyy-MM-dd HH:mm:ss zzz"),
                boot is DateTime start ? Math.Max(0L, (long)(DateTime.Now - start).TotalSeconds) : null,
                r.Positive("TotalVisibleMemorySize") * 1024, r.N("FreePhysicalMemory") * 1024);
        }).ToArray());

    public static Section Display()
    {
        var screen = Catalog.Get("display");
        var (edid, _) = Optional("SELECT Active,UserFriendlyName,ManufacturerName,YearOfManufacture,WeekOfManufacture FROM WmiMonitorID WHERE Active=True", @"root\wmi");
        if (edid.Length > 0)
            return new(edid.Select(r => screen.Row(r.Decode("UserFriendlyName") is { Length: > 0 } n ? n : "显示器",
                r.Decode("ManufacturerName"), r.Positive("YearOfManufacture"),
                r.N("WeekOfManufacture") is >= 1 and <= 53 ? r.N("WeekOfManufacture") : null)).ToArray());
        var fallback = Query("SELECT Name FROM Win32_DesktopMonitor")
            .Select(r => screen.Row(r.S("Name") ?? "显示器", null, null, null)).ToArray();
        return fallback.Length == 0 ? Section.Missing("未检测到活动显示器。")
            : new(fallback, "partial", "无可用 EDID 数据，仅显示 Windows 登记的显示器。");
    }

    public static Section Devices()
    {
        var rows = Query("SELECT Name,DeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present=True AND ConfigManagerErrorCode<>0");
        return new(rows.GroupBy(r => (Name: r.S("Name") ?? "未知设备", Code: r.N("ConfigManagerErrorCode"),
                Hardware: Inventory.SafeHardwareId(r.S("DeviceID"))))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Code)
            .Select(g => Catalog.Get("devices").Row(g.Key.Name, g.Key.Code, g.Count(), g.Key.Code switch
            {
                10 => "设备无法启动",
                22 => "设备已禁用",
                28 => "未安装驱动程序",
                31 => "Windows 无法加载所需驱动程序",
                43 => "设备报告问题，Windows 已停止该设备",
                _ => "请在设备管理器中查看详细信息"
            }, g.Key.Hardware)).ToArray());
    }
}
