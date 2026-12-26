using System.Text;
using BbModsManager.Core.Formats;

namespace BbModsManager.Tests;

public class ParamTests
{
    // written by hand: three rows of 4 bytes, unsorted, with a repeated ID and a row without a name
    private static readonly byte[] HandWritten = Convert.FromHexString(
        "94000000" + "00000000" + "0200" + "0300" +
        "544553545F504152414D5F5354" + "00000000000000000000000000000000000000" + // "TEST_PARAM_ST"
        "00040700" + "8800000000000000" + "0000000000000000" +
        "05000000" + "00000000" + "8800000000000000" + "9400000000000000" +
        "05000000" + "00000000" + "8C00000000000000" + "0000000000000000" +
        "03000000" + "00000000" + "9000000000000000" + "9800000000000000" +
        "01020304" + "05060708" + "090A0B0C" +
        "41000000" + "E5650000");

    [Fact]
    public void RowsAreReadInFileOrder()
    {
        Param param = Param.Read(HandWritten);

        Assert.Equal("TEST_PARAM_ST", param.TypeName);
        Assert.Equal([5, 5, 3], param.Rows.Select(row => row.Id));
        Assert.Equal(["A", null, "日"], param.Rows.Select(
            row => row.Name is null ? null : Encoding.Unicode.GetString(row.Name)));
        Assert.Equal([5, 6, 7, 8], param.Rows[1].Data);
    }

    [Fact]
    public void UnchangedParamIsRewrittenWithTheSameBytes() =>
        Assert.Equal(HandWritten, Param.Read(HandWritten).Write());

    [Fact]
    public void SingleByteNamesAreKept()
    {
        byte[] file = [.. HandWritten[..^8], .. "A\0BCD\0"u8];
        file[0x2E] = 6;
        file[0x40 + 2 * 24 + 0x10] = 0x96;

        Param param = Param.Read(file);

        Assert.Equal("BCD"u8.ToArray(), param.Rows[2].Name);
        Assert.Equal(file, param.Write());
    }

    [Fact]
    public void AddedRowStaysWhereItWasInserted()
    {
        Param param = Param.Read(HandWritten);
        ParamRow added = new(900, null, [9, 9, 9, 9]);

        Param result = Param.Read((param with { Rows = [param.Rows[0], added, .. param.Rows.Skip(1)] }).Write());

        Assert.Equal([5, 900, 5, 3], result.Rows.Select(row => row.Id));
        Assert.Equal(added.Data, result.Rows[1].Data);
        Assert.Equal(param.Rows[2].Name, result.Rows[3].Name);
    }

    [Fact]
    public void ParamWithoutRowsReadsBackEmpty() =>
        Assert.Empty(Param.Read((Param.Read(HandWritten) with { Rows = [] }).Write()).Rows);

    [Fact]
    public void RowOfAnotherSizeIsNotWritten()
    {
        Param param = Param.Read(HandWritten);

        Assert.Throws<GameFormatException>(
            () => (param with { Rows = [.. param.Rows, new ParamRow(1, null, [1])] }).Write());
    }

    [Fact]
    public void TooManyRowsAreNotWritten()
    {
        Param param = Param.Read(HandWritten);

        Assert.Throws<GameFormatException>(
            () => (param with { Rows = [.. Enumerable.Repeat(param.Rows[0], 65536)] }).Write());
    }

    [Theory]
    [InlineData(0x00)] // start of the names
    [InlineData(0x0A)] // number of rows
    [InlineData(0x2E)] // format
    [InlineData(0x30)] // start of the row data
    [InlineData(0x38)] // unused, always zero
    [InlineData(0x48)] // data offset of the first row
    [InlineData(0x57)] // name offset of the first row
    public void ChangedByteIsRejected(int offset)
    {
        byte[] file = [.. HandWritten];
        file[offset] ^= 0xFF;

        Assert.Throws<GameFormatException>(() => Param.Read(file));
    }

    [Fact]
    public void ParamCutAtAnyPointIsRejected()
    {
        for (int length = 0; length < HandWritten.Length; length++)
            Assert.Throws<GameFormatException>(() => Param.Read(HandWritten[..length]));
    }

    [RealFilesFact]
    public void RealParamsKeepEverythingWhenRewritten() =>
        Parallel.ForEach(TestData.GameParams(""), path =>
        {
            Bnd4 archive = Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(path)));
            Assert.Equal(65, archive.Files.Count);
            foreach (BndFile file in archive.Files)
            {
                Param param = Param.Read(file.Data);
                byte[] written = param.Write();

                // all bytes before the names must match, apart from the name offsets
                Assert.True(WithoutNames(file.Data).SequenceEqual(WithoutNames(written)), file.Name);
                foreach ((ParamRow a, ParamRow b) in param.Rows.Zip(Param.Read(written).Rows))
                    Assert.True(a.Name is null ? b.Name is null : a.Name.AsSpan().SequenceEqual(b.Name), file.Name);
            }
        });

    [RealFilesFact]
    public void RealRowCountsAreTheMeasuredOnes()
    {
        Assert.Equal(9720, ItemLotRows("original"));
        Assert.Equal(9723, ItemLotRows(Path.Combine("mods", "Normal Amount of Grinding 1.1")));
    }

    private static int ItemLotRows(string subfolder)
    {
        string path = Assert.Single(TestData.GameParams(subfolder));
        BndFile file = Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(path)))
            .Files.Single(file => file.Name.EndsWith(@"\ItemLotParam.param"));
        return Param.Read(file.Data).Rows.Count;
    }

    private static byte[] WithoutNames(byte[] file)
    {
        byte[] start = file[..BitConverter.ToInt32(file, 0)];
        int count = BitConverter.ToUInt16(file, 0x0A);
        for (int i = 0; i < count; i++)
            start.AsSpan(0x40 + i * 24 + 0x10, 8).Clear();
        return start;
    }
}
