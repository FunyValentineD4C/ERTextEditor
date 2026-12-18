using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ERTextEditor.Core;

public sealed unsafe class OodleNative : IDisposable
{
    private sealed class SafeLibraryHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SafeLibraryHandle(nint handle) : base(ownsHandle: true)
        {
            SetHandle(handle);
        }

        protected override bool ReleaseHandle()
        {
            NativeLibrary.Free(handle);
            return true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OodleCompressOptions
    {
        public int Unused0;
        public int MinMatchLen;
        public int SeekChunkReset;
        public int SeekChunkLen;
        public int Profile;
        public int DictionarySize;
        public int SpaceSpeedTradeoffBytes;
        public int MaxHuffmansPerChunk;
        public int SendQuantumCRCs;
        public int MaxLocalDictionarySize;
        public int MakeLongRangeMatcher;
        public int MatchTableSizeLog2;
        public int Jobify;
        public int Reserved13;
    }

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
        OodleCompressOptions* opts,
        nint dictBase,
        nint lrm,
        nint scratch,
        long scratchSize);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate long OodleGetBufferSizeDelegate(long rawSize);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate OodleCompressOptions* OodleGetDefaultOptionsDelegate(int compressor, int level);

    private readonly SafeLibraryHandle _libraryHandle;
    private readonly OodleDecompressDelegate _decompress;
    private readonly OodleCompressDelegate? _compress;
    private readonly OodleGetBufferSizeDelegate? _getBufSize;
    private readonly OodleGetDefaultOptionsDelegate? _getDefaultOptions;

    public string DllPath { get; }
    public bool SupportsCompression => _compress is not null && _getBufSize is not null && _getDefaultOptions is not null;

    private OodleNative(nint handle, string dllPath)
    {
        _libraryHandle = new SafeLibraryHandle(handle);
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
        if (uncompressedSize < 0)
            throw new ArgumentOutOfRangeException(nameof(uncompressedSize), "Uncompressed size cannot be negative.");
        if (uncompressedSize == 0)
            return Array.Empty<byte>();
        if (src.IsEmpty)
            throw new InvalidDataException("Compressed Oodle buffer is empty.");

        bool addedRef = false;
        try
        {
            _libraryHandle.DangerousAddRef(ref addedRef);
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
        finally
        {
            if (addedRef)
                _libraryHandle.DangerousRelease();
        }
    }

    public byte[] CompressKraken(ReadOnlySpan<byte> raw, int level = 6)
    {
        if (_compress is null || _getBufSize is null || _getDefaultOptions is null)
            throw new NotSupportedException("Loaded oo2core DLL does not export OodleLZ_Compress.");
        if (raw.IsEmpty)
            throw new ArgumentException("Input buffer cannot be empty.", nameof(raw));

        bool addedRef = false;
        try
        {
            _libraryHandle.DangerousAddRef(ref addedRef);

            long maxNeeded = _getBufSize(raw.Length);
            if (maxNeeded <= 0)
                maxNeeded = (long)raw.Length + 65536;
            if (maxNeeded > Array.MaxLength)
                throw new InvalidDataException($"Oodle buffer requirement ({maxNeeded}) exceeds maximum array size.");

            OodleCompressOptions* defOpts = _getDefaultOptions(8, level);
            if (defOpts is null)
                throw new InvalidOperationException("OodleLZ_CompressOptions_GetDefault returned null.");

            OodleCompressOptions opts = *defOpts;
            // Elden Ring's DCX_KRAK decoder requires independent 256 KB seek chunks (seekChunkReset = 1).
            opts.SeekChunkReset = 1;

            byte[] buf = new byte[(int)maxNeeded];
            long compLen;
            fixed (byte* pRaw = raw)
            fixed (byte* pBuf = buf)
            {
                // Compressor 8 = Kraken, Level 6 = Optimal2
                compLen = _compress(8, pRaw, raw.Length, pBuf, level, &opts, 0, 0, 0, 0);
            }

            if (compLen <= 0 || compLen > buf.Length || compLen > int.MaxValue)
                throw new InvalidDataException($"OodleLZ_Compress failed (returned {compLen}).");

            return buf.AsSpan(0, (int)compLen).ToArray();
        }
        finally
        {
            if (addedRef)
                _libraryHandle.DangerousRelease();
        }
    }

    public void Dispose()
    {
        _libraryHandle.Dispose();
    }
}
