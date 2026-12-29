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

    public static Module Get(string key) => All.First(m => m.Key == key);
}
