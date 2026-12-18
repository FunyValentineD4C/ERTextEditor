using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace ERTextEditor.Core;

public sealed class Bhd5Reader
{
    // Standard open-source RSA public key for Elden Ring Data0.bhd (read-only decryption of local user archives).
    private const string Data0PublicKeyBase64 =
        "MIIBCwKCAQEA9Rju2whruXDVQZpfylVEPeNxm7XgMHcDyaaRUIpXQE0qEo+6Y36L" +
        "P0xpFvL0H0kKxHwpuISsdgrnMHJ/yj4S61MWzhO8y4BQbw/zJehhDSRCecFJmFBz" +
        "3I2JC5FCjoK+82xd9xM5XXdfsdBzRiSghuIHL4qk2WZ/0f/nK5VygeWXn/oLeYBL" +
        "jX1S8wSSASza64JXjt0bP/i6mpV2SLZqKRxo7x2bIQrR1yHNekSF2jBhZIgcbtMB" +
        "xjCywn+7p954wjcfjxB5VWaZ4hGbKhi1bhYPccht4XnGhcUTWO3NmJWslwccjQ4k" +
        "sutLq3uRjLMM0IeTkQO6Pv8/R7UNFtdCWwIERzH8IQ==";

    private readonly struct BhdEntry
    {
        public readonly uint PaddedSize;
        public readonly uint UnpaddedSize;
        public readonly long FileOffset;
        public readonly long AesKeyOffset;

        public BhdEntry(uint paddedSize, uint unpaddedSize, long fileOffset, long aesKeyOffset)
        {
            PaddedSize = paddedSize;
            UnpaddedSize = unpaddedSize;
            FileOffset = fileOffset;
            AesKeyOffset = aesKeyOffset;
        }
    }

    private readonly byte[] _decryptedBhd;
    private readonly string _bdtPath;
    private readonly Dictionary<ulong, BhdEntry> _entries;

    private Bhd5Reader(byte[] decryptedBhd, string bdtPath, Dictionary<ulong, BhdEntry> entries)
    {
        _decryptedBhd = decryptedBhd;
        _bdtPath = bdtPath;
        _entries = entries;
    }

    public static Bhd5Reader Open(string gameDir)
    {
        string bhdPath = Path.Combine(gameDir, "Data0.bhd");
        string bdtPath = Path.Combine(gameDir, "Data0.bdt");
        if (!File.Exists(bhdPath))
            throw new FileNotFoundException("Data0.bhd not found in game directory.", bhdPath);
        if (!File.Exists(bdtPath))
            throw new FileNotFoundException("Data0.bdt not found in game directory.", bdtPath);

        byte[] rawBhd = File.ReadAllBytes(bhdPath);
        byte[] decrypted = DecryptBhd(rawBhd);
        if (decrypted.Length < 0x24 ||
            decrypted[0] != (byte)'B' ||
            decrypted[1] != (byte)'H' ||
            decrypted[2] != (byte)'D' ||
            decrypted[3] != (byte)'5')
        {
            throw new InvalidDataException("Decrypted Data0.bhd does not have a valid BHD5 header.");
        }

        int bucketCount = BinaryPrimitives.ReadInt32LittleEndian(decrypted.AsSpan(0x10, 4));
        int bucketsOffset = BinaryPrimitives.ReadInt32LittleEndian(decrypted.AsSpan(0x14, 4));
        if (bucketCount < 0 || bucketsOffset < 0 || bucketsOffset > decrypted.Length || (long)bucketCount * 8 > decrypted.Length - bucketsOffset)
            throw new InvalidDataException("Invalid BHD5 bucket table bounds.");

        var entries = new Dictionary<ulong, BhdEntry>(capacity: 8192);
        for (int bi = 0; bi < bucketCount; bi++)
        {
            int bPos = bucketsOffset + bi * 8;
            int count = BinaryPrimitives.ReadInt32LittleEndian(decrypted.AsSpan(bPos, 4));
            int offset = BinaryPrimitives.ReadInt32LittleEndian(decrypted.AsSpan(bPos + 4, 4));
            if (count < 0 || offset < 0 || offset > decrypted.Length || (long)count * 40 > decrypted.Length - offset)
                throw new InvalidDataException($"Invalid BHD5 entry table bounds in bucket {bi}.");

            for (int ei = 0; ei < count; ei++)
            {
                int ePos = offset + ei * 40;
                ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(decrypted.AsSpan(ePos, 8));
                uint padded = BinaryPrimitives.ReadUInt32LittleEndian(decrypted.AsSpan(ePos + 8, 4));
                uint unpadded = BinaryPrimitives.ReadUInt32LittleEndian(decrypted.AsSpan(ePos + 12, 4));
                long fileOffset = BinaryPrimitives.ReadInt64LittleEndian(decrypted.AsSpan(ePos + 16, 8));
                long aesOffset = BinaryPrimitives.ReadInt64LittleEndian(decrypted.AsSpan(ePos + 32, 8));
                entries[hash] = new BhdEntry(padded, unpadded, fileOffset, aesOffset);
            }
        }

        return new Bhd5Reader(decrypted, bdtPath, entries);
    }

    public static ulong ComputeErPathHash(string virtualPath)
    {
        string s = virtualPath.Trim().Replace('\\', '/').ToLowerInvariant();
        if (!s.StartsWith('/'))
            s = "/" + s;

        ulong h = 0;
        foreach (char ch in s)
        {
            h = unchecked(h * 0x85UL + ch);
        }
        return h;
    }

    public bool ContainsFile(string virtualPath)
    {
        return _entries.ContainsKey(ComputeErPathHash(virtualPath));
    }

    public bool TryReadFile(string virtualPath, out byte[] data)
    {
        ulong hash = ComputeErPathHash(virtualPath);
        if (!_entries.TryGetValue(hash, out BhdEntry entry))
        {
            data = Array.Empty<byte>();
            return false;
        }

        if (entry.FileOffset < 0 || entry.PaddedSize > Array.MaxLength)
            throw new InvalidDataException($"Invalid BHD5 entry bounds for '{virtualPath}'.");

        byte[] buf = new byte[entry.PaddedSize];
        using (var fs = new FileStream(_bdtPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            fs.Seek(entry.FileOffset, SeekOrigin.Begin);
            fs.ReadExactly(buf, 0, buf.Length);
        }

        if (entry.AesKeyOffset > 0 && entry.AesKeyOffset <= _decryptedBhd.Length - 20)
        {
            int pos = (int)entry.AesKeyOffset;
            byte[] key = _decryptedBhd.AsSpan(pos, 16).ToArray();
            int rangeCount = BinaryPrimitives.ReadInt32LittleEndian(_decryptedBhd.AsSpan(pos + 16, 4));

            if (rangeCount > 0)
            {
                using var aes = Aes.Create();
                aes.Key = key;
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.None;
                using ICryptoTransform decryptor = aes.CreateDecryptor();

                for (int r = 0; r < rangeCount; r++)
                {
                    long rPosLong = (long)pos + 20 + (long)r * 16;
                    if (rPosLong < 0 || rPosLong > _decryptedBhd.Length - 16)
                        break;

                    int rPos = (int)rPosLong;
                    long start = BinaryPrimitives.ReadInt64LittleEndian(_decryptedBhd.AsSpan(rPos, 8));
                    long end = BinaryPrimitives.ReadInt64LittleEndian(_decryptedBhd.AsSpan(rPos + 8, 8));
                    if (start < 0) start = 0;
                    if (end > buf.Length) end = buf.Length;
                    int len = (int)((end - start) & ~0xFL);
                    if (len > 0)
                    {
                        decryptor.TransformBlock(buf, (int)start, len, buf, (int)start);
                    }
                }
            }
        }

        if (entry.UnpaddedSize > 0 && entry.UnpaddedSize < entry.PaddedSize)
        {
            data = buf.AsSpan(0, (int)entry.UnpaddedSize).ToArray();
        }
        else
        {
            data = buf;
        }
        return true;
    }

    public bool TryReadMsgArchive(string lang, string kind, out byte[] data, out string resolvedFileName)
    {
        foreach (string suffix in new[] { "_dlc02", "_dlc01", "" })
        {
            string fileName = $"{kind}{suffix}.msgbnd.dcx";
            string vPath = $"/msg/{lang}/{fileName}";
            if (TryReadFile(vPath, out data))
            {
                resolvedFileName = fileName;
                return true;
            }
        }
        data = Array.Empty<byte>();
        resolvedFileName = $"{kind}_dlc02.msgbnd.dcx";
        return false;
    }

    public List<string> GetAvailableLanguages()
    {
        var result = new List<string>();
        foreach (var lang in TextMetadata.Languages)
        {
            if (ContainsFile($"/msg/{lang.Code}/item_dlc02.msgbnd.dcx") ||
                ContainsFile($"/msg/{lang.Code}/item.msgbnd.dcx"))
            {
                result.Add(lang.Code);
            }
        }
        return result;
    }

    private static byte[] DecryptBhd(byte[] rawBhd)
    {
        (BigInteger modulus, BigInteger exponent) = ParseRsaPublicKey(Convert.FromBase64String(Data0PublicKeyBase64));

        int blockCount = rawBhd.Length / 256;
        using var ms = new MemoryStream(blockCount * 255);
        byte[] block256 = new byte[256];

        for (int off = 0; off + 256 <= rawBhd.Length; off += 256)
        {
            var c = new BigInteger(rawBhd.AsSpan(off, 256), isUnsigned: true, isBigEndian: true);
            var m = BigInteger.ModPow(c, exponent, modulus);
            byte[] dec = m.ToByteArray(isUnsigned: true, isBigEndian: true);

            Array.Clear(block256, 0, 256);
            if (dec.Length <= 256)
            {
                Buffer.BlockCopy(dec, 0, block256, 256 - dec.Length, dec.Length);
            }
            else
            {
                Buffer.BlockCopy(dec, dec.Length - 256, block256, 0, 256);
            }

            // SoulsFormats convention: each 256-byte RSA block holds 255 payload bytes after the leading 0x00.
            ms.Write(block256, 1, 255);
        }

        return ms.ToArray();
    }

    private static (BigInteger Modulus, BigInteger Exponent) ParseRsaPublicKey(byte[] der)
    {
        int pos = 0;
        if (der[pos++] != 0x30) throw new InvalidDataException("Invalid RSA DER SEQUENCE.");
        ReadAsnLength(der, ref pos);

        if (der[pos++] != 0x02) throw new InvalidDataException("Invalid RSA DER modulus INTEGER.");
        int nLen = ReadAsnLength(der, ref pos);
        var modulus = new BigInteger(der.AsSpan(pos, nLen), isUnsigned: true, isBigEndian: true);
        pos += nLen;

        if (der[pos++] != 0x02) throw new InvalidDataException("Invalid RSA DER exponent INTEGER.");
        int eLen = ReadAsnLength(der, ref pos);
        var exponent = new BigInteger(der.AsSpan(pos, eLen), isUnsigned: true, isBigEndian: true);

        return (modulus, exponent);
    }

    private static int ReadAsnLength(byte[] der, ref int pos)
    {
        int b = der[pos++];
        if ((b & 0x80) == 0)
            return b;

        int nBytes = b & 0x7F;
        int len = 0;
        for (int i = 0; i < nBytes; i++)
        {
            len = (len << 8) | der[pos++];
        }
        return len;
    }
}
