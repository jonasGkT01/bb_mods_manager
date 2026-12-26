using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;

namespace BbModsManager.Tests;

public sealed class ModFolderTests : IDisposable
{
    private readonly TempFolder folder = new();

    public ModFolderTests()
    {
        folder.Write(@"game\param\original", []);
        folder.Write(@"game\root.bin", []);
    }

    public void Dispose() => folder.Dispose();

    [Fact]
    public void ModWithTheGameRootKeepsAllItsFiles()
    {
        folder.Write(@"mod\dvdroot_ps4\param\a", []);
        folder.Write(@"mod\dvdroot_ps4\new\b", []);
        folder.Write(@"mod\dvdroot_ps4\root.bin", []);
        folder.Write(@"mod\dvdroot_ps4\readme.txt", []);
        folder.Write(@"mod\readme.txt", []);
        folder.Write(@"mod\images\c.png", []);

        ModFolder mod = Open();

        Assert.Equal("mod", mod.Name);
        Assert.Equal([@"new\b", @"param\a", "root.bin"], mod.GameFiles.Keys);
        Assert.Equal([@"dvdroot_ps4\readme.txt", @"images\c.png", "readme.txt"], mod.LeftOut.Order());
    }

    [Fact]
    public void ModWithoutTheGameRootKeepsOnlyKnownGameFolders()
    {
        string file = folder.Write(@"mod\PARAM\a", []);
        folder.Write(@"mod\images\c.png", []);
        folder.Write(@"mod\readme.txt", []);

        ModFolder mod = Open();

        Assert.Equal(file, mod.GameFiles[@"param\a"]);
        Assert.Equal([@"images\c.png", "readme.txt"], mod.LeftOut.Order());
    }

    [Fact]
    public void FolderWithoutGameFilesIsRejected()
    {
        folder.Write(@"mod\readme.txt", []);

        Assert.Throws<GameFormatException>(Open);
    }

    [Fact]
    public void MissingFolderIsRejected() => Assert.Throws<DirectoryNotFoundException>(Open);

    private ModFolder Open() =>
        ModFolder.Open(Path.Combine(folder.Path, "mod"), Path.Combine(folder.Path, "game"));
}
