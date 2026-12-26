using BbModsManager.Core.Formats;
using BbModsManager.Core.Saves;

namespace BbModsManager.Tests;

public sealed class SaveFileTests : IDisposable
{
    internal const int InventoryOffset = 0x1004;
    internal const int StorageOffset = 0xA000;
    private const int SecondList = 4 + 1984 * 16;

    private readonly TempFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void GoodsOfAllListsAreRead()
    {
        byte[] save = EmptyLists();
        AddGoods(save, InventoryOffset, slot: 0, id: 100, quantity: 5);
        AddGoods(save, InventoryOffset, slot: 1983, id: 101, quantity: 1); // gaps are normal
        AddItem(save, InventoryOffset, slot: 7, handle: 0x80000001, id: 5000, quantity: 1); // a weapon
        AddGoods(save, InventoryOffset + SecondList, slot: 63, id: 102, quantity: 1);
        AddGoods(save, StorageOffset, slot: 3, id: 100, quantity: 600);

        SaveFile read = SaveFile.Read(save);

        Assert.Equal((3, 1), (read.Inventory.MainCount, read.Inventory.SecondCount));
        Assert.Equal((1, 0), (read.Storage.MainCount, read.Storage.SecondCount));
        Assert.Equal(
            [("inventory", 100, 5), ("inventory", 101, 1), ("inventory", 102, 1), ("storage", 100, 600)],
            read.Goods.Select(item => (item.Place, item.Id, (int)item.Quantity)));
    }

    [Fact]
    public void EmptySaveGivesAClearMessage() =>
        Assert.Contains("no character", Assert.Throws<GameFormatException>(() => SaveFile.Read(new byte[0x140000])).Message);

    [Fact]
    public void SaveOfAnotherSizeIsRejected() =>
        Assert.Throws<GameFormatException>(() => SaveFile.Read(EmptyLists()[..^1]));

    [Theory]
    [InlineData(0, 2)] // the count does not match the filled slots
    [InlineData(4 + 4, 0xFFFFFFFF)] // a filled slot without an item
    [InlineData(4 + 8, 0)] // a filled slot without a quantity
    [InlineData(4, 0x70000064)] // unknown kind of handle
    [InlineData(4, 0xB0000065)] // the handle belongs to another item
    public void UnexpectedListIsRejected(int offset, uint value)
    {
        byte[] save = EmptyLists();
        AddGoods(save, InventoryOffset, slot: 0, id: 100, quantity: 5);
        Assert.Single(SaveFile.Read(save).Goods);
        Set(save, InventoryOffset + offset, value);

        Assert.Throws<GameFormatException>(() => SaveFile.Read(save));
    }

    [Fact]
    public void ThirdGroupOfListsIsRejected()
    {
        byte[] save = EmptyLists();
        WriteEmptyLists(save, 0x20000);

        Assert.Throws<GameFormatException>(() => SaveFile.Read(save));
    }

    [Theory]
    [InlineData("userdata0010")]
    [InlineData("backup0000")]
    [InlineData("userdata0000\n")]
    [InlineData(@"x\userdata0000")]
    public void OtherFileNamesAreRejected(string name) =>
        Assert.Throws<ArgumentException>(() => SaveFile.Find(folder.Path, name));

    [Fact]
    public void SaveIsFoundOnlyWhenThereIsExactlyOne()
    {
        folder.Write(@"user\savedata\1\GAME1\SPRJ0005\other", []);
        Assert.Throws<FileNotFoundException>(() => SaveFile.Find(folder.Path, "userdata0003"));

        string path = folder.Write(@"user\savedata\1\GAME1\SPRJ0005\userdata0003", []);
        Assert.Equal(path, SaveFile.Find(folder.Path, "userdata0003"));

        folder.Write(@"user\savedata\1\GAME2\SPRJ0005\userdata0003", []);
        Assert.Throws<GameFormatException>(() => SaveFile.Find(folder.Path, "userdata0003"));
    }

    [RealFilesFact]
    public void RealSaveHasTheThreeLeftoverItems()
    {
        SaveFile save = SaveFile.Load(RealSave("userdata0000"));
        HashSet<int> original = [.. TestData.Params("original")["EquipParamGoods"].Rows.Select(row => row.Id)];

        Assert.Equal((472, 33), (save.Inventory.MainCount, save.Inventory.SecondCount));
        Assert.Equal((43, 0), (save.Storage.MainCount, save.Storage.SecondCount));
        Assert.Equal(
            [("inventory", 198610, 1), ("inventory", 198611, 1), ("inventory", 198612, 1)],
            save.Goods.Where(item => !original.Contains(item.Id)).OrderBy(item => item.Id)
                .Select(item => (item.Place, item.Id, (int)item.Quantity)));
    }

    [RealFilesFact]
    public void RealEmptySavesGiveAClearMessage()
    {
        for (int i = 1; i <= 9; i++)
            Assert.Contains("no character", Assert.Throws<GameFormatException>(
                () => SaveFile.Load(RealSave($"userdata000{i}"))).Message);
    }

    internal static string RealSave(string name) => Assert.Single(
        Directory.GetFiles(Path.Combine(TestData.Folder, "saves"), name, SearchOption.AllDirectories));

    internal static byte[] EmptyLists()
    {
        byte[] save = new byte[0x140000];
        WriteEmptyLists(save, InventoryOffset);
        WriteEmptyLists(save, StorageOffset);
        return save;
    }

    private static void WriteEmptyLists(byte[] save, int offset)
    {
        for (int i = 0; i < 1984; i++)
            Set(save, offset + 4 + i * 16 + 4, 0xFFFFFFFF);
        for (int i = 0; i < 64; i++)
            Set(save, offset + SecondList + 4 + i * 16 + 4, 0xFFFFFFFF);
    }

    internal static void AddGoods(byte[] save, int list, int slot, uint id, uint quantity) =>
        AddItem(save, list, slot, 0xB0000000 | id, 0x40000000 | id, quantity);

    private static void AddItem(byte[] save, int list, int slot, uint handle, uint id, uint quantity)
    {
        int offset = list + 4 + slot * 16;
        Set(save, offset, handle);
        Set(save, offset + 4, id);
        Set(save, offset + 8, quantity);
        Set(save, list, BitConverter.ToUInt32(save, list) + 1);
    }

    internal static void Set(byte[] save, int offset, uint value) => BitConverter.GetBytes(value).CopyTo(save, offset);
}
