using System.Text;
using BbModsManager.Core.Formats;

namespace BbModsManager.Tests;

public class DcxTests
{
    private static readonly byte[] Data = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("Bloodborne ", 100)));

    [Fact]
    public void CompressedDataReadsBackTheSame()
    {
        byte[] dcx = Dcx.Compress(Data);

        Assert.True(dcx.Length < Data.Length);
        Assert.Equal(Data, Dcx.Decompress(dcx));
    }

    // a DCX written by hand with the header of the game files, holding the text "BB"
    [Fact]
    public void HandWrittenFileIsRead()
    {
        byte[] dcx = Convert.FromHexString(
            "44435800000100000000001800000024000000440000004C" +
            "44435300000000020000000D" +
            "4443500044464C5400000020090000000000000000000000" +
            "0000000000010100" + "4443410000000008" +
            "78DA" + "010200FDFF" + "4242" + "00C80085");

        Assert.Equal("BB", Encoding.ASCII.GetString(Dcx.Decompress(dcx)));
    }

    [Fact]
    public void EmptyDataReadsBackEmpty() => Assert.Empty(Dcx.Decompress(Dcx.Compress([])));

    [Theory]
    [InlineData(0x00)] // magic
    [InlineData(0x1F)] // uncompressed size
    [InlineData(0x23)] // compressed size
    [InlineData(0x28)] // compression type
    [InlineData(0x4C)] // start of the compressed data
    [InlineData(0x55)] // inside the compressed data
    public void ChangedByteIsRejected(int offset)
    {
        byte[] dcx = Dcx.Compress(Data);
        dcx[offset] ^= 0xFF;

        Assert.Throws<GameFormatException>(() => Dcx.Decompress(dcx));
    }

    [Fact]
    public void WrongChecksumIsRejected()
    {
        byte[] dcx = Dcx.Compress(Data);
        dcx[^1] ^= 0xFF;

        Assert.Throws<GameFormatException>(() => Dcx.Decompress(dcx));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0x20)]
    [InlineData(0x50)]
    public void CutFileIsRejected(int length)
    {
        byte[] dcx = Dcx.Compress(Data)[..length];

        Assert.Throws<GameFormatException>(() => Dcx.Decompress(dcx));
    }

    [RealFilesFact]
    public void RealArchivesReadBackTheSame() =>
        Parallel.ForEach(TestData.Archives(""), path =>
        {
            byte[] data = Dcx.Decompress(File.ReadAllBytes(path));

            Assert.True(data.AsSpan().SequenceEqual(Dcx.Decompress(Dcx.Compress(data))), path);
        });
}
