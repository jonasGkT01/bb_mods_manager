using System.Security.Cryptography;
using BbModsManager.Core.Formats;
using BbModsManager.Core.Saves;
using static BbModsManager.Tests.SaveFileTests;

namespace BbModsManager.Tests;

public sealed class SaveCleanerTests : IDisposable
{
    private const string SaveFolder = @"user\savedata\1\GAME\SPRJ0005";

    private readonly TempFolder folder = new();
    private readonly byte[] data = EmptyLists();

    public SaveCleanerTests()
    {
        AddGoods(data, InventoryOffset, slot: 2, id: 100, quantity: 5);
        AddGoods(data, InventoryOffset, slot: 4, id: 101, quantity: 1);
        AddGoods(data, StorageOffset, slot: 0, id: 100, quantity: 9);
        AddGoods(data, StorageOffset, slot: 1, id: 102, quantity: 7);
        Set(data, StorageOffset + 4 + 16 + 12, 1234); // sort number
        folder.Write($@"{SaveFolder}\backup0000", [1, 2, 3]);
    }

    public void Dispose() => folder.Dispose();

    [Fact]
    public void ItemInStorageIsRemovedAfterABackup()
    {
        string path = WriteSave();
        SaveFile save = SaveFile.Load(path);

        string backup = Clean(path, save, save.Goods.Where(item => item.Id == 102));

        byte[] expected = [.. data];
        int slot = StorageOffset + 4 + 16;
        expected.AsSpan(slot, 16).Clear();
        Set(expected, slot + 4, 0xFFFFFFFF);
        Set(expected, StorageOffset, 1);
        Assert.Equal(expected, File.ReadAllBytes(path));
        Assert.Equal(["backup0000", "userdata0000"], Names(Path.GetDirectoryName(path)!));

        string copies = Path.Combine(backup, @"savedata\1\GAME\SPRJ0005");
        Assert.Equal(Path.Combine(folder.Path, "user"), Path.GetDirectoryName(backup));
        Assert.Equal(["backup0000", "userdata0000"], Names(copies));
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(copies, "userdata0000")));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Path.Combine(copies, "backup0000")));
    }

    [Fact]
    public void OnlyTheChosenOneOfTwoEqualItemsIsRemoved()
    {
        string path = WriteSave();
        SaveFile save = SaveFile.Load(path);

        Clean(path, save, save.Storage.Goods.Where(item => item.Id == 100));

        SaveFile cleaned = SaveFile.Load(path);
        Assert.Equal(save.Inventory.Goods, cleaned.Inventory.Goods);
        Assert.Equal([102], cleaned.Storage.Goods.Select(item => item.Id));
    }

    [Theory]
    [InlineData(0x40000000u | 101)] // item ID
    [InlineData(0xB0000000u | 101)] // handle
    public void ItemUsedElsewhereInTheSaveIsNotRemoved(uint reference)
    {
        Set(data, 0x100, reference);
        string path = WriteSave();
        SaveFile save = SaveFile.Load(path);

        Assert.Throws<GameFormatException>(() => Clean(path, save, save.Goods.Where(item => item.Id == 101)));

        AssertNothingChanged(path, backups: 0);
    }

    [Fact]
    public void NothingHappensWhileTheGameIsOpen()
    {
        string path = WriteSave();
        SaveFile save = SaveFile.Load(path);

        IOException error = Assert.Throws<IOException>(
            () => SaveCleaner.Clean(folder.Path, path, save, [save.Storage.Goods[0]], () => ["Bloodborne"]));

        Assert.Contains("Bloodborne", error.Message);
        AssertNothingChanged(path, backups: 0);
    }

    [Fact]
    public void SaveIsNotReplacedIfTheGameOpensMeanwhile()
    {
        string path = WriteSave();
        SaveFile save = SaveFile.Load(path);
        int checks = 0;

        Assert.Throws<IOException>(() => SaveCleaner.Clean(
            folder.Path, path, save, [save.Storage.Goods[0]], () => ++checks == 1 ? [] : ["Bloodborne"]));

        AssertNothingChanged(path, backups: 1);
    }

    [Fact]
    public void SaveThatChangedMeanwhileIsNotReplaced()
    {
        SaveFile save = SaveFile.Read([.. data]);
        Set(data, 0x100, 1);
        string path = WriteSave();

        Assert.Throws<IOException>(() => Clean(path, save, [save.Storage.Goods[0]]));

        AssertNothingChanged(path, backups: 0);
    }

    [Fact]
    public void SaveThatCannotBeReplacedStaysTheSame()
    {
        string path = WriteSave();
        SaveFile save = SaveFile.Load(path);

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => Clean(path, save, [save.Storage.Goods[0]]));

        AssertNothingChanged(path, backups: 1);
    }

    [Fact]
    public void ProgramInTheEngineFolderIsFound()
    {
        Assert.DoesNotContain("engine_test", RunningPrograms.Find(folder.Path));

        // a copy of the Windows command prompt, waiting for input, plays the part of the engine
        string program = Path.Combine(folder.Path, "engine_test.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), program);
        using var process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo(program) { RedirectStandardInput = true, RedirectStandardOutput = true })!;
        try
        {
            Assert.Contains("engine_test", RunningPrograms.Find(folder.Path));
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
    }

    // the expected hash comes from running Tempest Item Remover.html on the same save
    [RealFilesFact]
    public void RealSaveGivesTheSameBytesAsTheHtmlTool()
    {
        string source = RealSave("userdata0000");
        string path = folder.Write($@"{SaveFolder}\userdata0000", File.ReadAllBytes(source));
        SaveFile save = SaveFile.Load(path);

        Clean(path, save, save.Goods.Where(item => item.Id is 198610 or 198611 or 198612));

        Assert.Equal(
            "8BF775410B65AFC3C3768374824700DE85BEB3E6333B1D784E565E688BB12B80",
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
        Assert.Equal((469, 33), (SaveFile.Load(path).Inventory.MainCount, SaveFile.Load(path).Inventory.SecondCount));
    }

    private string WriteSave() => folder.Write($@"{SaveFolder}\userdata0000", data);

    private string Clean(string path, SaveFile save, IEnumerable<SavedItem> items) =>
        SaveCleaner.Clean(folder.Path, path, save, [.. items], () => []);

    private void AssertNothingChanged(string path, int backups)
    {
        Assert.Equal(data, File.ReadAllBytes(path));
        Assert.Equal(["backup0000", "userdata0000"], Names(Path.GetDirectoryName(path)!));
        Assert.Equal(backups, Directory.GetDirectories(Path.Combine(folder.Path, "user"), "save-backup_*").Length);
    }

    private static IEnumerable<string?> Names(string path) => Directory.GetFiles(path).Select(Path.GetFileName).Order();
}
