using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ZstdSharp;
using ZstdSharp.Unsafe;

namespace ERTextEditor.Core;

public static class DcxCodec
{
    private const int MaxDecompressedSize = 512 * 1024 * 1024;

    public static string PeekAlgorithm(byte[] raw)
    {
        if (raw.Length >= 4 &&
            raw[0] == (byte)'B' &&
            raw[1] == (byte)'N' &&
            raw[2] == (byte)'D' &&
            raw[3] == (byte)'4')
        {
            return "NONE";
        }

        if (raw.Length < 76 ||
            raw[0] != (byte)'D' ||
            raw[1] != (byte)'C' ||
            raw[2] != (byte)'X' ||
            raw[3] != 0)
        {
            return "UNKNOWN";
        }

        int dcpPos = IndexOfTag(raw, "DCP\0"u8);
        if (dcpPos < 0 || dcpPos + 8 > raw.Length)
            return "UNKNOWN";
        return Encoding.ASCII.GetString(raw, dcpPos + 4, 4);
    }

    public static byte[] Decompress(byte[] raw, OodleNative? oodle, out string algo)
    {
        if (raw.Length >= 4 &&
            raw[0] == (byte)'B' &&
            raw[1] == (byte)'N' &&
            raw[2] == (byte)'D' &&
            raw[3] == (byte)'4')
        {
            algo = "NONE";
            return raw;
        }

        if (raw.Length < 76 ||
            raw[0] != (byte)'D' ||
            raw[1] != (byte)'C' ||
            raw[2] != (byte)'X' ||
            raw[3] != 0)
        {
            throw new InvalidDataException("Unsupported file header (expected DCX or BND4).");
        }

        int dcsPos = IndexOfTag(raw, "DCS\0"u8);
        int dcpPos = IndexOfTag(raw, "DCP\0"u8);
        int dcaPos = IndexOfTag(raw, "DCA\0"u8);
        if (dcsPos < 0 || dcpPos < 0 || dcaPos < 0 ||
            dcsPos + 12 > raw.Length || dcpPos + 8 > raw.Length || dcaPos + 8 > raw.Length)
        {
            throw new InvalidDataException("Malformed DCX header (missing or truncated DCS/DCP/DCA).");
        }

        int uncompSize = BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(dcsPos + 4, 4));
        int compSize = BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(dcsPos + 8, 4));
        algo = Encoding.ASCII.GetString(raw, dcpPos + 4, 4);

        int dcaHeaderOffset = BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(dcaPos + 4, 4));
        long payloadStartLong = (long)dcaPos + dcaHeaderOffset;
        if (uncompSize < 0 || uncompSize > MaxDecompressedSize)
            throw new InvalidDataException($"Invalid DCX uncompressed size: {uncompSize}.");
        if (compSize < 0 || dcaHeaderOffset < 0 || payloadStartLong < 0 || payloadStartLong > raw.Length || compSize > raw.Length - payloadStartLong)
            throw new InvalidDataException("DCX compressed payload bounds are invalid.");

        int payloadStart = (int)payloadStartLong;
        ReadOnlySpan<byte> src = raw.AsSpan(payloadStart, compSize);

        byte[] result;
        if (algo == "ZSTD")
        {
            using var decompressor = new Decompressor();
            result = new byte[uncompSize];
            int got = decompressor.Unwrap(src, result);
            if (got != uncompSize)
                throw new InvalidDataException($"ZSTD decompressed {got} bytes, expected {uncompSize}.");
        }
        else if (algo == "KRAK")
        {
            if (oodle is null)
            {
                throw new FileNotFoundException(
                    "KRAK (Oodle) archive requires oo2core_6_win64.dll from your Elden Ring Game folder.");
            }
            result = oodle.Decompress(src, uncompSize);
        }
        else if (algo == "DFLT")
        {
            using var ms = new MemoryStream(src.ToArray());
            using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
            result = new byte[uncompSize];
            zlib.ReadExactly(result, 0, uncompSize);
        }
        else
        {
            throw new NotSupportedException($"Unsupported DCX compression algorithm: {algo}");
        }

        return result;
    }

    public static byte[] CompressKrak(byte[] raw, OodleNative oodle)
    {
        byte[] comp = oodle.CompressKraken(raw, level: 6);
        byte[] hdr = BuildDcxHeader(
            uncompSize: raw.Length,
            compSize: comp.Length,
            algo4: "KRAK"u8,
            param1: 0x20,
            param2: 0x06000000,
            param6: 0x00010100);

        byte[] output = new byte[hdr.Length + comp.Length];
        Buffer.BlockCopy(hdr, 0, output, 0, hdr.Length);
        Buffer.BlockCopy(comp, 0, output, hdr.Length, comp.Length);
        return output;
    }

    public static byte[] CompressZstd(byte[] raw)
    {
        using var compressor = new Compressor(19);
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_windowLog, 16);
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_contentSizeFlag, 0);
        compressor.SetParameter(ZSTD_cParameter.ZSTD_c_checksumFlag, 0);

        byte[] comp = compressor.Wrap(raw).ToArray();
        byte[] hdr = BuildDcxHeader(
            uncompSize: raw.Length,
            compSize: comp.Length,
            algo4: "ZSTD"u8,
            param1: 0x20,
            param2: 0x15000000,
            param6: 0x00010100);

        byte[] output = new byte[hdr.Length + comp.Length];
        Buffer.BlockCopy(hdr, 0, output, 0, hdr.Length);
        Buffer.BlockCopy(comp, 0, output, hdr.Length, comp.Length);
        return output;
    }

    private static byte[] BuildDcxHeader(
        int uncompSize,
        int compSize,
        ReadOnlySpan<byte> algo4,
        uint param1,
        uint param2,
        uint param6)
    {
        byte[] hdr = new byte[76];
        "DCX\0"u8.CopyTo(hdr.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(4, 4), 0x00011000);
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(8, 4), 0x18);
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(12, 4), 0x24);
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(16, 4), 0x44);
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(20, 4), 0x4C);

        "DCS\0"u8.CopyTo(hdr.AsSpan(24, 4));
        BinaryPrimitives.WriteInt32BigEndian(hdr.AsSpan(28, 4), uncompSize);
        BinaryPrimitives.WriteInt32BigEndian(hdr.AsSpan(32, 4), compSize);

        "DCP\0"u8.CopyTo(hdr.AsSpan(36, 4));
        algo4.CopyTo(hdr.AsSpan(40, 4));
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(44, 4), param1);
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(48, 4), param2);
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(64, 4), param6);

        "DCA\0"u8.CopyTo(hdr.AsSpan(68, 4));
        BinaryPrimitives.WriteUInt32BigEndian(hdr.AsSpan(72, 4), 8);
        return hdr;
    }

    private static int IndexOfTag(byte[] raw, ReadOnlySpan<byte> tag)
    {
        return raw.AsSpan(0, Math.Min(raw.Length, 256)).IndexOf(tag);
    }
}
