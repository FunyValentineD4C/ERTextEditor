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

    private readonly struct Bnd4Layout
    {
        public readonly int FileCount;
        public readonly long HeaderSize;
        public readonly long EntryHeaderSize;
        public readonly long DataStart;
        public readonly bool UnicodeNames;
        public readonly bool HasIds;
        public readonly bool HasNames;
        public readonly bool HasLongOffsets;
        public readonly bool HasCompression;
        public readonly int UncompSizeOffset;
        public readonly int DataOffsetPos;
        public readonly int IdOffset;
        public readonly int NameOffsetPos;

        public Bnd4Layout(byte[] bnd)
        {
            ValidateBnd4(bnd);
            bool bigEndian = bnd[0x09] != 0;
            if (bigEndian)
                throw new NotSupportedException("Big-endian BND4 archives are not supported (Elden Ring PC uses little-endian).");

            bool bitBigEndian = bnd[0x0A] != 0;
            FileCount = BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(0x0C, 4));
            HeaderSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x10, 8));
            EntryHeaderSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x20, 8));
            DataStart = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(0x28, 8));
            UnicodeNames = bnd[0x30] != 0;

            byte rawFmt = bnd[0x31];
            byte fmt = bitBigEndian ? ReverseBits(rawFmt) : rawFmt;

            HasIds = (fmt & 0x02) != 0;
            HasNames = (fmt & (0x04 | 0x08)) != 0;
            HasLongOffsets = (fmt & 0x10) != 0;
            HasCompression = (fmt & 0x20) != 0;

            UncompSizeOffset = HasCompression ? 16 : -1;
            DataOffsetPos = HasCompression ? 24 : 16;
            int nextPos = DataOffsetPos + (HasLongOffsets ? 8 : 4);
            IdOffset = HasIds ? nextPos : -1;
            if (HasIds) nextPos += 4;
            NameOffsetPos = HasNames ? nextPos : -1;
            if (HasNames) nextPos += 4;

            if (FileCount < 0 ||
                HeaderSize < 0x40 ||
                EntryHeaderSize < 24 ||
                EntryHeaderSize > int.MaxValue ||
                (long)FileCount > (bnd.Length - HeaderSize) / EntryHeaderSize ||
                EntryHeaderSize < nextPos ||
                DataStart < HeaderSize + FileCount * EntryHeaderSize ||
                DataStart > bnd.Length)
            {
                // Fallback to standard Elden Ring BND4 entry layout (36 bytes) if non-standard header flags were set
                if (FileCount >= 0 &&
                    EntryHeaderSize >= 36 &&
                    HeaderSize >= 0x40 &&
                    (long)FileCount <= (bnd.Length - HeaderSize) / EntryHeaderSize &&
                    DataStart >= HeaderSize + FileCount * EntryHeaderSize &&
                    DataStart <= bnd.Length)
                {
                    HasIds = true;
                    HasNames = true;
                    HasLongOffsets = false;
                    HasCompression = true;
                    UncompSizeOffset = 16;
                    DataOffsetPos = 24;
                    IdOffset = 28;
                    NameOffsetPos = 32;
                }
                else
                {
                    throw new InvalidDataException(
                        $"Invalid BND4 layout: fileCount={FileCount}, headerSize={HeaderSize}, entryHeaderSize={EntryHeaderSize}, dataStart={DataStart}.");
                }
            }
        }

        public (long CompSize, long DataOffset, int EntryId, string FileName) ReadEntryHeader(byte[] bnd, int index)
        {
            int o = checked((int)(HeaderSize + index * EntryHeaderSize));
            long compSize = BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(o + 8, 8));
            long dataOffset = HasLongOffsets
                ? BinaryPrimitives.ReadInt64LittleEndian(bnd.AsSpan(o + DataOffsetPos, 8))
                : BinaryPrimitives.ReadUInt32LittleEndian(bnd.AsSpan(o + DataOffsetPos, 4));
            int entryId = IdOffset >= 0
                ? BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(o + IdOffset, 4))
                : index;
            string fname;
            if (NameOffsetPos >= 0)
            {
                int nameOffset = BinaryPrimitives.ReadInt32LittleEndian(bnd.AsSpan(o + NameOffsetPos, 4));
                fname = ReadBasename(bnd, nameOffset, UnicodeNames);
            }
            else
            {
                fname = $"entry_{entryId}.fmg";
            }
            return (compSize, dataOffset, entryId, fname);
        }

        public void WriteEntryHeader(byte[] newHeader, int index, long compSize, long uncompSize, long dataOffset)
        {
            int o = checked((int)(HeaderSize + index * EntryHeaderSize));
            BinaryPrimitives.WriteInt64LittleEndian(newHeader.AsSpan(o + 8, 8), compSize);
            if (UncompSizeOffset >= 0)
                BinaryPrimitives.WriteInt64LittleEndian(newHeader.AsSpan(o + UncompSizeOffset, 8), uncompSize);
            if (HasLongOffsets)
                BinaryPrimitives.WriteInt64LittleEndian(newHeader.AsSpan(o + DataOffsetPos, 8), dataOffset);
            else
                BinaryPrimitives.WriteUInt32LittleEndian(newHeader.AsSpan(o + DataOffsetPos, 4), checked((uint)dataOffset));
        }

        private static byte ReverseBits(byte b)
        {
            byte r = 0;
            for (int i = 0; i < 8; i++)
            {
                r = (byte)((r << 1) | ((b >> i) & 1));
            }
            return r;
        }
    }

    public static Dictionary<string, Dictionary<int, string>> LoadArchiveFmgs(byte[] rawDcx, OodleNative? oodle)
    {
        return LoadArchiveFmgs(rawDcx, oodle, out _);
    }

    public static Dictionary<string, Dictionary<int, string>> LoadArchiveFmgs(
        byte[] rawDcx,
        OodleNative? oodle,
        out List<string> fmgNamesInOrder)
    {
        byte[] bnd = DcxCodec.Decompress(rawDcx, oodle, out _);
        var layout = new Bnd4Layout(bnd);

        var result = new Dictionary<string, Dictionary<int, string>>(StringComparer.OrdinalIgnoreCase);
        fmgNamesInOrder = new List<string>(layout.FileCount);
        foreach ((string fname, byte[] blob) in EnumerateBnd4Entries(bnd, layout))
        {
            fmgNamesInOrder.Add(fname);
            byte[] fmgBytes = UnwrapInnerDcxIfNeeded(blob, oodle, out _);
            var parsed = ParseFmg(fmgBytes);
            if (parsed.Count > 0 || fname.EndsWith(".fmg", StringComparison.OrdinalIgnoreCase))
            {
                result[fname] = parsed;
            }
        }
        return result;
    }

    public static Dictionary<string, byte[]> LoadRawEntries(
        byte[] rawArchiveBytes,
        OodleNative? oodle,
        IReadOnlySet<string>? fileNameFilter = null)
    {
        byte[] bnd = DcxCodec.Decompress(rawArchiveBytes, oodle, out _);
        var layout = new Bnd4Layout(bnd);
        var result = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < layout.FileCount; i++)
        {
            var (compSize, dataOffset, _, fname) = layout.ReadEntryHeader(bnd, i);
            if (fileNameFilter is not null && !fileNameFilter.Contains(fname))
                continue;
            if (dataOffset < 0 || compSize < 0 || compSize > int.MaxValue || dataOffset > bnd.Length || compSize > bnd.Length - dataOffset)
                throw new InvalidDataException($"BND4 entry '{fname}' points outside archive bounds.");

            byte[] blob = bnd.AsSpan((int)dataOffset, (int)compSize).ToArray();
            result[fname] = UnwrapInnerDcxIfNeeded(blob, oodle, out _);
        }
        return result;
    }

    public static Dictionary<int, string> ParseFmg(ReadOnlySpan<byte> data)
    {
        var result = new Dictionary<int, string>();
        if (data.Length < 0x1C)
            return result;

        byte version = data[0x02];
        bool isV1 = version == 1;
        int minHeader = isV1 ? 0x1C : 0x28;
        if (data.Length < minHeader)
            return result;

        int rangeCount = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x0C, 4));
        int strCount = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x10, 4));
        long strOffTable = isV1
            ? BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x14, 4))
            : BinaryPrimitives.ReadInt64LittleEndian(data.Slice(0x18, 8));

        if (rangeCount <= 0 || strCount <= 0 || strOffTable < minHeader || strOffTable > data.Length)
            return result;

        int rangeSize = isV1 ? 12 : 16;
        int offSize = isV1 ? 4 : 8;

        for (int i = 0; i < rangeCount; i++)
        {
            long rPosLong = (long)minHeader + (long)i * rangeSize;
            if (rPosLong + 12 > data.Length)
                break;

            int rPos = (int)rPosLong;
            int idx = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(rPos, 4));
            int firstId = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(rPos + 4, 4));
            int lastId = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(rPos + 8, 4));
            if (idx < 0 || lastId < firstId)
                continue;

            long count = (long)lastId - firstId + 1;
            for (long j = 0; j < count; j++)
            {
                long offPosLong = strOffTable + ((long)idx + j) * offSize;
                if (offPosLong < 0 || offPosLong > data.Length - offSize)
                    break;

                int offPos = (int)offPosLong;
                long soff = isV1
                    ? BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offPos, 4))
                    : BinaryPrimitives.ReadInt64LittleEndian(data.Slice(offPos, 8));

                if (soff <= 0 || soff >= data.Length - 1)
                    continue;

                int start = (int)soff;
                int p = start;
                while (p + 1 < data.Length && (data[p] != 0 || data[p + 1] != 0))
                {
                    p += 2;
                }
                string text = Encoding.Unicode.GetString(data.Slice(start, p - start));
                result[(int)(firstId + j)] = text;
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
        foreach (var (tid, rawTxt) in sorted)
        {
            // Never allow embedded NUL characters inside UTF-16 FMG blobs.
            string txt = rawTxt.Contains('\0') ? rawTxt.Replace("\0", "") : rawTxt;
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

        if (origHeader.Length >= 0x28 && origHeader[0x02] == 2)
        {
            origHeader.Slice(0, 0x28).CopyTo(result.AsSpan(0, 0x28));
        }
        else
        {
            // Synthesize standard Elden Ring FMG v2 header (e.g. if upgrading a v1 or stub FMG)
            result[0x02] = 0x02;
            result[0x08] = 0x01;
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0x14, 4), -1);
        }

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
        bool preferKrak,
        bool ignoreMissingFmgs = false,
        Dictionary<string, HashSet<int>>? fmgDeletions = null)
    {
        byte[] bnd = DcxCodec.Decompress(srcRawDcx, oodle, out string srcAlgo);
        var layout = new Bnd4Layout(bnd);

        byte[] newHeader = bnd.AsSpan(0, (int)layout.DataStart).ToArray();
        using var payload = new MemoryStream(bnd.Length);
        long curOff = layout.DataStart;

        int applied = 0;
        var touched = new List<string>();
        var remaining = new HashSet<string>(
            fmgOverrides.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key),
            StringComparer.OrdinalIgnoreCase);
        if (fmgDeletions is not null)
        {
            foreach (var kv in fmgDeletions)
            {
                if (kv.Value.Count > 0)
                    remaining.Add(kv.Key);
            }
        }

        for (int i = 0; i < layout.FileCount; i++)
        {
            var (compSize, dataOffset, _, fname) = layout.ReadEntryHeader(bnd, i);
            if (dataOffset < 0 || compSize < 0 || compSize > int.MaxValue || dataOffset > bnd.Length || compSize > bnd.Length - dataOffset)
                throw new InvalidDataException($"BND4 entry '{fname}' points outside archive bounds.");

            byte[] blob = bnd.AsSpan((int)dataOffset, (int)compSize).ToArray();

            bool hasOv = TryGetIgnoreCase(fmgOverrides, fname, out var ovMap) && ovMap.Count > 0;
            bool hasDel = fmgDeletions is not null && TryGetIgnoreCase(fmgDeletions, fname, out var delSet) && delSet.Count > 0;

            if (hasOv || hasDel)
            {
                remaining.Remove(fname);
                byte[] unwrapped = UnwrapInnerDcxIfNeeded(blob, oodle, out string? innerAlgo);
                var fmg = ParseFmg(unwrapped);
                if (hasOv)
                {
                    foreach (var (tid, newTxt) in ovMap)
                    {
                        fmg[tid] = newTxt;
                        applied++;
                    }
                }
                if (hasDel)
                {
                    TryGetIgnoreCase(fmgDeletions!, fname, out var delTargets);
                    foreach (int delTid in delTargets!)
                    {
                        if (fmg.Remove(delTid))
                            applied++;
                    }
                }
                byte[] built = BuildFmg(fmg, unwrapped);
                blob = RewrapInnerDcxIfNeeded(built, innerAlgo, oodle);
                touched.Add(fname);
            }

            int pad = (int)((-curOff) & 0xF);
            for (int p = 0; p < pad; p++)
            {
                payload.WriteByte(0);
            }
            curOff += pad;

            layout.WriteEntryHeader(newHeader, i, blob.Length, blob.Length, curOff);

            payload.Write(blob, 0, blob.Length);
            curOff += blob.Length;
        }

        if (!ignoreMissingFmgs && remaining.Count > 0)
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
            var rtLayout = new Bnd4Layout(rtBnd);
            var rtMap = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach ((string fn, byte[] bl) in EnumerateBnd4Entries(rtBnd, rtLayout))
            {
                rtMap[fn] = bl;
            }
            foreach (string fn in touched)
            {
                byte[] unwrapped = UnwrapInnerDcxIfNeeded(rtMap[fn], oodle, out _);
                var parsed = ParseFmg(unwrapped);
                HashSet<int>? delCheck = null;
                if (fmgDeletions is not null)
                    TryGetIgnoreCase(fmgDeletions, fn, out delCheck);

                if (TryGetIgnoreCase(fmgOverrides, fn, out var expectedMap))
                {
                    foreach (var (tid, expected) in expectedMap)
                    {
                        if (delCheck is not null && delCheck.Contains(tid))
                            continue;
                        string normExpected = expected.Contains('\0') ? expected.Replace("\0", "") : expected;
                        if (!parsed.TryGetValue(tid, out string? actual) || actual != normExpected)
                            throw new InvalidDataException($"Round-trip verification failed for {fn}#{tid}.");
                    }
                }
                if (delCheck is not null)
                {
                    foreach (int delTid in delCheck)
                    {
                        if (parsed.ContainsKey(delTid))
                            throw new InvalidDataException($"Round-trip deletion check failed for {fn}#{delTid}.");
                    }
                }
            }
        }

        return new PatchResult(outputBytes, applied, srcAlgo, outAlgo, touched);
    }

    private static IEnumerable<(string FileName, byte[] Blob)> EnumerateBnd4Entries(byte[] bnd, Bnd4Layout layout)
    {
        for (int i = 0; i < layout.FileCount; i++)
        {
            var (compSize, dataOffset, _, fname) = layout.ReadEntryHeader(bnd, i);
            if (dataOffset < 0 || compSize < 0 || compSize > int.MaxValue || dataOffset > bnd.Length || compSize > bnd.Length - dataOffset)
                throw new InvalidDataException($"BND4 entry '{fname}' points outside archive bounds.");

            byte[] blob = bnd.AsSpan((int)dataOffset, (int)compSize).ToArray();
            yield return (fname, blob);
        }
    }

    private static byte[] UnwrapInnerDcxIfNeeded(byte[] blob, OodleNative? oodle, out string? innerAlgo)
    {
        if (blob.Length >= 76 && blob[0] == (byte)'D' && blob[1] == (byte)'C' && blob[2] == (byte)'X' && blob[3] == 0)
        {
            byte[] dec = DcxCodec.Decompress(blob, oodle, out string algo);
            innerAlgo = algo;
            return dec;
        }
        innerAlgo = null;
        return blob;
    }

    private static byte[] RewrapInnerDcxIfNeeded(byte[] built, string? innerAlgo, OodleNative? oodle)
    {
        if (innerAlgo is null || innerAlgo == "NONE")
            return built;
        if (innerAlgo == "KRAK" && oodle is not null && oodle.SupportsCompression)
            return DcxCodec.CompressKrak(built, oodle);
        return DcxCodec.CompressZstd(built);
    }

    private static string ReadBasename(byte[] bnd, int nameOffset, bool unicode)
    {
        if (nameOffset < 0 || nameOffset >= bnd.Length)
            return "unknown.fmg";

        string full;
        if (unicode)
        {
            int end = nameOffset;
            while (end + 1 < bnd.Length && (bnd[end] != 0 || bnd[end + 1] != 0))
            {
                end += 2;
            }
            full = Encoding.Unicode.GetString(bnd, nameOffset, end - nameOffset);
        }
        else
        {
            int end = nameOffset;
            while (end < bnd.Length && bnd[end] != 0)
            {
                end++;
            }
            full = Encoding.UTF8.GetString(bnd, nameOffset, end - nameOffset);
        }

        int slash = Math.Max(full.LastIndexOf('\\'), full.LastIndexOf('/'));
        return slash >= 0 ? full[(slash + 1)..] : full;
    }

    private static void ValidateBnd4(byte[] bnd)
    {
        if (bnd.Length < 0x40 ||
            bnd[0] != (byte)'B' ||
            bnd[1] != (byte)'N' ||
            bnd[2] != (byte)'D' ||
            bnd[3] != (byte)'4')
        {
            throw new InvalidDataException("Expected BND4 archive inside DCX.");
        }
    }

    private static bool TryGetIgnoreCase<T>(
        Dictionary<string, T> dict,
        string key,
        out T value)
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
        value = default!;
        return false;
    }
}
