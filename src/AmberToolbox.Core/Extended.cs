using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AmberToolbox.Core;

internal static partial class WindowsReader
{
    public static Section Drivers() => new(Query("SELECT DeviceName,DeviceClass,DriverProviderName,DriverVersion,DriverDate,IsSigned,InfName FROM Win32_PnPSignedDriver")
        .Where(r => r.S("DeviceName") != null)
        .Select(r => Catalog.Get("drivers").Row(r.S("DeviceName")!, r.S("DeviceClass"), r.S("DriverProviderName"),
            r.S("DriverVersion"), r.Date("DriverDate")?.ToString("yyyy-MM-dd"), r.S("IsSigned"), r.S("InfName")))
        .OrderBy(i => i.Name).ToArray());

    public static Section Peripherals() => new(Query("SELECT Name,PNPClass,Manufacturer,DeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present=True")
        .Where(r => r.S("PNPClass") is "USB" or "Camera" or "Image" or "Keyboard" or "Mouse" or "MEDIA" or "AudioEndpoint" or "Bluetooth" or "HIDClass" or "USBDevice")
        .Select(r => Catalog.Get("peripherals").Row(r.S("Name") ?? "外设", r.S("PNPClass"), r.S("Manufacturer"),
            r.N("ConfigManagerErrorCode"), Inventory.SafeHardwareId(r.S("DeviceID"))))
        .OrderBy(i => i.Text("category")).ToArray());

    public static Section Battery()
    {
        var batteries = Query("SELECT Name,EstimatedChargeRemaining,DesignCapacity,FullChargeCapacity FROM Win32_Battery");
        if (batteries.Length == 0) return new([]);
        long? Value(string cls, string key) => batteries.Length == 1 ?
            Optional($"SELECT {key} FROM {cls}", @"root\wmi").Rows.FirstOrDefault()?.N(key) : null;
        return new(batteries.Select(r =>
        {
            var design = r.Positive("DesignCapacity") ?? Value("BatteryStaticData", "DesignedCapacity");
            var full = r.Positive("FullChargeCapacity") ?? Value("BatteryFullChargedCapacity", "FullChargedCapacity");
            return Catalog.Get("battery").Row(r.S("Name") ?? "电池", r.N("EstimatedChargeRemaining"), design, full,
                design > 0 && full > 0 ? Math.Round(Math.Max(0, 100 - 100d * full.Value / design.Value), 1) : null,
                Value("BatteryCycleCount", "CycleCount"));
        }).ToArray());
    }

    [DllImport("kernel32.dll")] private static extern ushort GetActiveProcessorGroupCount();
    [DllImport("kernel32.dll")] private static extern bool GetNumaHighestNodeNumber(out uint highest);

    public static Section Server()
    {
        var c = Query("SELECT Name FROM Win32_Processor");
        var correction = Optional("SELECT MemoryErrorCorrection FROM Win32_PhysicalMemoryArray").Rows.FirstOrDefault()?.N("MemoryErrorCorrection");
        var ipmi = Optional(@"SELECT Name,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Name LIKE '%IPMI%' AND Present=True").Rows;
        var controllers = Optional("SELECT Name FROM Win32_SCSIController").Rows;
        return new([Catalog.Get("server").Row("CPU / NUMA / ECC", GetNumaHighestNodeNumber(out uint num)?num+1:null,
            GetActiveProcessorGroupCount(),c.Length,correction switch{3=>"无纠错",4=>"奇偶校验",5=>"单比特 ECC",6=>"多比特 ECC",7=>"CRC",_=>null},
            ipmi.Length==0 ? null : string.Join(" · ",ipmi.Select(i=>i.S("Name")+" / "+i.S("ConfigManagerErrorCode"))),
            controllers.Length==0?null:string.Join(" · ",controllers.Select(r=>r.S("Name"))))]);
    }

    public static Section Smart()
    {
        var disks = Query("SELECT Model,Index,Size,SCSIPort FROM Win32_DiskDrive")
            .Where(d => d.Positive("Size") > 0 && d.N("Index") != null).ToArray();
        var result = new List<Item>();
        Row[]? fallback = null;
        int missed = 0;
        foreach (var disk in disks)
        {
            int id = (int)disk.N("Index")!;
            var name = disk.S("Model") ?? "磁盘 " + id;
            var nvme = DriveHealth.Read(id);
            if (nvme != null) result.Add(DriveHealth.Parse(nvme, name, id, disk.N("SCSIPort")));
            else
            {
                fallback ??= Optional("SELECT DeviceId,Temperature,Wear,PowerOnHours,ReadErrorsUncorrected,WriteErrorsUncorrected FROM MSFT_StorageReliabilityCounter",
                    @"root\Microsoft\Windows\Storage").Rows;
                var row = fallback.FirstOrDefault(r => r.N("DeviceId") == id);
                if (row is null) missed++;
                result.Add(Catalog.Get("smart").Row(name, id, row == null ? "不可用" : "Windows Storage", row?.N("Temperature"),
                    row?.N("Wear"), null, null, row?.N("PowerOnHours"), null, null, null, null, null, null, null, null,
                    row?.N("ReadErrorsUncorrected"), row?.N("WriteErrorsUncorrected"), disk.N("SCSIPort")));
            }
        }
        return missed == 0 ? new(result.ToArray()) : new(result.ToArray(), missed == disks.Length ? "unavailable" : "partial",
            "部分硬盘未提供健康计数，可能受接口、驱动或访问权限限制。");
    }

    internal static Dictionary<string, double?> Sensors()
    {
        var values = new Dictionary<string, double?>();
        foreach (string ns in new[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
        {
            var data = Optional("SELECT Identifier,Name,SensorType,Value FROM Sensor", ns).Rows;
            foreach (var r in data)
            {
                string id = r.S("Identifier")?.ToLowerInvariant() ?? "";
                var type = r.S("SensorType");
                if (r.Data["Value"] == null) continue;
                double n = Convert.ToDouble(r.Data["Value"]);
                if (!double.IsFinite(n)) continue;
                var key = type switch
                {
                    "Temperature" when id.Contains("cpu") && n > 0 && n < 150 => "cpu.tempC",
                    "Temperature" when id.Contains("gpu") && n > 0 && n < 150 => "gpu.tempC",
                    "Fan" when id.Contains("gpu") => "gpu.fanRpm",
                    "Fan" => "board.fanRpm",
                    "Power" when id.Contains("cpu") => "cpu.watts",
                    "Temperature" when id.Contains("lpc") || id.Contains("mainboard") => "board.tempC",
                    "Voltage" when id.Contains("cpu") => "cpu.volts",
                    "Load" when id.Contains("gpu") && r.S("Name") == "GPU Core" => "gpu.loadPct",
                    _ => null
                };
                if (key != null) values[key] = Math.Max(values.GetValueOrDefault(key) ?? n, n);
            }
            if (data.Length > 0) break;
        }
        return values;
    }

    internal static (long? Read, long? Written) DiskCounters()
    {
        var r = Optional("SELECT DiskReadBytesPerSec,DiskWriteBytesPerSec FROM Win32_PerfRawData_PerfDisk_PhysicalDisk WHERE Name='_Total'").Rows.FirstOrDefault();
        return (r?.N("DiskReadBytesPerSec"), r?.N("DiskWriteBytesPerSec"));
    }

    internal static double? GpuCounter()
    {
        var r = Optional("SELECT UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine").Rows;
        return r.Length > 0 ? r.Max(t => (double?)t.N("UtilizationPercentage")) : null;
    }
}

public static class DriveHealth
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[] input, int inputBytes,
        [Out] byte[] output, int outputBytes, out int count, IntPtr overlapped);

    // IOCTL_STORAGE_QUERY_PROPERTY, NVMe log page 02h. No data access and no device writes.
    public static byte[]? Read(int id)
    {
        if (id < 0) return null;
        using var handle = CreateFile(@"\\.\PhysicalDrive" + id, 0, 3, 0, 3, 0, 0);
        if (handle.IsInvalid) return null;
        byte[] query = new byte[560], response = new byte[560];
        Buffer.BlockCopy(new int[] { 49, 0, 3, 2, 2, 0, 40, 512 }, 0, query, 0, 32);
        if (!DeviceIoControl(handle, 0x2D1400, query, 560, response, 560, out int n, 0) || n < 560) return null;
        int Word(int i) => BitConverter.ToInt32(response, i);
        if (Word(0) != 48 || Word(4) != 48 || Word(8) != 3 || Word(12) != 2 || Word(24) != 40 || Word(28) < 512) return null;
        var log = response[48..];
        return log.All(b => b == 0) || log.All(b => b == 255) ? null : log;
    }

    public static Item Parse(byte[] log, string name, int id, long? port)
    {
        if (log.Length != 512) throw new ArgumentException("Invalid NVMe log size");
        long? Count(int i) => BitConverter.ToUInt64(log, i + 8) == 0 && BitConverter.ToUInt64(log, i) <= long.MaxValue
            ? BitConverter.ToInt64(log, i) : null;
        double? Tb(int i) => Count(i) is long units ? Math.Round(units * 512000d / 1e12, 3) : null;
        var temp = BitConverter.ToUInt16(log, 1) - 273;
        return Catalog.Get("smart").Row(name, id, "NVMe SMART", temp is >= -40 and < 160 ? temp : null, log[5], log[3], log[0],
            Count(128), Count(112), Count(144), Count(160), Count(176), Tb(32), Tb(48),
            BitConverter.ToUInt32(log, 192), BitConverter.ToUInt32(log, 196), null, null, port);
    }
}
