using System.Text;
using System.Text.Json;
using BbModsManager.Core;

namespace BbModsManager.Tests;

public sealed class ConfigTests : IDisposable
{
    private readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void GamePathIsRead()
    {
        string game = Path.Combine(folder.Path, "game");
        folder.Write(@"game\param\file", []);

        Assert.Equal(game, Load(JsonSerializer.Serialize(new { game })).Game);
    }

    [Fact]
    public void MissingFileIsRejected() =>
        Assert.Throws<FileNotFoundException>(() => Config.Load(Path.Combine(folder.Path, "missing.json")));

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "game": "" }""")]
    public void UnusableFileIsRejected(string json) =>
        Assert.Throws<InvalidDataException>(() => Load(json));

    [Fact]
    public void FolderThatIsNotTheGameIsRejected() =>
        Assert.Throws<DirectoryNotFoundException>(
            () => Load(JsonSerializer.Serialize(new { game = folder.Path })));

    [Fact]
    public void EnginePathIsNeededOnlyWhenRequired()
    {
        string game = Path.Combine(folder.Path, "game");
        string engine = Path.Combine(folder.Path, "engine");
        folder.Write(@"game\param\file", []);
        folder.Write(@"engine\file", []);

        Assert.Throws<DirectoryNotFoundException>(() => Load(JsonSerializer.Serialize(new { game })).RequireEngine());
        Assert.Throws<DirectoryNotFoundException>(() => Load(JsonSerializer.Serialize(new { game, engine })).RequireEngine());
        folder.Write(@"engine\mods.json", []);
        Assert.Equal(engine, Load(JsonSerializer.Serialize(new { game, engine })).RequireEngine());
    }

    private Config Load(string json) => Config.Load(folder.Write("config.json", Encoding.UTF8.GetBytes(json)));
}
