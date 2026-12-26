using System.Text;
using BbModsManager.Core.Formats;

namespace BbModsManager.Tests;

public class ParamDefTests
{
    [Fact]
    public void FieldsArePlacedOneAfterAnother()
    {
        ParamDef def = ParamDef.Read(File(("s32", "itemId", 4), ("u8", "pad[3]", 3), ("s16", "count", 2)));

        Assert.Equal(("TEST_PARAM_ST", 2, 9), (def.TypeName, def.Version, def.RowSize));
        Assert.Equal([("itemId", 0, "FFFFFFFF"), ("pad", 4, "FFFFFF"), ("count", 7, "FFFF")], Describe(def));
    }

    [Fact]
    public void BitFieldsShareBytes()
    {
        ParamDef def = ParamDef.Read(File(
            ("u8", "a:1", 1), ("u8", "b : 6", 1), ("u8", "c:2", 1), ("dummy8", "pad:6", 1),
            ("u16", "d:12", 2), ("u8", "e", 1)));

        Assert.Equal(5, def.RowSize);
        Assert.Equal([
            ("a", 0, "01"), ("b", 0, "7E"), ("c", 1, "03"), ("pad", 1, "FC"), ("d", 2, "FF0F"), ("e", 4, "FF"),
            ("(unused bits)", 0, "800000F000"),
        ], Describe(def));
    }

    [Fact]
    public void CopyChangesOnlyTheBitsOfTheField()
    {
        ParamField field = new("b", 1, [0x7E]);
        byte[] row = [1, 0b1000_0001, 3];

        field.Copy([9, 0b0101_0100, 9], row);

        Assert.Equal([1, 0b1101_0101, 3], row);
        Assert.True(field.SameValue(row, [0, 0b0101_0100, 0]));
        Assert.False(field.SameValue(row, [1, 0b1101_0111, 3]));
    }

    [Theory]
    [InlineData("x99", "a", 4)] // unknown type
    [InlineData("s32", "a", 2)] // wrong size
    [InlineData("s32", "a[2]", 4)] // wrong size for two values
    [InlineData("u8", "a:9", 1)] // too many bits
    [InlineData("u8", "a:0", 1)] // no bits
    [InlineData("u8", "a b", 1)] // unexpected name
    public void UnexpectedFieldIsRejected(string type, string name, int size) =>
        Assert.Throws<GameFormatException>(() => ParamDef.Read(File((type, name, size))));

    [Theory]
    [InlineData(0x00)] // file size
    [InlineData(0x04)] // stored header size
    [InlineData(0x09)] // number of fields
    [InlineData(0x0A)] // field size
    [InlineData(0x2E)] // format version
    [InlineData(0x30)] // start of the fields
    public void ChangedHeaderIsRejected(int offset)
    {
        byte[] def = File(("s32", "itemId", 4));
        def[offset] ^= 0xFF;

        Assert.Throws<GameFormatException>(() => ParamDef.Read(def));
    }

    [RealFilesFact]
    public void RealDefinitionsMatchEveryParam()
    {
        Dictionary<string, ParamDef> definitions = TestData.Definitions();
        Dictionary<string, Param> gameParams = TestData.Params("original");

        Assert.Equal(65, gameParams.Count);
        foreach ((string name, Param param) in gameParams)
        {
            ParamDef def = definitions[param.TypeName];
            Assert.Equal((name, param.Rows[0].Data.Length), (name, def.RowSize));
            Assert.Equal((name, BitConverter.ToUInt16(param.Header, 0x08)), (name, def.Version));
        }
    }

    private static byte[] File(params (string Type, string Name, int Size)[] fields)
    {
        byte[] def = new byte[0x38 + fields.Length * 0xD0];
        BitConverter.GetBytes(def.Length).CopyTo(def, 0x00);
        def[0x04] = 0xFF;
        def[0x06] = 2;
        def[0x08] = (byte)fields.Length;
        def[0x0A] = 0xD0;
        Encoding.ASCII.GetBytes("TEST_PARAM_ST").CopyTo(def, 0x0C);
        def[0x2E] = 201;
        def[0x30] = 0x38;
        for (int i = 0; i < fields.Length; i++)
        {
            int field = 0x38 + i * 0xD0;
            Encoding.ASCII.GetBytes(fields[i].Type).CopyTo(def, field + 0x40);
            def[field + 0x64] = (byte)fields[i].Size;
            Encoding.ASCII.GetBytes(fields[i].Name).CopyTo(def, field + 0x90);
        }
        return def;
    }

    private static IEnumerable<(string, int, string)> Describe(ParamDef def) =>
        def.Fields.Select(field => (field.Name, field.Offset, Convert.ToHexString(field.Mask)));
}
