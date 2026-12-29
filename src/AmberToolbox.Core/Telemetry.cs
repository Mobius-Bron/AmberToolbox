using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace AmberToolbox.Core;

public sealed record Sample(DateTimeOffset At, Dictionary<string, double?> Values);
public sealed record Statistics(double Min, double Avg, double Max, long Count);
public sealed record Metric(string Label, string Unit);

public sealed class Trends
{
    private readonly Dictionary<string, (double Low, double Sum, double High, long N)> _data = new();
    public void Add(Sample sample)
    {
        foreach (var (key, value) in sample.Values)
        {
            if (value is not double n || !double.IsFinite(n)) continue;
            _data[key] = _data.TryGetValue(key, out var a) ? (Math.Min(n, a.Low), a.Sum + n, Math.Max(n, a.High), a.N + 1) : (n, n, n, 1);
        }
    }
    public Dictionary<string, Statistics> Result() => _data.ToDictionary(p => p.Key, p => new Statistics(p.Value.Low,
        Math.Round(p.Value.Sum / p.Value.N, 3), p.Value.High, p.Value.N));
}

public sealed class Telemetry : IDisposable
{
    public static readonly Dictionary<string, Metric> Metrics = new()
    {
        ["cpu.loadPct"] = new("CPU 使用率", "%"),
        ["cpu.clockMHz"] = new("CPU 报告频率", "MHz"),
        ["cpu.tempC"] = new("CPU 温度", "°C"),
        ["cpu.watts"] = new("CPU 功耗", "W"),
        ["cpu.volts"] = new("CPU 电压", "V"),
        ["memory.loadPct"] = new("物理内存占用", "%"),
        ["memory.usedGiB"] = new("内存已用", "GiB"),
        ["gpu.loadPct"] = new("GPU 使用率", "%"),
        ["gpu.tempC"] = new("GPU 温度", "°C"),
        ["gpu.watts"] = new("GPU 功耗", "W"),
        ["gpu.clockMHz"] = new("GPU 核心频率", "MHz"),
        ["gpu.usedMiB"] = new("显存已用", "MiB"),
        ["gpu.fanPct"] = new("GPU 风扇占比", "%"),
        ["gpu.fanRpm"] = new("GPU 风扇转速", "RPM"),
        ["board.tempC"] = new("主板温度", "°C"),
        ["board.fanRpm"] = new("主板风扇最高转速", "RPM"),
        ["storage.tempC"] = new("NVMe 最高温度", "°C"),
        ["storage.readMiBs"] = new("磁盘读取", "MiB/s"),
        ["storage.writeMiBs"] = new("磁盘写入", "MiB/s"),
        ["network.downKiBs"] = new("网络接收", "KiB/s"),
        ["network.upKiBs"] = new("网络发送", "KiB/s")
    };
    public static IEnumerable<string> Groups => Metrics.Keys.Select(k => k.Split('.')[0]).Distinct();

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx([In, Out] long[] data);
    [DllImport("powrprof.dll")] private static extern uint CallNtPowerInformation(int level, IntPtr input, int sizeIn, [Out] uint[] output, int sizeOut);

    private readonly Dictionary<string, double?> _fields;
    private readonly int[] _nvmeIds;
    private readonly HashSet<string> _groups;
    private readonly Nvidia? _nvidia;
    private long _idle, _all;
    private long? _rx, _tx, _rd, _wr;
    private long _time;
    private bool _readSensors = true;

    public Telemetry(IEnumerable<string>? groups = null)
    {
        _groups = (groups ?? Groups).ToHashSet();
        _fields = Metrics.Where(k => _groups.Contains(k.Key.Split('.')[0])).ToDictionary(p => p.Key, _ => (double?)null);
        if (_groups.Contains("gpu")) _nvidia = Nvidia.Open();
        _nvmeIds = _groups.Contains("storage") ? WindowsReader.NvmeIds() : [];
        _time = Stopwatch.GetTimestamp();
        Baseline(false);
    }

    private void Set(string key, double? value)
    {
        if (_fields.ContainsKey(key)) _fields[key] = value is double v && double.IsFinite(v) ? Math.Round(v, 2) : null;
    }

    private void Baseline(bool record)
    {
        if (_groups.Contains("cpu") && GetSystemTimes(out var idle, out var k, out var u))
        {
            long total = k + u;
            if (record && total > _all && _all != 0) Set("cpu.loadPct", Math.Clamp(100d * (1 - (double)(idle - _idle) / (total - _all)), 0, 100));
            _all = total; _idle = idle;
        }
        var delta = Stopwatch.GetElapsedTime(_time).TotalSeconds;
        _time = Stopwatch.GetTimestamp();
        double? Rate(long? current, long? old, long unit) => record && current >= old && delta > 0.01 ? (current - old) / delta / unit : null;
        if (_groups.Contains("network"))
        {
            try
            {
                var data = Connection.Links()
                    .Select(n => n.GetIPStatistics()).ToArray();
                long? rx = data.Length == 0 ? null : data.Sum(s => s.BytesReceived);
                long? tx = data.Length == 0 ? null : data.Sum(s => s.BytesSent);
                Set("network.downKiBs", Rate(rx, _rx, 1024)); Set("network.upKiBs", Rate(tx, _tx, 1024));
                _rx = rx; _tx = tx;
            }
            catch (NetworkInformationException) { _rx = _tx = null; }
        }
        if (_groups.Contains("storage"))
        {
            var (read, write) = WindowsReader.DiskCounters();
            Set("storage.readMiBs", Rate(read, _rd, 1048576)); Set("storage.writeMiBs", Rate(write, _wr, 1048576));
            _rd = read; _wr = write;
        }
    }

    public Sample Next()
    {
        foreach (var k in _fields.Keys) _fields[k] = null;
        Baseline(true);
        if (_groups.Contains("memory"))
        {
            var mem = new long[8]; mem[0] = 64;
            if (GlobalMemoryStatusEx(mem) && mem[1] > 0)
            {
                Set("memory.loadPct", 100d * (mem[1] - mem[2]) / mem[1]);
                Set("memory.usedGiB", (mem[1] - mem[2]) / 1073741824d);
            }
        }
        if (_groups.Contains("cpu"))
        {
            var info = new uint[6 * Environment.ProcessorCount];
            if (CallNtPowerInformation(11, 0, 0, info, info.Length * 4) == 0 && info[2] > 0)
                Set("cpu.clockMHz", Enumerable.Range(0, info.Length / 6).Average(i => info[i * 6 + 2]));
        }
        if (_readSensors && _groups.Overlaps(["cpu", "gpu", "board"]))
        {
            var sensors = WindowsReader.Sensors();
            _readSensors = sensors.Count > 0;
            foreach (var (key, val) in sensors) Set(key, val);
        }
        if (_groups.Contains("gpu"))
        {
            if (_nvidia != null) _nvidia.Poll(Set);
            else if (_fields["gpu.loadPct"] == null) Set("gpu.loadPct", WindowsReader.GpuCounter());
        }
        foreach (int id in _nvmeIds)
        {
            var data = DriveHealth.Read(id);
            if (data == null) continue;
            int c = BitConverter.ToUInt16(data, 1) - 273;
            if (c is > -40 and < 160) Set("storage.tempC", Math.Max(c, _fields["storage.tempC"] ?? c));
        }
        return new(DateTimeOffset.Now, new(_fields));
    }

    public static async Task<Sample> Once(CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            using var probe = new Telemetry();
            token.ThrowIfCancellationRequested();
            Thread.Sleep(250);
            return probe.Next();
        }, token).WaitAsync(TimeSpan.FromSeconds(12), token);
    }
    public void Dispose() => _nvidia?.Dispose();
}

internal static partial class WindowsReader
{
    internal static int[] NvmeIds() => Optional("SELECT Index,Size FROM Win32_DiskDrive").Rows
        .Where(d => d.Positive("Size") != null && d.N("Index") != null)
        .Select(d => (int)d.N("Index")!).Where(i => DriveHealth.Read(i) != null).ToArray();
}

internal sealed class Nvidia : IDisposable
{
    private const string Lib = "nvml.dll";
    [DllImport(Lib)] static extern int nvmlInit_v2();
    [DllImport(Lib)] static extern int nvmlShutdown();
    [DllImport(Lib)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);
    [DllImport(Lib)] static extern int nvmlDeviceGetHandleByPciBusId_v2(string pci, out nint device);
    [DllImport(Lib)] static extern int nvmlDeviceGetTemperature(nint dev, uint sensor, out uint value);
    [DllImport(Lib)] static extern int nvmlDeviceGetClockInfo(nint dev, uint clock, out uint value);
    [DllImport(Lib)] static extern int nvmlDeviceGetPowerUsage(nint dev, out uint value);
    [DllImport(Lib)] static extern int nvmlDeviceGetFanSpeed(nint dev, out uint value);
    [DllImport(Lib)] static extern int nvmlDeviceGetUtilizationRates(nint dev, out ulong data);
    [DllImport(Lib)] static extern int nvmlDeviceGetMemoryInfo(nint dev, [Out] ulong[] data);
    private nint _device;
    public static Nvidia? Open(string? pci = null)
    {
        try
        {
            var instance = new Nvidia();
            if (nvmlInit_v2() != 0) return null;
            if ((pci == null ? nvmlDeviceGetHandleByIndex_v2(0, out instance._device) :
                nvmlDeviceGetHandleByPciBusId_v2(pci, out instance._device)) == 0) return instance;
            nvmlShutdown();
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { }
        return null;
    }
    public double? Temperature() => nvmlDeviceGetTemperature(_device, 0, out uint t) == 0 && t is > 0 and < 150 ? t : null;
    public void Poll(Action<string, double?> set)
    {
        var dev = _device;
        try
        {
            if (Temperature() is double t) set("gpu.tempC", t);
            if (nvmlDeviceGetUtilizationRates(dev, out ulong load) == 0) set("gpu.loadPct", load & uint.MaxValue);
            if (nvmlDeviceGetClockInfo(dev, 0, out var freq) == 0) set("gpu.clockMHz", freq);
            if (nvmlDeviceGetPowerUsage(dev, out var mw) == 0) set("gpu.watts", mw / 1000d);
            if (nvmlDeviceGetFanSpeed(dev, out var fan) == 0) set("gpu.fanPct", fan);
            var memory = new ulong[3];
            if (nvmlDeviceGetMemoryInfo(dev, memory) == 0) set("gpu.usedMiB", memory[2] / 1048576d);
        }
        catch (EntryPointNotFoundException) { }
    }
    public void Dispose() { if (_device != 0) { nvmlShutdown(); _device = 0; } }
}
