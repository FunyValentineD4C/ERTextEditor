using System.Runtime.InteropServices;

namespace ERTextEditor.Core;

public sealed unsafe class OodleNative : IDisposable
{
    private nint _handle;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate long OodleDecompressDelegate(
        byte* src,
        long srcSize,
        byte* dst,
        long dstSize,
        int fuzzSafe,
        int checkCrc,
        int verbosity,
        nint decBufBase,
        long decBufSize,
        nint fpCallback,
        nint callbackUserData,
        nint decoderMemory,
        long decoderMemorySize,
        int threadPhase);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate long OodleCompressDelegate(
        int compressor,
        byte* rawBuf,
        long rawLen,
        byte* compBuf,
        int level,
        nint opts,
        nint dictBase,
        nint lrm,
        nint scratch,
        long scratchSize);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate long OodleGetBufferSizeDelegate(long rawSize);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint* OodleGetDefaultOptionsDelegate(int compressor, int level);

    private readonly OodleDecompressDelegate _decompress;
    private readonly OodleCompressDelegate? _compress;
    private readonly OodleGetBufferSizeDelegate? _getBufSize;
    private readonly OodleGetDefaultOptionsDelegate? _getDefaultOptions;

    public string DllPath { get; }
    public bool SupportsCompression => _compress is not null && _getBufSize is not null && _getDefaultOptions is not null;

    private OodleNative(nint handle, string dllPath)
    {
        _handle = handle;
        DllPath = dllPath;

        if (!NativeLibrary.TryGetExport(handle, "OodleLZ_Decompress", out nint decPtr))
            throw new EntryPointNotFoundException("OodleLZ_Decompress export not found in " + dllPath);
        _decompress = Marshal.GetDelegateForFunctionPointer<OodleDecompressDelegate>(decPtr);

        if (NativeLibrary.TryGetExport(handle, "OodleLZ_Compress", out nint compPtr) &&
            NativeLibrary.TryGetExport(handle, "OodleLZ_GetCompressedBufferSizeNeeded", out nint bufPtr) &&
            NativeLibrary.TryGetExport(handle, "OodleLZ_CompressOptions_GetDefault", out nint optPtr))
        {
            _compress = Marshal.GetDelegateForFunctionPointer<OodleCompressDelegate>(compPtr);
            _getBufSize = Marshal.GetDelegateForFunctionPointer<OodleGetBufferSizeDelegate>(bufPtr);
            _getDefaultOptions = Marshal.GetDelegateForFunctionPointer<OodleGetDefaultOptionsDelegate>(optPtr);
        }
    }

    public static OodleNative? TryLoad(string? dllPath)
    {
        if (string.IsNullOrWhiteSpace(dllPath) || !File.Exists(dllPath))
            return null;
        if (!NativeLibrary.TryLoad(dllPath, out nint handle))
            return null;
        try
        {
            return new OodleNative(handle, dllPath);
        }
        catch
        {
            NativeLibrary.Free(handle);
            return null;
        }
    }

    public byte[] Decompress(ReadOnlySpan<byte> src, int uncompressedSize)
    {
        byte[] dst = new byte[uncompressedSize];
        fixed (byte* pSrc = src)
        fixed (byte* pDst = dst)
        {
            long got = _decompress(pSrc, src.Length, pDst, uncompressedSize, 1, 0, 0, 0, 0, 0, 0, 0, 0, 3);
            if (got != uncompressedSize)
                throw new InvalidDataException($"OodleLZ_Decompress returned {got}, expected {uncompressedSize}.");
        }
        return dst;
    }

    public byte[] CompressKraken(ReadOnlySpan<byte> raw, int level = 6)
    {
        if (_compress is null || _getBufSize is null || _getDefaultOptions is null)
            throw new NotSupportedException("Loaded oo2core DLL does not export OodleLZ_Compress.");

        long maxNeeded = _getBufSize(raw.Length);
        if (maxNeeded <= 0)
            maxNeeded = raw.Length + 65536;

        uint* defOpts = _getDefaultOptions(8, level);
        uint* opts = stackalloc uint[14];
        for (int i = 0; i < 14; i++)
            opts[i] = defOpts[i];
        // Elden Ring's DCX_KRAK decoder requires independent 256 KB seek chunks (seekChunkReset = 1).
        opts[2] = 1;

        byte[] buf = new byte[maxNeeded];
        long compLen;
        fixed (byte* pRaw = raw)
        fixed (byte* pBuf = buf)
        {
            // Compressor 8 = Kraken, Level 6 = Optimal2
            compLen = _compress(8, pRaw, raw.Length, pBuf, level, (nint)opts, 0, 0, 0, 0);
        }

        if (compLen <= 0 || compLen > buf.Length)
            throw new InvalidDataException($"OodleLZ_Compress failed (returned {compLen}).");

        return buf.AsSpan(0, (int)compLen).ToArray();
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            NativeLibrary.Free(_handle);
            _handle = 0;
        }
    }
}
