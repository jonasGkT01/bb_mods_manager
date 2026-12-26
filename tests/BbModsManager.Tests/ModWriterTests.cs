using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;

namespace BbModsManager.Tests;

public sealed class ModWriterTests : IDisposable
{
    private static readonly Bnd4 Archive = new(0, [new BndFile(0, "a.param", [1, 2, 3])]);

    private readonly TempFolder folder = new();

    private string Output => Path.Combine(folder.Path, "out");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void CopiedAndMergedFilesAreWrittenInTheGameRoot()
    {
        string source = folder.Write(@"mod\map\a", [1, 2]);

        ModWriter.Write(
            Result(new(@"map\a", ["mod"], source, null, []), new(@"param\b.dcx", ["mod"], null, Archive, [])), Output, []);

        Assert.Equal(
            [@"dvdroot_ps4\map\a", @"dvdroot_ps4\param\b.dcx"],
            Directory.GetFiles(Output, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(Output, file)).Order());
        Assert.Equal([1, 2], File.ReadAllBytes(Path.Combine(Output, @"dvdroot_ps4\map\a")));
        Assert.Equal(Archive.Write(), Dcx.Decompress(File.ReadAllBytes(Path.Combine(Output, @"dvdroot_ps4\param\b.dcx"))));
        Assert.Equal(["mod", "out"], TopFolders());
    }

    [Fact]
    public void ExistingFolderIsNotTouched()
    {
        string existing = folder.Write(@"out\file", [7]);

        Assert.Throws<IOException>(() => ModWriter.Write(Result(), Output, []));

        Assert.Equal([existing], Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void FolderOfAnInterruptedMergeIsNotTouched()
    {
        string left = folder.Write(@"out.unfinished\file", [7]);

        Assert.Throws<IOException>(() => ModWriter.Write(Result(), Output, []));

        Assert.True(File.Exists(left));
    }

    [Theory]
    [InlineData(@"game\out")]
    [InlineData(@"GAME\deep\out")]
    [InlineData(@"other\..\game\out")]
    public void OutputInsideAProtectedFolderIsRejected(string output)
    {
        folder.Write(@"game\deep\file", []);

        Assert.Throws<IOException>(
            () => ModWriter.CheckOutput(Path.Combine(folder.Path, output), [Path.Combine(folder.Path, "game")]));
    }

    [Fact]
    public void OutputNextToAProtectedFolderIsAccepted()
    {
        folder.Write(@"game\file", []);

        ModWriter.CheckOutput(Path.Combine(folder.Path, "game merged"), [Path.Combine(folder.Path, "game")]);
    }

    [Fact]
    public void OutputInAMissingFolderIsRejected() =>
        Assert.Throws<DirectoryNotFoundException>(
            () => ModWriter.CheckOutput(Path.Combine(folder.Path, "missing", "out"), []));

    [Fact]
    public void FailureLeavesNothingBehind()
    {
        string source = folder.Write(@"mod\map\a", [1, 2]);

        Assert.Throws<FileNotFoundException>(() => ModWriter.Write(
            Result(new(@"map\a", ["mod"], source, null, []), new(@"map\b", ["mod"], source + "missing", null, [])), Output, []));

        Assert.Equal(["mod"], TopFolders());
    }

    [RealFilesFact]
    public void RealMergedModIsComplete()
    {
        string game = Path.Combine(TestData.Folder, "original", "dvdroot_ps4");
        string tempest = Path.Combine(TestData.Folder, "mods", "HuntersTempest_v2.0.1");
        string grinding = Path.Combine(TestData.Folder, "mods", "Normal Amount of Grinding 1.1");

        ModWriter.Write(
            ModMerger.Merge(game, [ModFolder.Open(grinding, game), ModFolder.Open(tempest, game)]),
            Output,
            [game, tempest, grinding]);

        string[] files = Directory.GetFiles(Output, "*", SearchOption.AllDirectories);
        Assert.Equal(98, files.Length);
        Dictionary<string, Param> expected = TestData.Params("expected");
        foreach (string file in files)
        {
            byte[] data = File.ReadAllBytes(file);
            if (!file.EndsWith("gameparam.parambnd.dcx"))
            {
                string source = Path.Combine(tempest, Path.GetRelativePath(Output, file));
                Assert.True(data.AsSpan().SequenceEqual(File.ReadAllBytes(source)), file);
                continue;
            }

            Bnd4 archive = Bnd4.Read(Dcx.Decompress(data));
            Assert.Equal(expected.Count, archive.Files.Count);
            foreach (BndFile part in archive.Files)
                Assert.Equal(0, ParamMerger.CountChanges(
                    expected[Path.GetFileNameWithoutExtension(part.Name)], Param.Read(part.Data)));
        }
    }

    private static MergeResult Result(params MergedFile[] files) => new(files, [], []);

    private IEnumerable<string?> TopFolders() => Directory.GetDirectories(folder.Path).Select(Path.GetFileName).Order();
}
