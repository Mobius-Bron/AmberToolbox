namespace AmberToolbox.Core;

// Stable keys and raw units are shared by the JSON interface, CLI text and WPF views.
public static class Catalog
{
    public static readonly Module[] All =
    [
        new("cpu", "处理器", "Win32_Processor",
        [
            new("manufacturer","厂商"), new("cores","物理核心","integer"), new("threads","逻辑处理器","integer"),
            new("maxClockMHz","系统报告最高频率","MHz"), new("l2KiB","二级缓存","KiB"),
            new("l3KiB","三级缓存","KiB"), new("socket","处理器插座"), new("status","系统状态")
        ], WindowsReader.Cpu),
        new("memory","内存","Win32_PhysicalMemory + Win32_PhysicalMemoryArray",
        [
            new("capacityBytes","单条容量","bytes"), new("type","内存类型"), new("configuredMTs","配置速率","MT/s"),
            new("ratedMTs","标称速率","MT/s"), new("bank","通道"), new("slot","插槽"),
            new("dataWidthBits","数据位宽","bit"), new("totalWidthBits","总位宽","bit"),
            new("systemSlots","系统总插槽数","integer")
        ], WindowsReader.Memory),
        new("gpu","显卡","Win32_VideoController + display driver registry",
        [
            new("vramBytes","驱动报告显存","bytes"), new("driver","驱动版本"), new("resolution","当前分辨率"),
            new("refreshHz","当前刷新率","Hz"), new("deviceCode","设备状态","deviceCode")
        ], WindowsReader.Gpu),
        new("storage","物理硬盘","MSFT_PhysicalDisk / Win32_DiskDrive",
        [
            new("sizeBytes","物理容量","diskBytes"), new("media","介质类型"), new("bus","接口"),
            new("firmware","固件版本"), new("health","Windows 报告状态")
        ], WindowsReader.Storage),
        new("volumes","磁盘分区","Win32_LogicalDisk",
        [
            new("fileSystem","文件系统"), new("sizeBytes","分区容量","bytes"), new("freeBytes","可用空间","bytes")
        ], WindowsReader.Volumes),
        new("board","主板","Win32_BaseBoard + Win32_BIOS",
        [
            new("manufacturer","制造商"), new("revision","硬件版本"), new("biosVendor","BIOS 厂商"),
            new("biosVersion","BIOS 版本"), new("biosDate","BIOS 日期")
        ], WindowsReader.Board),
        new("network","网络适配器","Win32_NetworkAdapter",
        [
            new("manufacturer","厂商"), new("connection","连接状态"), new("speedBps","当前连接速率","bps"),
            new("deviceCode","设备状态","deviceCode")
        ], WindowsReader.Network),
        new("system","操作系统","Win32_OperatingSystem",
        [
            new("architecture","系统架构"), new("version","系统版本"), new("build","内部版本"),
            new("bootTime","上次启动时间"), new("uptimeSeconds","已运行","seconds"),
            new("usableMemoryBytes","可用物理内存总量","bytes"), new("freeMemoryBytes","当前空闲内存","bytes")
        ], WindowsReader.SystemInfo),
        new("display","显示器","Win32_DesktopMonitor + WmiMonitorID",
        [
            new("manufacturer","厂商代号"), new("year","生产年份","integer"), new("week","生产周","integer")
        ], WindowsReader.Display),
        new("devices","设备异常","Win32_PnPEntity",
        [
            new("deviceCode","设备错误","deviceCode"), new("count","设备条目数","integer"),
            new("description","错误说明"), new("hardware","硬件类型 ID")
        ], WindowsReader.Devices)
    ];

    public static readonly Module[] Extra =
    [
        new("smart","硬盘健康","NVMe SMART / Windows Storage",
        [
            new("disk","物理盘编号","integer"),new("source","数据源"),new("temperature","温度","°C"),
            new("wear","估计寿命消耗","%"),new("spare","可用备用空间","%"),new("warning","严重警告位掩码","integer"),
            new("hours","通电时间","h"),new("cycles","通电次数","integer"),new("unsafe","非正常关机累计","integer"),
            new("mediaErrors","介质错误","integer"),new("errors","错误日志条目","integer"),
            new("readTB","累计读取","TB"),new("writtenTB","累计写入","TB"),new("warningMinutes","警告温度累计","min"),
            new("criticalMinutes","临界温度累计","min"),new("readErrors","未纠正读取错误","integer"),
            new("writeErrors","未纠正写入错误","integer"),new("port","当前存储端口","integer")
        ],WindowsReader.Smart),
        new("drivers","设备驱动","Win32_PnPSignedDriver",
        [new("category","设备类别"),new("vendor","提供商"),new("version","版本"),new("date","日期"),new("signed","已签名"),new("inf","INF 文件")],WindowsReader.Drivers),
        new("peripherals","外设清单","Win32_PnPEntity",
        [new("category","设备类别"),new("vendor","厂商"),new("code","设备状态","deviceCode"),new("id","硬件类型 ID")],WindowsReader.Peripherals),
        new("battery","电池","Win32_Battery / BatteryFullChargedCapacity",
        [new("charge","剩余电量","%"),new("design","设计容量","mWh"),new("full","充满容量","mWh"),new("wear","容量损耗","%"),new("cycles","循环次数","integer")],WindowsReader.Battery),
        new("server","平台与服务器","NUMA / Win32_PhysicalMemoryArray / IPMI",
        [new("numa","NUMA 节点数","integer"),new("groups","处理器组数","integer"),new("sockets","处理器封装数","integer"),new("correction","固件报告纠错类型"),new("ipmi","IPMI 设备状态"),new("controllers","存储控制器")],WindowsReader.Server)
    ];
    public static readonly Module[] Extended = [.. All, .. Extra];
    public static Module Get(string key) => Extended.First(m => m.Key == key);
}
