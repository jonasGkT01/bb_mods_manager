using System.Text;
using System.Text.RegularExpressions;
using static BbModsManager.Core.Formats.Bytes;

namespace BbModsManager.Core.Formats;

/// <summary>
/// One field of a param row. The mask tells which bits belong to it, because several small
/// fields can share a byte.
/// </summary>
public sealed record ParamField(string Name, int Offset, byte[] Mask)
{
    public bool SameValue(byte[] row, byte[] other)
    {
        for (int i = 0; i < Mask.Length; i++)
            if (((row[Offset + i] ^ other[Offset + i]) & Mask[i]) != 0)
                return false;
        return true;
    }

    public void Copy(byte[] from, byte[] to)
    {
        for (int i = 0; i < Mask.Length; i++)
            to[Offset + i] = (byte)(to[Offset + i] & ~Mask[i] | from[Offset + i] & Mask[i]);
    }
}

/// <summary>The game's own description of the rows of a param (PARAMDEF).</summary>
public sealed partial record ParamDef(string TypeName, int Version, int RowSize, IReadOnlyList<ParamField> Fields)
{
    private const int HeaderSize = 0x38;
    private const int FieldSize = 0xD0;
    private const int NameSize = 0x20;
    private const ushort StoredHeaderSize = 0xFF; // not the real size, but the same in every file
    private const ushort FormatVersion = 201;

    private static readonly Dictionary<string, int> TypeSizes = new()
    {
        ["s8"] = 1, ["u8"] = 1, ["dummy8"] = 1, ["fixstr"] = 1,
        ["s16"] = 2, ["u16"] = 2, ["fixstrW"] = 2,
        ["s32"] = 4, ["u32"] = 4, ["f32"] = 4,
    };

    public static ParamDef Read(byte[] def)
    {
        if (def.Length < HeaderSize
            || UInt32At(def, 0x00) != def.Length
            || UInt16At(def, 0x04) != StoredHeaderSize
            || UInt16At(def, 0x0A) != FieldSize
            || UInt16At(def, 0x2E) != FormatVersion
            || UInt64At(def, 0x30) != HeaderSize)
            throw new GameFormatException("PARAMDEF: the header is not the expected one.");

        string typeName = AsciiAt(def, 0x0C, NameSize);
        int count = UInt16At(def, 0x08);
        if (HeaderSize + count * FieldSize > def.Length)
            throw new GameFormatException($"PARAMDEF {typeName}: the list of fields does not fit in the file.");

        var fields = new List<ParamField>();
        int rowSize = 0;
        int sharedSize = 0; // size of the number that the current bit fields share
        int usedBits = 0;
        for (int i = 0; i < count; i++)
        {
            int field = HeaderSize + i * FieldSize;
            string text = AsciiAt(def, field + 0x90, NameSize);
            Match name = FieldName().Match(text);
            if (!name.Success || !TypeSizes.TryGetValue(AsciiAt(def, field + 0x40, 8), out int typeSize))
                throw new GameFormatException($"PARAMDEF {typeName}: the field '{text}' is not the expected one.");

            int length = name.Groups["length"].Success ? int.Parse(name.Groups["length"].Value) : 1;
            int bits = name.Groups["bits"].Success ? int.Parse(name.Groups["bits"].Value) : 0;
            int size = typeSize * length;
            if (UInt32At(def, field + 0x64) != size || bits > typeSize * 8)
                throw new GameFormatException($"PARAMDEF {typeName}: the field '{text}' has an unexpected size.");

            string shortName = name.Groups["name"].Value;
            if (bits == 0)
            {
                fields.Add(new ParamField(shortName, rowSize, Enumerable.Repeat((byte)0xFF, size).ToArray()));
                rowSize += size;
                sharedSize = 0;
                continue;
            }

            if (sharedSize != typeSize || usedBits + bits > typeSize * 8)
            {
                rowSize += typeSize;
                sharedSize = typeSize;
                usedBits = 0;
            }
            ulong mask = ((1UL << bits) - 1) << usedBits;
            fields.Add(new ParamField(
                shortName, rowSize - typeSize, BitConverter.GetBytes(mask)[..typeSize]));
            usedBits += bits;
        }

        AddUnusedBits(fields, rowSize);
        return new ParamDef(typeName, UInt16At(def, 0x06), rowSize, fields);
    }

    // describe the bits that no field uses, so that a change in them is not lost
    private static void AddUnusedBits(List<ParamField> fields, int rowSize)
    {
        byte[] unused = Enumerable.Repeat((byte)0xFF, rowSize).ToArray();
        foreach (ParamField field in fields)
            for (int i = 0; i < field.Mask.Length; i++)
                unused[field.Offset + i] &= (byte)~field.Mask[i];
        if (unused.Any(bits => bits != 0))
            fields.Add(new ParamField("(unused bits)", 0, unused));
    }

    private static string AsciiAt(byte[] bytes, int offset, int size) =>
        Encoding.ASCII.GetString(bytes, offset, size).Split('\0')[0];

    // "name", "name[3]" for several values, or "name:1" for a number of bits
    [GeneratedRegex(@"^(?<name>\w+)\s*(:\s*(?<bits>[1-9]\d?)|\[(?<length>[1-9]\d{0,3})\])?\s*$")]
    private static partial Regex FieldName();
}
