using BbModsManager.Core.Formats;

namespace BbModsManager.Tests;

public class FmgTests
{
    // written by hand: 5 = "A", 6 = missing, 10 = empty
    private static readonly byte[] HandWritten = Convert.FromHexString(
        "00000200" + "66000000" + "01000000" + "02000000" + "03000000" + "FF000000" +
        "4800000000000000" + "0000000000000000" +
        "00000000" + "05000000" + "06000000" + "00000000" +
        "02000000" + "0A000000" + "0A000000" + "00000000" +
        "6000000000000000" + "0000000000000000" + "6400000000000000" +
        "41000000" + "0000");

    [Fact]
    public void TextsAreReadById()
    {
        Fmg fmg = Fmg.Read(HandWritten);

        Assert.Equal([5, 6, 10], fmg.Texts.Keys);
        Assert.Equal(["A", null, ""], fmg.Texts.Values);
    }

    [Fact]
    public void UnchangedListIsRewrittenWithTheSameBytes() =>
        Assert.Equal(HandWritten, Fmg.Read(HandWritten).Write());

    [Fact]
    public void AddedTextsReadBackInIdOrder()
    {
        Fmg fmg = Fmg.Read(HandWritten);
        fmg.Texts[7] = "日本語";
        fmg.Texts[1] = "first";
        fmg.Texts[int.MaxValue] = "last";

        Assert.Equal(fmg.Texts, Fmg.Read(fmg.Write()).Texts);
    }

    [Fact]
    public void EmptyListReadsBackEmpty() => Assert.Empty(Fmg.Read(new Fmg([]).Write()).Texts);

    [Theory]
    [InlineData(0x02)] // version
    [InlineData(0x04)] // file size
    [InlineData(0x08)] // text encoding
    [InlineData(0x0C)] // number of groups
    [InlineData(0x10)] // number of texts
    [InlineData(0x14)] // unknown, always 0xFF
    [InlineData(0x18)] // start of the text offsets
    [InlineData(0x20)] // unused, always zero
    [InlineData(0x28)] // index of the first group
    [InlineData(0x2C)] // first ID of the first group
    [InlineData(0x30)] // last ID of the first group
    [InlineData(0x34)] // unused, always zero
    [InlineData(0x3C)] // first ID of the second group
    [InlineData(0x48)] // offset of the first text
    [InlineData(0x65)] // end of the last text
    public void ChangedByteIsRejected(int offset)
    {
        byte[] file = [.. HandWritten];
        file[offset] ^= 0xFF;

        Assert.Throws<GameFormatException>(() => Fmg.Read(file));
    }

    [Fact]
    public void InvalidTextIsRejected()
    {
        byte[] file = [.. HandWritten];
        file[0x61] = 0xD8; // half of a two-part character

        Assert.Throws<GameFormatException>(() => Fmg.Read(file));
    }

    [Fact]
    public void ListCutAtAnyPointIsRejected()
    {
        for (int length = 0; length < HandWritten.Length; length++)
        {
            byte[] file = HandWritten[..length];
            if (length >= 8)
                BitConverter.GetBytes(length).CopyTo(file, 4); // so that the size check does not hide the others

            Assert.Throws<GameFormatException>(() => Fmg.Read(file));
        }
    }

    // files may end with unused zeros, which also count in the file size at 0x04
    [RealFilesFact]
    public void RealListsKeepEverythingButTheFinalZeros() =>
        Parallel.ForEach(TestData.TextArchives(""), path =>
        {
            foreach (BndFile file in ReadArchive(path))
            {
                byte[] written = Fmg.Read(file.Data).Write();

                Assert.True(written.AsSpan(8).SequenceEqual(file.Data.AsSpan(8, written.Length - 8)), file.Name);
                Assert.True(file.Data.AsSpan(written.Length).IndexOfAnyExcept((byte)0) < 0, file.Name);
            }
        });

    [RealFilesFact]
    public void TempestAddsOnlyItsThreeItems()
    {
        string[] mods = TestData.TextArchives(Path.Combine("mods", "HuntersTempest_v2.0.1"));
        Assert.Equal(3, mods.Length);
        foreach (string path in mods)
        {
            string language = Path.GetFileName(Path.GetDirectoryName(path)!);
            string original = Assert.Single(
                TestData.TextArchives("original"), file => Path.GetFileName(Path.GetDirectoryName(file)) == language);

            int changedLists = 0;
            foreach ((BndFile before, BndFile after) in ReadArchive(original).Zip(ReadArchive(path)))
            {
                Assert.Equal(before.Name, after.Name);
                KeyValuePair<int, string?>[] added = Fmg.Read(after.Data).Texts.Except(Fmg.Read(before.Data).Texts).ToArray();
                Assert.Empty(Fmg.Read(before.Data).Texts.Except(Fmg.Read(after.Data).Texts));
                if (added.Length == 0)
                    continue;

                changedLists++;
                Assert.Equal([198610, 198611, 198612], added.Select(text => text.Key));
            }
            Assert.Equal(3, changedLists); // names, descriptions and lore
        }
    }

    private static IReadOnlyList<BndFile> ReadArchive(string path)
    {
        IReadOnlyList<BndFile> files = Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(path))).Files;
        Assert.Equal(17, files.Count);
        return files;
    }
}
