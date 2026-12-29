using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
namespace AmberToolbox.Core;

public sealed record PortStats(string Adapter, long SpeedBps, long ReceivedBytes, long SentBytes, long ReceivedErrors, long SentErrors, long Discards);
public sealed record Connection(PortStats[] Interfaces, double? ResolveMs, long?[] PingMs, string? Note)
{
    internal static IEnumerable<NetworkInterface> Links() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up &&
            (n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet)
            && n.Speed > 0 && n.GetIPProperties().UnicastAddresses.Count > 0);
    public double? LossPercent => PingMs.Length == 0 ? null : Math.Round(PingMs.Count(n => !n.HasValue) * 100d / PingMs.Length, 1);
    public double? AverageMs => PingMs.Average();
    public static async Task<Connection> Inspect(string host, CancellationToken token)
    {
        var stats = new List<PortStats>();
        foreach (var n in Links())
        {
            try
            {
                var io = n.GetIPStatistics();
                stats.Add(new(n.Description, n.Speed, io.BytesReceived, io.BytesSent, io.IncomingPacketsWithErrors, io.OutgoingPacketsWithErrors, io.IncomingPacketsDiscarded));
            }
            catch (NetworkInformationException) { }
        }
        if (string.IsNullOrWhiteSpace(host)) return new(stats.ToArray(), null, [], "仅获取本机接口计数，未发送探测包。");
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown || host.Length > 253) throw new ArgumentException("请输入单个主机名或 IP 地址。");
        var watch = Stopwatch.StartNew();
        try
        {
            var address = (await Dns.GetHostAddressesAsync(host, token).WaitAsync(TimeSpan.FromSeconds(5), token)).FirstOrDefault();
            if (address == null) return new(stats.ToArray(), null, [], "解析未返回地址。");
            double? resolve = IPAddress.TryParse(host, out _) ? null : Math.Round(watch.Elapsed.TotalMilliseconds, 2);
            using var ping = new Ping();
            var times = new List<long?>();
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var reply = await ping.SendPingAsync(address, 1200);
                    times.Add(reply.Status == IPStatus.Success ? reply.RoundtripTime : null);
                }
                catch (PingException) { times.Add(null); }
                if (i != 3) await Task.Delay(220, token);
            }
            return new(stats.ToArray(), resolve, times.ToArray(), times.All(t => t == null) ? "未收到 ICMP 响应，目标可能不允许回显。" : null);
        }
        catch (Exception e) when (e is System.Net.Sockets.SocketException or TimeoutException)
        { return new(stats.ToArray(), null, [], "主机名解析失败或超时。"); }
    }

    public string Text() => string.Join("\n", Interfaces.Select(n => $"{n.Adapter}   {n.SpeedBps / 1000000} Mbps\n接收错误 {n.ReceivedErrors}    发送错误 {n.SentErrors}    接收丢弃 {n.Discards}")) +
        (ResolveMs == null ? "" : $"\n主机名解析   {ResolveMs} ms") + (PingMs.Length > 0 ? $"\n平均往返   {AverageMs?.ToString("0.##") ?? "—"} ms     丢包   {LossPercent}%" : "") + "\n" + Note;
}
