using System.Text;
using static BbModsManager.Core.Formats.Bytes;

namespace BbModsManager.Core.Formats;

/// <summary>One row of a param. The name is kept as raw bytes, without its terminator.</summary>
public sealed record ParamRow(int Id, byte[]? Name, byte[] Data);

/// <summary>
/// A table of game values. Rows keep their order in the file: it is not always sorted by
/// ID, and an ID can appear more than once.
/// </summary>
public sealed record Param(byte[] Header, IReadOnlyList<ParamRow> Rows)
{
    private const int HeaderSize = 0x40;
    private const int EntrySize = 24;
    private const int NamesStartOffset = 0x00;
    private const int RowCountOffset = 0x0A;
    private const int TypeNameOffset = 0x0C;
    private const int FormatOffset = 0x2C;
    private const int DataStartOffset = 0x30;

    // the third byte of the format tells how row names are stored
    private const uint ShiftJisNamesFormat = 0x00060400;
    private const uint UnicodeNamesFormat = 0x00070400;

    public string TypeName =>
        Encoding.ASCII.GetString(Header, TypeNameOffset, FormatOffset - TypeNameOffset).TrimEnd('\0');

    public static Param Read(byte[] param)
    {
        if (param.Length < HeaderSize)
            throw new GameFormatException("PARAM: the file is too short.");

        int count = UInt16At(param, RowCountOffset);
        int dataStart = HeaderSize + count * EntrySize;
        uint namesStart = UInt32At(param, NamesStartOffset);
        if (UInt16At(param, 0x04) != 0
            || UInt32At(param, FormatOffset) is not (ShiftJisNamesFormat or UnicodeNamesFormat)
            || UInt64At(param, DataStartOffset) != (ulong)dataStart
            || UInt64At(param, 0x38) != 0)
            throw new GameFormatException("PARAM: the header is not the expected one.");

        long dataSize = (long)namesStart - dataStart;
        if (dataSize < 0 || namesStart > param.Length || (count == 0 ? dataSize != 0 : dataSize % count != 0))
            throw new GameFormatException("PARAM: the row data does not have the expected size.");

        int rowSize = count == 0 ? 0 : (int)(dataSize / count);
        var rows = new List<ParamRow>(count);
        for (int i = 0; i < count; i++)
        {
            int entry = HeaderSize + i * EntrySize;
            int data = dataStart + i * rowSize;
            if (UInt32At(param, entry + 0x04) != 0 || UInt64At(param, entry + 0x08) != (ulong)data)
                throw new GameFormatException($"PARAM: row {i} is not stored where expected.");

            rows.Add(new ParamRow(
                (int)UInt32At(param, entry),
                ReadName(param, UInt64At(param, entry + 0x10), namesStart),
                param.AsSpan(data, rowSize).ToArray()));
        }
        return new Param(param.AsSpan(0, HeaderSize).ToArray(), rows);
    }

    public byte[] Write()
    {
        if (Rows.Count > ushort.MaxValue)
            throw new GameFormatException($"PARAM: {Rows.Count} rows are more than a param can hold.");

        int rowSize = Rows.Count == 0 ? 0 : Rows[0].Data.Length;
        if (Rows.Any(row => row.Data.Length != rowSize))
            throw new GameFormatException("PARAM: the rows do not all have the same size.");

        int terminatorSize = TerminatorSize(Header);
        int dataStart = HeaderSize + Rows.Count * EntrySize;
        int namesStart = checked(dataStart + Rows.Count * rowSize);
        int size = checked(namesStart + Rows.Sum(row => row.Name is null ? 0 : row.Name.Length + terminatorSize));

        byte[] param = new byte[size];
        Header.CopyTo(param, 0);
        SetUInt32(param, NamesStartOffset, (uint)namesStart);
        SetUInt16(param, RowCountOffset, (ushort)Rows.Count);
        SetUInt64(param, DataStartOffset, (ulong)dataStart);

        int nameOffset = namesStart;
        for (int i = 0; i < Rows.Count; i++)
        {
            ParamRow row = Rows[i];
            int entry = HeaderSize + i * EntrySize;
            int data = dataStart + i * rowSize;
            SetUInt32(param, entry, (uint)row.Id);
            SetUInt64(param, entry + 0x08, (ulong)data);
            row.Data.CopyTo(param, data);

            if (row.Name is not null)
            {
                SetUInt64(param, entry + 0x10, (ulong)nameOffset);
                row.Name.CopyTo(param, nameOffset);
                nameOffset += row.Name.Length + terminatorSize;
            }
        }
        return param;
    }

    private static byte[]? ReadName(byte[] param, ulong offset, uint namesStart)
    {
        if (offset == 0)
            return null;

        int step = TerminatorSize(param);
        if (offset >= namesStart && offset < (ulong)param.Length)
            for (int end = (int)offset; end + step <= param.Length; end += step)
                if (param.AsSpan(end, step).IndexOfAnyExcept((byte)0) < 0)
                    return param.AsSpan((int)offset, end - (int)offset).ToArray();
        throw new GameFormatException($"PARAM: the row name at 0x{offset:X} is outside the file.");
    }

    private static int TerminatorSize(byte[] header) =>
        UInt32At(header, FormatOffset) == UnicodeNamesFormat ? 2 : 1;
}
