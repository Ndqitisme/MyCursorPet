using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using MyCursorPet.Native;

namespace MyCursorPet.Skin;

/// <summary>
/// Read-only random-access reader for the compact content-addressed `skins.mcpk` archive
/// bundled inside the single-file Windows executable.
/// Holds an open read handle so Windows temp cleanup cannot remove it while running,
/// keeps only the ~8 KB directory index in RAM, and decompresses only the single active skin on demand.
/// </summary>
internal sealed class McpkSkinArchive : IDisposable
{
    public const string ArchivePrefix = "mcpk://";
    private const uint MagicMcpk = 0x4B50434Du; // "MCPK" little-endian
    private const ushort SupportedVersion = 1;
    private const int MaxDirectoryRawBytes = 4 * 1024 * 1024;
    private const int MaxBlobRawBytes = 32 * 1024 * 1024;

    internal const byte CodecRaw = 0;
    internal const byte CodecBrotli = 1;
    internal const byte CodecPalettedImageBrotli = 2;
    internal const byte CodecDeltaPcmWavBrotli = 3;

    private readonly record struct BlobMeta(uint Offset, uint CompLen, uint RawLen, byte Codec);

    private sealed class SkinRecord
    {
        public required SkinDescriptor Descriptor { get; init; }
        public required Dictionary<string, uint> Entries { get; init; }
    }

    private readonly FileStream _stream;
    private readonly object _ioLock = new();
    private readonly BlobMeta[] _blobs;
    private readonly Dictionary<string, SkinRecord> _skins;
    private readonly List<SkinDescriptor> _descriptors;
    private bool _disposed;

    public string ArchivePath { get; }
    public IReadOnlyList<SkinDescriptor> Descriptors => _descriptors;

    private McpkSkinArchive(string path, FileStream stream, BlobMeta[] blobs, Dictionary<string, SkinRecord> skins, List<SkinDescriptor> descriptors)
    {
        ArchivePath = path;
        _stream = stream;
        _blobs = blobs;
        _skins = skins;
        _descriptors = descriptors;
    }

    public static McpkSkinArchive? TryOpen(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        FileStream? fs = null;
        try
        {
            fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length < 18)
            {
                fs.Dispose();
                return null;
            }

            Span<byte> hdr = stackalloc byte[18];
            if (!ReadExact(fs, hdr))
            {
                fs.Dispose();
                return null;
            }

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(hdr[0..4]);
            ushort version = BinaryPrimitives.ReadUInt16LittleEndian(hdr[4..6]);
            uint dirOffset = BinaryPrimitives.ReadUInt32LittleEndian(hdr[6..10]);
            uint dirCompLen = BinaryPrimitives.ReadUInt32LittleEndian(hdr[10..14]);
            uint dirRawLen = BinaryPrimitives.ReadUInt32LittleEndian(hdr[14..18]);

            if (magic != MagicMcpk || version != SupportedVersion ||
                dirRawLen == 0 || dirRawLen > MaxDirectoryRawBytes ||
                (long)dirOffset + dirCompLen > fs.Length)
            {
                fs.Dispose();
                return null;
            }

            byte[] dirComp = new byte[dirCompLen];
            fs.Position = dirOffset;
            if (!ReadExact(fs, dirComp))
            {
                fs.Dispose();
                return null;
            }

            byte[] dirRaw = DecompressBrotliExact(dirComp, (int)dirRawLen);
            var (blobs, skins, descriptors) = ParseDirectory(dirRaw, fs.Length);
            return new McpkSkinArchive(path, fs, blobs, skins, descriptors);
        }
        catch
        {
            fs?.Dispose();
            return null;
        }
    }

    public bool HasSkin(string skinId) => _skins.ContainsKey(skinId);

    public bool TryGetEntryBytes(string skinId, string relativePath, out byte[] rawBytes, out byte codec)
    {
        rawBytes = [];
        codec = 0;
        if (_disposed) return false;
        if (!_skins.TryGetValue(skinId, out var rec)) return false;

        string norm = NormalizePath(relativePath);
        if (!rec.Entries.TryGetValue(norm, out uint blobIdx) || blobIdx >= (uint)_blobs.Length)
            return false;

        var meta = _blobs[blobIdx];
        if (meta.RawLen > MaxBlobRawBytes)
            return false;

        byte[] compBuf = new byte[meta.CompLen];
        lock (_ioLock)
        {
            if (_disposed) return false;
            _stream.Position = meta.Offset;
            if (!ReadExact(_stream, compBuf))
                return false;
        }

        codec = meta.Codec;
        rawBytes = meta.Codec == CodecRaw
            ? compBuf
            : DecompressBrotliExact(compBuf, (int)meta.RawLen);
        return true;
    }

    public string? ReadUtf8Text(string skinId, string relativePath)
    {
        if (!TryGetEntryBytes(skinId, relativePath, out var bytes, out _))
            return null;
        return Encoding.UTF8.GetString(bytes);
    }

    public PArgbImage? LoadImage(string skinId, string relativePath)
    {
        if (!TryGetEntryBytes(skinId, relativePath, out var bytes, out byte codec))
            return null;

        if (codec == CodecPalettedImageBrotli)
            return DecodePalettedImage(bytes);

        using var ms = new MemoryStream(bytes, writable: false);
        var (img, _, _) = StreamingPngLoader.LoadPremultipliedXY(ms, 2_000_000L);
        return img;
    }

    public byte[]? LoadWavBytes(string skinId, string relativePath)
    {
        if (!TryGetEntryBytes(skinId, relativePath, out var bytes, out byte codec))
            return null;

        return codec == CodecDeltaPcmWavBrotli
            ? DecodeDeltaPcmWav(bytes)
            : bytes;
    }

    internal static PArgbImage DecodePalettedImage(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 6)
            throw new InvalidDataException("Truncated paletted image header.");

        int w = BinaryPrimitives.ReadUInt16LittleEndian(payload[0..2]);
        int h = BinaryPrimitives.ReadUInt16LittleEndian(payload[2..4]);
        int palCount = BinaryPrimitives.ReadUInt16LittleEndian(payload[4..6]);
        if (w <= 0 || h <= 0 || palCount <= 0 || palCount > 256)
            throw new InvalidDataException($"Invalid paletted image dimensions ({w}x{h}, pal={palCount}).");

        int palBytes = palCount * 4;
        long pixelCount = (long)w * h;
        if (6L + palBytes + pixelCount > payload.Length)
            throw new InvalidDataException("Truncated paletted image body.");

        uint[] palette = new uint[256];
        var palSpan = MemoryMarshal.Cast<byte, uint>(payload.Slice(6, palBytes));
        palSpan.CopyTo(palette);

        byte[] dst = new byte[checked((int)(pixelCount * 4L))];
        var dstU32 = MemoryMarshal.Cast<byte, uint>(dst.AsSpan());
        var indices = payload.Slice(6 + palBytes, (int)pixelCount);
        for (int i = 0; i < indices.Length; i++)
            dstU32[i] = palette[indices[i]];

        return new PArgbImage(w, h, dst);
    }

    internal static byte[] DecodeDeltaPcmWav(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 12)
            throw new InvalidDataException("Truncated delta WAV header.");

        int headerLen = BinaryPrimitives.ReadInt32LittleEndian(payload[0..4]);
        int sampleCount = BinaryPrimitives.ReadInt32LittleEndian(payload[4..8]);
        int tailLen = BinaryPrimitives.ReadInt32LittleEndian(payload[8..12]);
        long needed = 12L + headerLen + (long)sampleCount * 2L + tailLen;
        if (headerLen < 0 || sampleCount < 0 || tailLen < 0 || needed > payload.Length)
            throw new InvalidDataException("Invalid delta WAV layout.");

        int outLen = checked(headerLen + sampleCount * 2 + tailLen);
        byte[] wav = new byte[outLen];
        payload.Slice(12, headerLen).CopyTo(wav.AsSpan(0, headerLen));

        var hi = payload.Slice(12 + headerLen, sampleCount);
        var lo = payload.Slice(12 + headerLen + sampleCount, sampleCount);

        short sample = 0;
        int outPos = headerLen;
        for (int i = 0; i < sampleCount; i++)
        {
            short delta = unchecked((short)((hi[i] << 8) | lo[i]));
            sample = unchecked((short)(sample + delta));
            BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(outPos, 2), sample);
            outPos += 2;
        }

        if (tailLen > 0)
            payload.Slice(12 + headerLen + sampleCount * 2, tailLen).CopyTo(wav.AsSpan(outPos, tailLen));

        return wav;
    }

    private static (BlobMeta[] Blobs, Dictionary<string, SkinRecord> Skins, List<SkinDescriptor> Descriptors) ParseDirectory(byte[] dirRaw, long fileLength)
    {
        int pos = 0;
        uint blobCount = ReadU32(dirRaw, ref pos);
        if (blobCount > 100_000)
            throw new InvalidDataException("Excessive blob count in MCPK directory.");

        var blobs = new BlobMeta[blobCount];
        for (uint i = 0; i < blobCount; i++)
        {
            uint off = ReadU32(dirRaw, ref pos);
            uint compLen = ReadU32(dirRaw, ref pos);
            uint rawLen = ReadU32(dirRaw, ref pos);
            byte codec = ReadByte(dirRaw, ref pos);
            if ((long)off + compLen > fileLength)
                throw new InvalidDataException("MCPK blob offset out of file bounds.");
            blobs[i] = new BlobMeta(off, compLen, rawLen, codec);
        }

        ushort skinCount = ReadU16(dirRaw, ref pos);
        var skins = new Dictionary<string, SkinRecord>(skinCount, StringComparer.OrdinalIgnoreCase);
        var descriptors = new List<SkinDescriptor>(skinCount);

        for (int s = 0; s < skinCount; s++)
        {
            string id = Read7BitStr(dirRaw, ref pos);
            string nameVi = Read7BitStr(dirRaw, ref pos);
            string nameEn = Read7BitStr(dirRaw, ref pos);
            string descVi = Read7BitStr(dirRaw, ref pos);
            string descEn = Read7BitStr(dirRaw, ref pos);
            ushort entryCount = ReadU16(dirRaw, ref pos);

            var entries = new Dictionary<string, uint>(entryCount, StringComparer.OrdinalIgnoreCase);
            for (int e = 0; e < entryCount; e++)
            {
                string rel = NormalizePath(Read7BitStr(dirRaw, ref pos));
                uint blobIdx = ReadU32(dirRaw, ref pos);
                entries[rel] = blobIdx;
            }

            if (!SkinLoader.IsValidSkinId(id)) continue;

            var desc = new SkinDescriptor(
                id,
                ArchivePrefix + id,
                new LocalizedText { ["vi"] = nameVi, ["en"] = nameEn },
                new LocalizedText { ["vi"] = descVi, ["en"] = descEn },
                IsPhase0Fallback: false);

            skins[id] = new SkinRecord { Descriptor = desc, Entries = entries };
            descriptors.Add(desc);
        }

        return (blobs, skins, descriptors);
    }

    private static byte[] DecompressBrotliExact(byte[] compressed, int expectedRawLen)
    {
        byte[] output = new byte[expectedRawLen];
        using var src = new MemoryStream(compressed, writable: false);
        using var br = new BrotliStream(src, CompressionMode.Decompress);
        int readTotal = 0;
        while (readTotal < expectedRawLen)
        {
            int n = br.Read(output, readTotal, expectedRawLen - readTotal);
            if (n <= 0) break;
            readTotal += n;
        }
        if (readTotal != expectedRawLen)
            throw new InvalidDataException($"Brotli stream size mismatch ({readTotal} != {expectedRawLen}).");
        return output;
    }

    private static string NormalizePath(string rel)
    {
        string norm = rel.Replace('\\', '/').TrimStart('/');
        while (norm.StartsWith("./", StringComparison.Ordinal))
            norm = norm[2..];
        return norm;
    }

    private static byte ReadByte(byte[] buf, ref int pos)
    {
        if (pos >= buf.Length) throw new EndOfStreamException();
        return buf[pos++];
    }

    private static ushort ReadU16(byte[] buf, ref int pos)
    {
        if (pos + 2 > buf.Length) throw new EndOfStreamException();
        ushort v = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(pos, 2));
        pos += 2;
        return v;
    }

    private static uint ReadU32(byte[] buf, ref int pos)
    {
        if (pos + 4 > buf.Length) throw new EndOfStreamException();
        uint v = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(pos, 4));
        pos += 4;
        return v;
    }

    private static string Read7BitStr(byte[] buf, ref int pos)
    {
        int len = 0, shift = 0;
        while (true)
        {
            byte b = ReadByte(buf, ref pos);
            len |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
            if (shift > 28) throw new InvalidDataException("Invalid 7-bit string length.");
        }
        if (pos + len > buf.Length) throw new EndOfStreamException();
        string s = Encoding.UTF8.GetString(buf, pos, len);
        pos += len;
        return s;
    }

    private static bool ReadExact(Stream s, Span<byte> buf)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int n = s.Read(buf[total..]);
            if (n <= 0) return false;
            total += n;
        }
        return true;
    }

    public void Dispose()
    {
        lock (_ioLock)
        {
            if (_disposed) return;
            _disposed = true;
            _stream.Dispose();
        }
    }
}
