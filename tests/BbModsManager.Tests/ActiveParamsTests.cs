using System.Text;
using System.Text.Json;
using BbModsManager.Core.Formats;
using BbModsManager.Core.Saves;

namespace BbModsManager.Tests;

public sealed class ActiveParamsTests : IDisposable
{
    private const string GameParam = @"param\gameparam\gameparam.parambnd.dcx";

    private readonly TempFolder folder = new();

    public ActiveParamsTests()
    {
        folder.Write($@"game\{GameParam}", Items(1));
        folder.Write($@"engine\mods\top\dvdroot_ps4\{GameParam}", Items(1, 2));
        folder.Write($@"engine\mods\low\{GameParam}", Items(1, 3));
        folder.Write(@"engine\mods\textures\dvdroot_ps4\map\a", []);
    }

    public void Dispose() => folder.Dispose();

    [Fact]
    public void LowestEnabledModWithParamsIsUsed()
    {
        ActiveParams active = Load(["top", "low", "textures", "deleted"], []);

        Assert.Equal("low", active.Source);
        Assert.Equal([1, 3], active.ItemIds.Order());
    }

    [Fact]
    public void DisabledModsAreSkipped() => Assert.Equal("top", Load(["top", "low", "textures"], ["low"]).Source);

    [Fact]
    public void OriginalGameIsUsedWithoutEnabledParams()
    {
        ActiveParams active = Load(["top", "low", "textures"], ["low", "top"]);

        Assert.Equal("original game", active.Source);
        Assert.Equal([1], active.ItemIds);
    }

    [Fact]
    public void ModWithParamsThatIsNotListedIsRejected() =>
        Assert.Contains("'low'", Assert.Throws<InvalidDataException>(() => Load(["top"], [])).Message);

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{ "order": [] }""")]
    public void UnexpectedModListIsRejected(string json) => Assert.Throws<InvalidDataException>(() => Load(json));

    [Fact]
    public void OriginalGameIsUsedWhenTheModsLoaderIsOff()
    {
        ActiveParams active = Load("""{ "order": ["top", "low"], "disabled": [] }""", """{ "mods_enabled": false }""");

        Assert.Equal(ActiveParams.OriginalGame, active.Source);
        Assert.Equal([1], active.ItemIds);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{ "mods_enabled": "no" }""")]
    public void UnexpectedSettingsAreRejected(string settings) =>
        Assert.Contains("settings.json", Assert.Throws<InvalidDataException>(
            () => Load("""{ "order": ["top", "low"], "disabled": [] }""", settings)).Message);

    [Fact]
    public void MissingSettingsAreRejected() =>
        Assert.Contains("settings.json", Assert.Throws<FileNotFoundException>(
            () => ActiveParams.Load(folder.Path, Path.Combine(folder.Path, "settings.json"), folder.Path)).Message);

    private ActiveParams Load(string[] order, string[] disabled) =>
        Load(JsonSerializer.Serialize(new { order, disabled }));

    private ActiveParams Load(string json, string settings = """{ "mods_enabled": true }""")
    {
        folder.Write("settings.json", Encoding.UTF8.GetBytes(settings));
        folder.Write(@"engine\mods.json", Encoding.UTF8.GetBytes(json));
        return ActiveParams.Load(
            Path.Combine(folder.Path, "engine"),
            Path.Combine(folder.Path, "settings.json"),
            Path.Combine(folder.Path, "game"));
    }

    private static byte[] Items(params int[] ids)
    {
        byte[] header = new byte[0x40];
        header[0x2D] = 4;
        header[0x2E] = 7;
        byte[] param = new Param(header, [.. ids.Select(id => new ParamRow(id, null, [1]))]).Write();
        return Dcx.Compress(new Bnd4(0, [new BndFile(0, "EquipParamGoods.param", param)]).Write());
    }
}
