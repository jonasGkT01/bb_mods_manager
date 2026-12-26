using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;

namespace BbModsManager.Tests;

public sealed class ModMergerTests : IDisposable
{
    private const string GameParam = @"param\gameparam\gameparam.parambnd.dcx";
    private const string EnglishTexts = @"msg\engus\item.msgbnd.dcx";

    private readonly TempFolder folder = new();

    public ModMergerTests()
    {
        folder.Write(@"game\paramdef\paramdef.paramdefbnd.dcx", Archive());
        folder.Write($@"game\{GameParam}", Params(goods: [1, 2], other: [1, 2]));
        folder.Write($@"game\{EnglishTexts}", Texts((1, "one"), (2, "two")));
        folder.Write(@"game\msg\jpnjp\item.msgbnd.dcx", Texts((1, "一"), (2, "二")));
        folder.Write(@"game\map\same", [1]);
        folder.Write(@"game\map\both.dcx", Dcx.Compress([1]));
    }

    public void Dispose() => folder.Dispose();

    [Fact]
    public void FilesOfOneModAreCopied()
    {
        string changed = folder.Write(@"top\map\both.dcx", Dcx.Compress([2]));
        string added = folder.Write(@"low\map\new", [3]);

        MergeResult result = Merge();

        Assert.Equal([(@"map\both.dcx", changed), (@"map\new", added)], result.Files.Select(file => (file.Path, file.Source)));
        Assert.Equal(["top"], result.Files[0].Mods);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void LowestModThatReallyChangesAFileWins()
    {
        folder.Write(@"top\map\both.dcx", Dcx.Compress([2]));
        string middle = folder.Write(@"middle\map\both.dcx", Dcx.Compress([3]));
        byte[] sameContent = Dcx.Compress([1]);
        sameContent[0x4D] = 0x01; // another compression level, with the same data
        folder.Write(@"low\map\both.dcx", sameContent);

        MergeResult result = Merge("top", "middle", "low");

        Assert.Equal(middle, Assert.Single(result.Files).Source);
        Conflict conflict = Assert.Single(result.Conflicts);
        Assert.Equal((@"map\both.dcx", "whole file", "middle"), (conflict.File, conflict.Item, conflict.Winner));
        Assert.Equal(["top", "middle"], conflict.Mods);
    }

    [Fact]
    public void UnchangedFileIsNotAChange()
    {
        folder.Write(@"top\map\same", [1]);
        folder.Write(@"low\map\same", [1]);

        MergeResult result = Merge();

        Assert.Empty(Assert.Single(result.Files).Mods);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void ParamsAndTextsOfSeveralModsAreMerged()
    {
        folder.Write($@"top\{GameParam}", Params(goods: [1, 2, 3], other: [1, 2, 7, 8]));
        folder.Write($@"low\{GameParam}", Params(goods: [1, 2, 4], other: [1, 2]));
        folder.Write($@"top\{EnglishTexts}", Texts((1, "one"), (2, "two"), (3, "three")));
        folder.Write($@"low\{EnglishTexts}", Texts((1, "one"), (2, "TWO")));

        MergeResult result = Merge();

        MergedFile texts = result.Files[0], gameParam = result.Files[1];
        Assert.Equal(["one", "TWO", "three"], Fmg.Read(texts.Archive!.Files[0].Data).Texts.Values);
        Assert.Equal([1, 2, 3, 4], RowIds(gameParam.Archive!.Files[0]));
        Assert.Equal([1, 2, 7, 8], RowIds(gameParam.Archive.Files[1]));
        Assert.Equal(["EquipParamGoods", "Other"], gameParam.Parts.Select(part => part.Name));
        Assert.Equal([("top", 1), ("low", 1)], gameParam.Parts[0].Changes);
        Assert.Equal([("top", 2)], gameParam.Parts[1].Changes);
        Assert.Empty(result.Conflicts);
        Assert.Equal(
            [new UnnamedItem(4, "engus"), new UnnamedItem(3, "jpnjp"), new UnnamedItem(4, "jpnjp")], result.UnnamedItems);
    }

    [Fact]
    public void ArchiveWithOtherFilesIsRejected()
    {
        folder.Write($@"top\{GameParam}", Params(goods: [1, 2, 3], other: []));
        folder.Write($@"low\{GameParam}", Archive(("EquipParamGoods.param", Table([1, 5]))));

        Assert.Throws<GameFormatException>(() => Merge());
    }

    [RealFilesFact]
    public void RealModsGiveTheExistingMergedFile()
    {
        string game = Path.Combine(TestData.Folder, "original", "dvdroot_ps4");
        string[] names = ["HuntersTempest_v2.0.1", "Normal Amount of Grinding 1.1"];
        ModFolder[] mods = [.. names.Select(name => ModFolder.Open(Path.Combine(TestData.Folder, "mods", name), game))];

        MergeResult result = ModMerger.Merge(game, mods);

        Assert.Equal(98, result.Files.Count);
        Assert.Empty(result.Conflicts);
        Assert.Empty(result.UnnamedItems);
        Assert.All(mods, mod => Assert.Empty(mod.LeftOut));

        MergedFile merged = Assert.Single(result.Files, file => file.Archive is not null);
        Assert.Equal([(names[1], 14)], merged.Parts.Single(part => part.Name == "ItemLotParam").Changes);
        Assert.Equal([(names[0], 15), (names[1], 7)], merged.Parts.Single(part => part.Name == "ShopLineupParam").Changes);

        Dictionary<string, Param> expected = TestData.Params("expected");
        Assert.Equal(expected.Count, merged.Archive!.Files.Count);
        foreach (BndFile file in merged.Archive.Files)
        {
            string name = Path.GetFileNameWithoutExtension(file.Name);
            Param param = Param.Read(file.Data);
            Assert.Equal((name, expected[name].Rows.Count), (name, param.Rows.Count));
            foreach ((ParamRow a, ParamRow b) in expected[name].Rows.Zip(param.Rows))
                Assert.True(a.Id == b.Id && a.Data.AsSpan().SequenceEqual(b.Data), $"{name}: row {a.Id} / {b.Id}");
        }
    }

    private MergeResult Merge(params string[] mods)
    {
        string game = Path.Combine(folder.Path, "game");
        if (mods.Length == 0)
            mods = ["top", "low"];
        return ModMerger.Merge(game, [.. mods.Select(mod => ModFolder.Open(Path.Combine(folder.Path, mod), game))]);
    }

    private static byte[] Params(int[] goods, int[] other) =>
        Archive(("EquipParamGoods.param", Table(goods)), ("Other.param", Table(other)));

    private static byte[] Table(int[] ids)
    {
        byte[] header = new byte[0x40];
        header[0x2D] = 4;
        header[0x2E] = 7;
        return new Param(header, [.. ids.Select(id => new ParamRow(id, null, [1, 2]))]).Write();
    }

    private static byte[] Texts(params (int Id, string? Text)[] texts) => Archive(
        ("アイテム名.fmg", new Fmg(new SortedDictionary<int, string?>(texts.ToDictionary(text => text.Id, text => text.Text))).Write()));

    private static byte[] Archive(params (string Name, byte[] Data)[] files) =>
        Dcx.Compress(new Bnd4(0, [.. files.Select((file, i) => new BndFile(i, @"N:\" + file.Name, file.Data))]).Write());

    private static IEnumerable<int> RowIds(BndFile file) => Param.Read(file.Data).Rows.Select(row => row.Id);
}
