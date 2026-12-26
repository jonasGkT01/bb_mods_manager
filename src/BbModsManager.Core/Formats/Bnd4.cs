using System.Buffers.Binary;
using System.Text;

namespace BbModsManager.Core.Formats;

/// <summary>One file inside a BND4 archive.</summary>
public sealed record BndFile(int Id, string Name, byte[] Data);

/// <summary>An archive that holds several files, such as all the params of the game.</summary>
public sealed record Bnd4(ulong Version, IReadOnlyList<BndFile> Files)
{
    private const uint Magic = 0x34444E42; // "BND4"
    private const uint ByteOrderMark = 0x00010000;
    private const int HeaderSize = 0x40;
    private const int EntrySize = 0x24;
    private const ulong UnicodeNamesFormat = 0x7401;
    private const uint UncompressedFlags = 0x40;
    private const int DataAlignment = 16;

    public static Bnd4 Read(byte[] bnd)
    {
        if (bnd.Length < HeaderSize || UInt32At(bnd, 0) != Magic)
            throw new GameFormatException("BND4: this is not a BND4 archive.");

        if (UInt32At(bnd, 0x04) != 0
            || UInt32At(bnd, 0x08) != ByteOrderMark
            || UInt64At(bnd, 0x10) != HeaderSize
            || UInt64At(bnd, 0x20) != EntrySize
            || UInt64At(bnd, 0x30) != UnicodeNamesFormat
            || UInt64At(bnd, 0x38) != 0)
            throw new GameFormatException("BND4: the header is not the expected one.");

        uint count = UInt32At(bnd, 0x0C);
        long entriesEnd = HeaderSize + (long)count * EntrySize;
        ulong headersEnd = UInt64At(bnd, 0x28);
        if (entriesEnd > bnd.Length || headersEnd > (ulong)bnd.Length || headersEnd < (ulong)entriesEnd)
            throw new GameFormatException("BND4: the list of files does not fit in the archive.");

        var files = new List<BndFile>();
        for (int i = 0; i < count; i++)
            files.Add(ReadFile(bnd, HeaderSize + i * EntrySize, (int)headersEnd));
        return new Bnd4(UInt64At(bnd, 0x18), files);
    }

    public byte[] Write()
    {
        int namesStart = HeaderSize + Files.Count * EntrySize;
        byte[][] names = Files.Select(file => Encoding.Unicode.GetBytes(file.Name + '\0')).ToArray();
        int headersEnd = namesStart + names.Sum(name => name.Length);

        long size = headersEnd;
        foreach (BndFile file in Files)
            size = Align(size) + file.Data.Length;
        byte[] bnd = new byte[checked((int)size)];

        SetUInt32(bnd, 0x00, Magic);
        SetUInt32(bnd, 0x08, ByteOrderMark);
        SetUInt32(bnd, 0x0C, (uint)Files.Count);
        SetUInt64(bnd, 0x10, HeaderSize);
        SetUInt64(bnd, 0x18, Version);
        SetUInt64(bnd, 0x20, EntrySize);
        SetUInt64(bnd, 0x28, (ulong)headersEnd);
        SetUInt64(bnd, 0x30, UnicodeNamesFormat);

        int nameOffset = namesStart;
        int dataEnd = headersEnd;
        for (int i = 0; i < Files.Count; i++)
        {
            BndFile file = Files[i];
            int entry = HeaderSize + i * EntrySize;
            int dataOffset = (int)Align(dataEnd);
            SetUInt32(bnd, entry, UncompressedFlags);
            SetUInt32(bnd, entry + 0x04, uint.MaxValue);
            SetUInt64(bnd, entry + 0x08, (ulong)file.Data.Length);
            SetUInt64(bnd, entry + 0x10, (ulong)file.Data.Length);
            SetUInt32(bnd, entry + 0x18, (uint)dataOffset);
            SetUInt32(bnd, entry + 0x1C, (uint)file.Id);
            SetUInt32(bnd, entry + 0x20, (uint)nameOffset);

            names[i].CopyTo(bnd, nameOffset);
            file.Data.CopyTo(bnd, dataOffset);
            nameOffset += names[i].Length;
            dataEnd = dataOffset + file.Data.Length;
        }
        return bnd;
    }

    private static BndFile ReadFile(byte[] bnd, int entry, int headersEnd)
    {
        ulong size = UInt64At(bnd, entry + 0x08);
        if (UInt32At(bnd, entry) != UncompressedFlags
            || UInt32At(bnd, entry + 0x04) != uint.MaxValue
            || UInt64At(bnd, entry + 0x10) != size)
            throw new GameFormatException($"BND4: the file entry at 0x{entry:X} is not the expected one.");

        uint dataOffset = UInt32At(bnd, entry + 0x18);
        if (dataOffset < headersEnd || dataOffset > bnd.Length || size > (ulong)bnd.Length - dataOffset)
            throw new GameFormatException($"BND4: the data of the entry at 0x{entry:X} is outside the archive.");

        string name = ReadName(bnd, UInt32At(bnd, entry + 0x20), headersEnd);
        byte[] data = bnd.AsSpan((int)dataOffset, (int)size).ToArray();
        return new BndFile((int)UInt32At(bnd, entry + 0x1C), name, data);
    }

    private static string ReadName(byte[] bnd, uint offset, int headersEnd)
    {
        for (long end = offset; end + 2 <= headersEnd; end += 2)
            if (bnd[end] == 0 && bnd[end + 1] == 0)
                return Encoding.Unicode.GetString(bnd, (int)offset, (int)(end - offset));
        throw new GameFormatException($"BND4: the file name at 0x{offset:X} has no end.");
    }

    private static long Align(long offset) => (offset + DataAlignment - 1) / DataAlignment * DataAlignment;

    private static uint UInt32At(byte[] bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));

    private static ulong UInt64At(byte[] bytes, int offset) =>
        BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(offset));

    private static void SetUInt32(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);

    private static void SetUInt64(byte[] bytes, int offset, ulong value) =>
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset), value);
}
