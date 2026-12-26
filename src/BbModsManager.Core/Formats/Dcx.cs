using System.Buffers.Binary;
using System.IO.Compression;

namespace BbModsManager.Core.Formats;

/// <summary>The compressed wrapper around most game files (DCX with zlib data).</summary>
public static class Dcx
{
    private const int UncompressedSizeOffset = 0x1C;
    private const int CompressedSizeOffset = 0x20;
    private const int SizesEnd = 0x24;

    // every Bloodborne DCX header is the same, apart from the two sizes (zero here)
    private static readonly byte[] Header = Convert.FromHexString(
        "44435800" + "00010000" + "00000018" + "00000024" + "00000044" + "0000004C" +
        "44435300" + "00000000" + "00000000" +
        "44435000" + "44464C54" + "00000020" + "09000000" + "00000000" + "00000000" +
        "00000000" + "00010100" +
        "44434100" + "00000008");

    public static byte[] Decompress(byte[] dcx)
    {
        if (dcx.Length < Header.Length
            || !dcx.AsSpan(0, UncompressedSizeOffset).SequenceEqual(Header.AsSpan(0, UncompressedSizeOffset))
            || !dcx.AsSpan(SizesEnd, Header.Length - SizesEnd).SequenceEqual(Header.AsSpan(SizesEnd)))
            throw new GameFormatException("DCX: the header is not the expected one.");

        uint uncompressedSize = BinaryPrimitives.ReadUInt32BigEndian(dcx.AsSpan(UncompressedSizeOffset));
        uint compressedSize = BinaryPrimitives.ReadUInt32BigEndian(dcx.AsSpan(CompressedSizeOffset));
        int actualSize = dcx.Length - Header.Length;
        if (compressedSize != actualSize)
            throw new GameFormatException(
                $"DCX: the header gives {compressedSize} compressed bytes, but the file has {actualSize}.");

        using var output = new MemoryStream();
        try
        {
            using var zlib = new ZLibStream(
                new MemoryStream(dcx, Header.Length, actualSize), CompressionMode.Decompress);
            zlib.CopyTo(output);
        }
        catch (InvalidDataException e)
        {
            throw new GameFormatException("DCX: the compressed data is damaged.", e);
        }

        if (output.Length != uncompressedSize)
            throw new GameFormatException(
                $"DCX: the header gives {uncompressedSize} uncompressed bytes, but the data has {output.Length}.");
        return output.ToArray();
    }

    public static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        output.Write(Header);
        using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(data);

        byte[] dcx = output.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(dcx.AsSpan(UncompressedSizeOffset), (uint)data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(
            dcx.AsSpan(CompressedSizeOffset), (uint)(dcx.Length - Header.Length));
        return dcx;
    }
}
