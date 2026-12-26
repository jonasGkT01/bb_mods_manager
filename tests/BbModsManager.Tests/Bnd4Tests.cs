using BbModsManager.Core.Formats;

namespace BbModsManager.Tests;

public class Bnd4Tests
{
    private const int FirstEntry = 0x40;

    private static readonly Bnd4 Archive = new(0x365237443730, [
        new BndFile(0, @"N:\first.param", [1, 2, 3]),
        new BndFile(7, @"N:\empty.param", []),
        new BndFile(9, @"N:\日本語.param", [4, 5, 6, 7, 8]),
    ]);

    [Fact]
    public void WrittenArchiveReadsBackTheSame() => AssertSame(Archive, Bnd4.Read(Archive.Write()));

    [Fact]
    public void ReplacedFileLeavesTheOthersUnchanged()
    {
        BndFile[] files = [.. Archive.Files];
        files[0] = files[0] with { Data = new byte[100] };
        Bnd4 changed = Archive with { Files = files };

        AssertSame(changed, Bnd4.Read(changed.Write()));
    }

    [Theory]
    [InlineData(0x00)] // magic
    [InlineData(0x0F)] // number of files
    [InlineData(0x10)] // header size
    [InlineData(0x20)] // entry size
    [InlineData(0x2F)] // end of the headers
    [InlineData(0x31)] // format
    [InlineData(FirstEntry)] // flags
    [InlineData(FirstEntry + 0x08)] // compressed size
    [InlineData(FirstEntry + 0x1B)] // data offset
    [InlineData(FirstEntry + 0x23)] // name offset
    public void ChangedByteIsRejected(int offset)
    {
        byte[] bnd = Archive.Write();
        bnd[offset] ^= 0xFF;

        Assert.Throws<GameFormatException>(() => Bnd4.Read(bnd));
    }

    [Fact]
    public void ArchiveCutAtAnyPointIsRejected()
    {
        byte[] bnd = Archive.Write();

        for (int length = 0; length < bnd.Length; length++)
            Assert.Throws<GameFormatException>(() => Bnd4.Read(bnd[..length]));
    }

    [RealFilesFact]
    public void RealArchivesAreRewrittenWithTheSameBytes() =>
        Parallel.ForEach([.. TestData.Archives("original"), .. TestData.Archives("mods")], path =>
        {
            byte[] bnd = Dcx.Decompress(File.ReadAllBytes(path));

            Assert.True(bnd.AsSpan().SequenceEqual(Bnd4.Read(bnd).Write()), path);
        });

    // this archive stores some files out of order, so only the contents stay the same
    [RealFilesFact]
    public void ExistingMergedArchiveKeepsItsContents()
    {
        Bnd4 archive = Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(Assert.Single(TestData.Archives("expected")))));

        Assert.Equal(65, archive.Files.Count);
        AssertSame(archive, Bnd4.Read(archive.Write()));
    }

    private static void AssertSame(Bnd4 expected, Bnd4 actual)
    {
        Assert.Equal(expected.Version, actual.Version);
        Assert.Equal(expected.Files.Count, actual.Files.Count);
        foreach ((BndFile a, BndFile b) in expected.Files.Zip(actual.Files))
        {
            Assert.Equal((a.Id, a.Name), (b.Id, b.Name));
            Assert.True(a.Data.AsSpan().SequenceEqual(b.Data), a.Name);
        }
    }
}
