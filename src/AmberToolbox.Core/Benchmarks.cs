using System.Diagnostics;
using System.Runtime.CompilerServices;
namespace AmberToolbox.Core;

public sealed record Measurement(string Name, double Value, string Unit);
public sealed record TestRun(string Test, string Mode, string Status, double ElapsedSeconds, Measurement[] Results, string Note)
{
    public string Text() => string.Join("\n", new[] { Test + "  /  " + Status + "    " + ElapsedSeconds + " s", Note }
        .Concat(Results.Select(r => $"{r.Name}    {r.Value:0.##} {r.Unit}")));
}

public static class Benchmarks
{
    public static Task<TestRun> Run(string test, bool stress, int seconds, bool confirmed, CancellationToken token,
        IProgress<string>? progress = null) => Task.Run(() => RunSync(test, stress, seconds, confirmed, token, progress), token);

    private static TestRun RunSync(string test, bool stress, int seconds, bool confirmed, CancellationToken token, IProgress<string>? progress)
    {
        if (test is not ("cpu" or "gpu" or "memory" or "combined" or "disk") ||
            (test == "combined" && !stress) || (test == "disk" && stress)) throw new ArgumentException("测试项目与模式不兼容。");
        if (stress && (!confirmed || seconds is < 1 or > 300)) throw new ArgumentException("压力测试需要明确确认，时长为 1 至 300 秒。");
        var clock = Stopwatch.StartNew();
        var results = new List<Measurement>();
        TestRun Finish(string status, string reason) => new(test, stress ? "stress" : "bench", status, Math.Round(clock.Elapsed.TotalSeconds, 2), results.ToArray(), reason);
        void Add(string name, double number, string unit) => results.Add(new(name, Math.Round(number, 3), unit));
        try
        {
            if (!stress && test == "disk")
            {
                var path = Path.Combine(Path.GetTempPath(), "Amber-" + Guid.NewGuid().ToString("N") + ".tmp");
                byte[] block = new byte[1048576];
                new Random(61).NextBytes(block);
                byte[] check = new byte[block.Length];
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096,
                    FileOptions.WriteThrough | FileOptions.DeleteOnClose);
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < 32; i++) { token.ThrowIfCancellationRequested(); stream.Write(block); }
                stream.Flush(true);
                Add("顺序写入", 32 / sw.Elapsed.TotalSeconds, "MiB/s");
                stream.Position = 0; sw.Restart();
                for (int i = 0; i < 32; i++)
                {
                    token.ThrowIfCancellationRequested(); stream.ReadExactly(check);
                    if (!check.AsSpan().SequenceEqual(block)) return Finish("failed", "临时文件回读校验失败。");
                }
                Add("顺序读取与校验", 32 / sw.Elapsed.TotalSeconds, "MiB/s");
                var rng = new Random(54);
                sw.Restart();
                for (int i = 0; i < 1024; i++)
                {
                    token.ThrowIfCancellationRequested(); stream.Position = rng.Next(8192) * 4096L;
                    stream.ReadExactly(check.AsSpan(0, 4096));
                }
                Add("4 KiB 随机读取", 1024 / sw.Elapsed.TotalSeconds, "IOPS");
                return Finish("completed", "仅在系统临时目录测试 32 MiB 文件，读取可能命中缓存。");
            }
            bool gpu = test is "gpu" or "combined";
            bool cpu = test is "cpu" or "combined";
            bool ram = test == "memory";
            var parallel = Math.Clamp(Environment.ProcessorCount, 1, 32);
            using var cuda = gpu ? new CudaProbe() : null;
            using var nv = gpu ? Nvidia.Open(cuda!.Bus) : null;
            uint[]? data = ram ? new uint[stress ? 33554432 : 8388608] : null;
            if (!stress)
            {
                if (cpu)
                {
                    _ = Block(0);
                    Add("单线程整数运算", Processor(1, 6, token), "M iterations/s");
                    Add($"并行整数运算 · {parallel} 线程", Processor(parallel, 6, token), "M iterations/s");
                    return Finish("completed", "固定整数递推，吞吐量越高越快。并发上限 32，未测持续满载性能。");
                }
                if (ram)
                {
                    Fill(data!, 0);
                    var sw = Stopwatch.StartNew();
                    for (int i = 1; i <= 4; i++) { token.ThrowIfCancellationRequested(); Fill(data!, i); }
                    Add("内存写入与回读校验", 256 / sw.Elapsed.TotalSeconds, "MiB/s");
                    return Finish("completed", "32 MiB 数据块，四轮地址相关模式，结果包含校验时间。");
                }
                var speed = cuda!.Cycle(token);
                Add("CUDA 显存传输与回读", speed.Transfer, "MiB/s");
                Add("GPU 整数变换与同步", speed.Compute, "M iterations/s");
                return Finish("completed", "第一张兼容 CUDA 显卡。16 MiB 数据变换和结果校验，非游戏帧率。");
            }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
            string? blocked = null;
            var start = Stopwatch.StartNew();
            double? maxCpu = null, maxGpu = null;
            int loops = 0;
            bool Guard()
            {
                if (cpu || ram)
                {
                    var probe = Task.Run(WindowsReader.Sensors);
                    if (!probe.Wait(1500) || probe.Result.GetValueOrDefault("cpu.tempC") is not double t)
                    { blocked = "无法持续验证 CPU 温度。请先启用受支持的传感器。"; return false; }
                    maxCpu = Math.Max(maxCpu ?? 0, t);
                    if (t >= 85) { blocked = "CPU 已达到保护阈值 85 °C。"; return false; }
                }
                if (gpu)
                {
                    if (nv?.Temperature() is not double t) { blocked = "无法持续验证目标 GPU 温度。"; return false; }
                    maxGpu = Math.Max(maxGpu ?? 0, t);
                    if (t >= 82) { blocked = "GPU 已达到保护阈值 82 °C。"; return false; }
                }
                return true;
            }
            if (!Guard()) return Finish("blocked", blocked!);
            start.Restart();
            linked.CancelAfter(TimeSpan.FromSeconds(seconds));
            try
            {
                while (!linked.IsCancellationRequested)
                {
                    if (!Guard()) return Finish("stopped", blocked!);
                    progress?.Report($"{start.Elapsed.TotalSeconds:0.0} / {seconds} s    ·    {loops} 轮    ·    CPU 峰值 {maxCpu?.ToString() ?? "—"} °C    ·    GPU 峰值 {maxGpu?.ToString() ?? "—"} °C");
                    long until = start.ElapsedMilliseconds + 320;
                    do
                    {
                        linked.Token.ThrowIfCancellationRequested();
                        Task? work = cpu ? Task.Run(() => Processor(parallel, 1, linked.Token), linked.Token) : null;
                        try
                        {
                            if (ram) Fill(data!, loops);
                            if (gpu) cuda!.Cycle(linked.Token);
                        }
                        finally { work?.GetAwaiter().GetResult(); }
                        loops++;
                    } while (start.ElapsedMilliseconds < until);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && linked.IsCancellationRequested) { }
            token.ThrowIfCancellationRequested();
            Add("完整轮次", loops, "轮");
            if (maxGpu != null) Add("GPU 温度峰值", maxGpu.Value, "°C");
            if (maxCpu != null) Add("CPU 温度峰值", maxCpu.Value, "°C");
            return loops == 0 ? Finish("stopped", "时限内未完成任何校验。") : Finish("completed", "本次限时测试已结束，未发现校验错误。");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or PlatformNotSupportedException)
        { return Finish("unavailable", "没有可用的 NVIDIA CUDA 驱动或此设备不支持测试内核。"); }
        catch (InvalidDataException ex) { return Finish("failed", ex.Message); }
        catch (Exception ex) { return Finish("failed", Inventory.Reason(ex)); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint Block(uint seed)
    {
        uint x = seed;
        for (int i = 0; i < 1_000_000; i++) x = unchecked(1664525 * x + 1013904223);
        return x;
    }

    private static double Processor(int workers, int rounds, CancellationToken token)
    {
        long bad = 0;
        var timer = Stopwatch.StartNew();
        Parallel.For(0, workers, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = workers }, worker =>
        {
            for (int k = 0; k < rounds; k++)
            {
                token.ThrowIfCancellationRequested();
                var seed = (uint)(worker * 7 + k);
                var expected = Advance(seed, 1_000_000);
                if (Block(seed) != expected) Interlocked.Increment(ref bad);
            }
        });
        if (bad > 0) throw new InvalidDataException("CPU 整数校验不一致。");
        return workers * rounds / timer.Elapsed.TotalSeconds;
    }
    internal static uint Advance(uint input, int n)
    {
        uint a = 1664525, b = 1013904223;
        unchecked
        {
            while (n > 0)
            {
                if ((n & 1) != 0) input = input * a + b;
                b *= a + 1; a *= a; n >>= 1;
            }
            return input;
        }
    }
    private static void Fill(uint[] a, int round)
    {
        uint seed = unchecked((uint)round * 0x9e3779b1u);
        for (int i = 0; i < a.Length; i++) a[i] = seed ^ (uint)i;
        for (int i = a.Length - 1; i >= 0; i--)
            if (a[i] != (seed ^ (uint)i)) throw new InvalidDataException("内存写入回读不一致。");
    }
}
