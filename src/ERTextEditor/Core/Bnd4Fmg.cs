using System.Buffers.Binary;
using System.Text;

namespace ERTextEditor.Core;

public static class Bnd4Fmg
{
    public readonly record struct PatchResult(
        byte[] OutputBytes,
        int AppliedCount,
        string SourceAlgo,
        string OutputAlgo,
        List<string> TouchedFmgs);

    public static Dictionary<string, Dictionary<int, string>> LoadArchiveFmgs(byte[] rawDcx, OodleNative? oodle)
    {
        byte[] bnd = DcxCodec.Decompress(rawDcx, oodle, out _);
        ValidateBnd4(bnd);

        var result = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        foreach ((string fname, byte[] blob) in EnumerateBnd4Entries(bnd))
        {
            var parsed = ParseFmg(blob);
            if (parsed.Count > 0)
            {
                result[fname] = parsed;
            }
        }
        return result;
    }

    public static Dictionary<int, string> ParseFmg(ReadOnlySpan<byte> data)
    {
        var result = new Dictionary<int, string>();
        if (data.Length < 0x28)
            return result;

        int rangeCount = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x0C, 4));
        long strOffTable = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(0x18, 8));

        for (int i = 0; i < rangeCount; i++)
        {
            int rPos = 0x28 + i * 16;
            int idx = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(rPos, 4));
            int firstId = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(rPos + 4, 4));
            int lastId = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(rPos + 8, 4));

            for (int j = 0; j <= lastId - firstId; j++)
            {
                int offPos = (int)strOffTable + (idx + j) * 8;
                long soff = BinaryPrimitives.ReadInt64LittleEndian(data.Slice(offPos, 8));
                if (soff == 0)
                    continue;

                int p = (int)soff;
                while (p + 1 < data.Length && (data[p] != 0 || data[p + 1] != 0))
                {
                    p += 2;
                }
                string text = Encoding.Unicode.GetString(data.Slice((int)soff, p - (int)soff));
                result[firstId + j] = text;
            }
        }
        return result;
    }

    public static byte[] BuildFmg(Dictionary<int, string> entries, ReadOnlySpan<byte> origHeader)
    {
        var sorted = entries.OrderBy(kv => kv.Key).ToList();
        var ranges = new List<(int FirstId, List<string> Strings)>();

        int? curStart = null;
        var curList = new List<string>();
        foreach (var (tid, txt) in sorted)
        {
            if (curStart is null)
            {
                curStart = tid;
                curList = new List<string> { txt };
            }
            else if (tid == curStart.Value + curList.Count)
            {
                curList.Add(txt);
            }
            else
            {
                ranges.Add((curStart.Value, curList));
                curStart = tid;
                curList = new List<string> { txt };
            }
        }
        if (curStart is not null)
            ranges.Add((curStart.Value, curList));

        int totalStrs = ranges.Sum(r => r.Strings.Count);
        int rangesOff = 0x28;
        int strOffTbl = rangesOff + ranges.Count * 16;
        int strDataStart = strOffTbl + totalStrs * 8;

        using var rangeMs = new MemoryStream(ranges.Count * 16);
        using var strBlobMs = new MemoryStream(totalStrs * 32);
        var offsets = new long[totalStrs];
        int idx = 0;
        Span<byte> tmp16 = stackalloc byte[16];

        foreach ((int firstId, List<string> list) in ranges)
        {
            int lastId = firstId + list.Count - 1;
            BinaryPrimitives.WriteInt32LittleEndian(tmp16.Slice(0, 4), idx);
            BinaryPrimitives.WriteInt32LittleEndian(tmp16.Slice(4, 4), firstId);
            BinaryPrimitives.WriteInt32LittleEndian(tmp16.Slice(8, 4), lastId);
            BinaryPrimitives.WriteUInt32LittleEndian(tmp16.Slice(12, 4), 0);
            rangeMs.Write(tmp16);

            foreach (string txt in list)
            {
                offsets[idx++] = strDataStart + strBlobMs.Position;
                byte[] utf16 = Encoding.Unicode.GetBytes(txt);
                strBlobMs.Write(utf16);
                strBlobMs.WriteByte(0);
                strBlobMs.WriteByte(0);
            }
        }

        int totalSize = strDataStart + (int)strBlobMs.Length;
        int pad = (-totalSize) & 0x3;
        byte[] result = new byte[totalSize + pad];

        origHeader.Slice(0, 0x28).CopyTo(result.AsSpan(0, 0x28));
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(0x04, 4), (uint)(totalSize + pad));
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0x0C, 4), ranges.Count);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0x10, 4), totalStrs);
        BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(0x18, 8), strOffTbl);

        rangeMs.ToArray().CopyTo(result, rangesOff);
        for (int i = 0; i < offsets.Length; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(strOffTbl + i * 8, 8), offsets[i]);
        }
        strBlobMs.ToArray().CopyTo(result, strDataStart);
        return result;
    }

    public static PatchResult PatchMsgBnd(
        byte[] srcRawDcx,
        Dictionary<string, Dictionary<int, string>> fmgOverrides,
        OodleNative? oodle,
        bool preferKrak)
    {
        byte[] bnd = DcxCodec.Decompress(srcRawDcx, oodle, out string srcAlgo);
        ValidateBnd4(bnd);

        int fileCount = BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(0x0C, 4));
        long headerSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x10, 8));
        long entryHeaderSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x20, 8));
        long dataStart = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x28, 8));

        byte[] newHeader = bnd.AsSpan(0, (int)dataStart).ToArray();
        using var payload = new MemoryStream(bnd.Length);
        long curOff = dataStart;

        int applied = 0;
        var touched = new List<string>();
        var remaining = new HashSet<string>(
            fmgOverrides.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key),
            StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < fileCount; i++)
        {
            int o = (int)(headerSize + i * entryHeaderSize);
            long compSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(o + 8, 8));
            uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(bnd.AsSpan(o + 24, 4));
            int nameOffset = BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(o + 32, 4));

            string fname = ReadUtf16Basename(bnd, nameOffset);
            byte[] blob = bnd.AsSpan((int)dataOffset, (int)compSize).ToArray();

            if (TryGetIgnoreCase(fmgOverrides, fname, out var ovMap) && ovMap.Count > 0)
            {
                remaining.Remove(fname);
                var fmg = ParseFmg(blob);
                foreach (var (tid, newTxt) in ovMap)
                {
                    fmg[tid] = newTxt;
                    applied++;
                }
                blob = BuildFmg(fmg, blob);
                touched.Add(fname);
            }

            int pad = (int)((-curOff) & 0xF);
            for (int p = 0; p < pad; p++)
            {
                payload.WriteByte(0);
            }
            curOff += pad;

            BinaryPrimitives.WriteInt64LittleEndian(newHeader.AsSpan(o + 8, 8), blob.Length);
            BinaryPrimitives.WriteInt64LittleEndian(newHeader.AsSpan(o + 16, 8), blob.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(newHeader.AsSpan(o + 24, 4), (uint)curOff);

            payload.Write(blob, 0, blob.Length);
            curOff += blob.Length;
        }

        if (remaining.Count > 0)
            throw new KeyNotFoundException($"FMG tables not found in archive: {string.Join(", ", remaining)}");

        byte[] newBnd = new byte[newHeader.Length + payload.Length];
        Buffer.BlockCopy(newHeader, 0, newBnd, 0, newHeader.Length);
        payload.ToArray().CopyTo(newBnd, newHeader.Length);

        string outAlgo;
        byte[] outputBytes;
        if (preferKrak && oodle is not null && oodle.SupportsCompression)
        {
            outputBytes = DcxCodec.CompressKrak(newBnd, oodle);
            outAlgo = "KRAK";
        }
        else
        {
            outputBytes = DcxCodec.CompressZstd(newBnd);
            outAlgo = "ZSTD";
        }

        // Immediate in-memory round-trip check
        if (touched.Count > 0)
        {
            byte[] rtBnd = DcxCodec.Decompress(outputBytes, oodle, out _);
            var rtMap = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach ((string fn, byte[] bl) in EnumerateBnd4Entries(rtBnd))
            {
                rtMap[fn] = bl;
            }
            foreach (string fn in touched)
            {
                var parsed = ParseFmg(rtMap[fn]);
                TryGetIgnoreCase(fmgOverrides, fn, out var expectedMap);
                foreach (var (tid, expected) in expectedMap!)
                {
                    if (!parsed.TryGetValue(tid, out string? actual) || actual != expected)
                        throw new InvalidDataException($"Round-trip verification failed for {fn}#{tid}.");
                }
            }
        }

        return new PatchResult(outputBytes, applied, srcAlgo, outAlgo, touched);
    }

    private static IEnumerable<(string FileName, byte[] Blob)> EnumerateBnd4Entries(byte[] bnd)
    {
        int fileCount = BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(0x0C, 4));
        long headerSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x10, 8));
        long entryHeaderSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x20, 8));

        for (int i = 0; i < fileCount; i++)
        {
            int o = (int)(headerSize + i * entryHeaderSize);
            long compSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(o + 8, 8));
            uint dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(bnd.AsSpan(o + 24, 4));
            int nameOffset = BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(o + 32, 4));

            string fname = ReadUtf16Basename(bnd, nameOffset);
            byte[] blob = bnd.AsSpan((int)dataOffset, (int)compSize).ToArray();
            yield return (fname, blob);
        }
    }

    private static string ReadUtf16Basename(byte[] bnd, int nameOffset)
    {
        int end = nameOffset;
        while (end + 1 < bnd.Length && (bnd[end] != 0 || bnd[end + 1] != 0))
        {
            end += 2;
        }
        string full = Encoding.Unicode.GetString(bnd, nameOffset, end - nameOffset);
        int slash = full.LastIndexOf('\\');
        return slash >= 0 ? full[(slash + 1)..] : full;
    }

    private static void ValidateBnd4(byte[] bnd)
    {
        if (bnd.Length < 0x30 ||
            bnd[0] != (byte)'B' ||
            bnd[1] != (byte)'N' ||
            bnd[2] != (byte)'D' ||
            bnd[3] != (byte)'4')
        {
            throw new InvalidDataException("Expected BND4 archive inside DCX.");
        }
    }

    private static bool TryGetIgnoreCase(
        Dictionary<string, Dictionary<int, string>> dict,
        string key,
        out Dictionary<int, string> value)
    {
        if (dict.TryGetValue(key, out value!))
            return true;
        foreach (var kv in dict)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }
        value = null!;
        return false;
    }
}
