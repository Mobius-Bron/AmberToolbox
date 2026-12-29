using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using System.Media;
using System.Text;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace AmberToolbox.App;

internal static class Microphone
{
    // The test records one short PCM buffer only after the user clicks Start.
    // The native header remains pinned until the driver has returned the buffer.
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint Hz, BytesPerSec;
        public ushort Align, Bits, Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Size, Recorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }
    [DllImport("winmm.dll")] private static extern int waveInOpen(out nint input, uint id, ref WaveFormat format, nint cb, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern int waveInPrepareHeader(nint input, nint block, int size);
    [DllImport("winmm.dll")] private static extern int waveInAddBuffer(nint input, nint block, int size);
    [DllImport("winmm.dll")] private static extern int waveInStart(nint input);
    [DllImport("winmm.dll")] private static extern int waveInReset(nint input);
    [DllImport("winmm.dll")] private static extern int waveInUnprepareHeader(nint input, nint block, int size);
    [DllImport("winmm.dll")] private static extern int waveInClose(nint input);
    private static void Check(int result)
    {
        if (result != 0) throw new InvalidOperationException("无法读取默认麦克风，请检查设备连接和麦克风访问权限。");
    }
    public static byte[] Listen(CancellationToken token)
    {
        WaveFormat format = new() { Tag = 1, Channels = 1, Hz = 16000, BytesPerSec = 32000, Align = 2, Bits = 16 };
        var raw = new byte[96000];
        int size = Marshal.SizeOf<Header>();
        using var signal = new AutoResetEvent(false);
        nint input = 0;
        nint hdr = Marshal.AllocHGlobal(size);
        var buffer = GCHandle.Alloc(raw, GCHandleType.Pinned);
        bool prepared = false;
        try
        {
            Check(waveInOpen(out input, uint.MaxValue, ref format, signal.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000));
            Marshal.StructureToPtr(new Header { Data = buffer.AddrOfPinnedObject(), Size = (uint)raw.Length }, hdr, false);
            Check(waveInPrepareHeader(input, hdr, size)); prepared = true;
            Check(waveInAddBuffer(input, hdr, size)); Check(waveInStart(input));
            for (int i = 0; i < 45; i++)
            {
                token.ThrowIfCancellationRequested();
                signal.WaitOne(100);
                var result = Marshal.PtrToStructure<Header>(hdr);
                if ((result.Flags & 1) != 0 && result.Recorded > 0 && result.Recorded <= raw.Length)
                    return raw[..(int)result.Recorded];
            }
            throw new InvalidOperationException("录音超时，没有收到完整的麦克风缓冲区。");
        }
        finally
        {
            if (input != 0)
            {
                waveInReset(input);
                if (prepared) waveInUnprepareHeader(input, hdr, size);
                waveInClose(input);
            }
            buffer.Free(); Marshal.FreeHGlobal(hdr); Array.Clear(raw);
        }
    }
    public static void Play(byte[] pcm)
    {
        using var memory = new MemoryStream();
        using var stream = new BinaryWriter(memory, Encoding.ASCII, true);
        stream.Write("RIFF"u8); stream.Write(pcm.Length + 36); stream.Write("WAVEfmt "u8); stream.Write(16);
        stream.Write((short)1); stream.Write((short)1); stream.Write(16000); stream.Write(32000);
        stream.Write((short)2); stream.Write((short)16); stream.Write("data"u8); stream.Write(pcm.Length); stream.Write(pcm);
        memory.Position = 0;
        using var sound = new SoundPlayer(memory); sound.PlaySync();
    }
}

public partial class MainWindow
{
    private void MicTest()
    {
        var win = new Window
        {
            Title = "麦克风测试",
            Owner = this,
            Width = 590,
            Height = 295,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Paint(CardBg),
            ResizeMode = ResizeMode.NoResize
        };
        using var life = new CancellationTokenSource();
        byte[]? buffer = null;
        var result = Label("尚未录音", 15, true);
        var play = AsyncButton("回放", async () => { if (buffer is { } data) await Task.Run(() => Microphone.Play(data)); });
        play.IsEnabled = false;
        var start = AsyncButton("开始录音 3 秒", async () =>
        {
            result.Text = "正在录音，请说话…"; play.IsEnabled = false;
            if (buffer != null) Array.Clear(buffer);
            try
            {
                var token = life.Token;
                buffer = await Task.Run(() => Microphone.Listen(token), token);
                if (life.IsCancellationRequested) { Array.Clear(buffer); return; }
                int peak = 0; double sum = 0;
                for (int i = 0; i + 1 < buffer.Length; i += 2)
                {
                    double v = BitConverter.ToInt16(buffer, i);
                    peak = Math.Max(peak, (int)Math.Abs(v)); sum += v * v;
                }
                var rms = Math.Sqrt(sum / Math.Max(1, buffer.Length / 2));
                result.Text = $"峰值 {peak / 327.68:0.0}%    ·    均方根 {rms / 327.68:0.0}%";
                play.IsEnabled = true;
            }
            catch (InvalidOperationException ex) { result.Text = ex.Message; }
        }, true);
        var panel = Stack(Label("默认麦克风", 20, true), Label("点击开始后录制 3 秒，仅在本机内存中回放。关闭窗口即清除，不写文件或上传。", 13, false, Muted),
            Row(start, play, ActionButton("关闭", win.Close)), result);
        panel.Margin = new Thickness(25);
        win.Closed += (_, _) => { life.Cancel(); if (buffer != null) Array.Clear(buffer); };
        win.Content = panel; win.ShowDialog();
    }
}
