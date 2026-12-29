using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;

namespace AmberToolbox.Core;

// A private CUDA context is used and disposed on the same worker thread.
internal sealed class CudaProbe : IDisposable
{
    private const string Lib = "nvcuda.dll";
    [DllImport(Lib)] static extern int cuInit(uint flags);
    [DllImport(Lib)] static extern int cuDeviceGet(out int device, int index);
    [DllImport(Lib)] static extern int cuDeviceGetPCIBusId(StringBuilder value, int len, int device);
    [DllImport(Lib)] static extern int cuCtxCreate_v2(out nint ctx, uint flags, int dev);
    [DllImport(Lib)] static extern int cuCtxDestroy_v2(nint ctx);
    [DllImport(Lib)] static extern int cuCtxSynchronize();
    [DllImport(Lib)] static extern int cuMemAlloc_v2(out ulong ptr, nuint bytes);
    [DllImport(Lib)] static extern int cuMemcpyHtoD_v2(ulong dst, nint src, nuint bytes);
    [DllImport(Lib)] static extern int cuMemcpyDtoH_v2(nint dst, ulong src, nuint bytes);
    [DllImport(Lib)] static extern int cuModuleLoadData(out nint module, [MarshalAs(UnmanagedType.LPStr)] string code);
    [DllImport(Lib)] static extern int cuModuleGetFunction(out nint kernel, nint module, string name);
    [DllImport(Lib)] static extern int cuLaunchKernel(nint kernel, uint gx, uint gy, uint gz, uint bx, uint by, uint bz, uint shared, nint stream, nint[] args, nint extra);
    private const int Count = 4 * 1024 * 1024;
    private const int Bytes = Count * 4;
    private readonly uint[] _values = new uint[Count];
    private readonly ulong _ptr;
    private readonly nint _kernel;
    private nint _context, _arg;
    private GCHandle _host;
    public string Bus { get; }
    private const string Code = """
        .version 7.8
        .target sm_75
        .address_size 64
        .visible .entry verify(.param .u64 address)
        {
            .reg .pred p;
            .reg .u32 i,j,v,t;
            .reg .u64 baseptr,off;
            ld.param.u64 baseptr,[address];
            mov.u32 i,%ctaid.x;
            mov.u32 t,%tid.x;
            mad.lo.u32 i,i,256,t;
            mul.wide.u32 off,i,4;
            add.u64 off,off,baseptr;
            ld.global.u32 v,[off];
            mov.u32 j,0;
        loop:
            mad.lo.u32 v,v,1664525,1013904223;
            add.u32 j,j,1;
            setp.lt.u32 p,j,256;
            @p bra loop;
            st.global.u32 [off],v;
            ret;
        }
        """;
    private static void Check(int status)
    {
        if (status != 0) throw new PlatformNotSupportedException($"CUDA {status}");
    }
    public CudaProbe()
    {
        try
        {
            Check(cuInit(0)); Check(cuDeviceGet(out int dev, 0));
            var b = new StringBuilder(32); Check(cuDeviceGetPCIBusId(b, 32, dev)); Bus = b.ToString();
            Check(cuCtxCreate_v2(out _context, 0, dev));
            Check(cuMemAlloc_v2(out _ptr, Bytes));
            Check(cuModuleLoadData(out var module, Code));
            Check(cuModuleGetFunction(out _kernel, module, "verify"));
            _host = GCHandle.Alloc(_values, GCHandleType.Pinned);
            _arg = Marshal.AllocHGlobal(8);
            Marshal.WriteInt64(_arg, (long)_ptr);
        }
        catch { Dispose(); throw; }
    }

    public (double Transfer, double Compute) Cycle(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        for (uint i = 0; i < Count; i++) _values[i] = i;
        var timer = Stopwatch.StartNew();
        Check(cuMemcpyHtoD_v2(_ptr, _host.AddrOfPinnedObject(), Bytes));
        timer.Stop();
        var kernel = Stopwatch.StartNew();
        Check(cuLaunchKernel(_kernel, Count / 256, 1, 1, 256, 1, 1, 0, 0, [_arg], 0));
        Check(cuCtxSynchronize());
        kernel.Stop();
        timer.Start();
        Check(cuMemcpyDtoH_v2(_host.AddrOfPinnedObject(), _ptr, Bytes));
        timer.Stop();
        uint offset = Benchmarks.Advance(0, 256);
        uint step = unchecked(Benchmarks.Advance(1, 256) - offset);
        for (uint i = 0; i < Count; i++)
            if (_values[i] != unchecked(offset + i * step)) throw new InvalidDataException("GPU 计算结果与 CPU 校验值不一致。");
        return (32 / timer.Elapsed.TotalSeconds, Count * 256d / 1e6 / kernel.Elapsed.TotalSeconds);
    }
    public void Dispose()
    {
        if (_context != 0) { cuCtxDestroy_v2(_context); _context = 0; }
        if (_arg != 0) { Marshal.FreeHGlobal(_arg); _arg = 0; }
        if (_host.IsAllocated) _host.Free();
    }
}
