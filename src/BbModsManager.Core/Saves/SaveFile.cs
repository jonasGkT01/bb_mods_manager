using System.Text.RegularExpressions;
using BbModsManager.Core.Formats;
using static BbModsManager.Core.Formats.Bytes;

namespace BbModsManager.Core.Saves;

/// <summary>
/// An item that is not equipment, such as a consumable or a key item (the game calls them
/// goods), with the positions in the save of its slot and of the count of its list.
/// </summary>
public sealed record SavedItem(string Place, int Id, uint Quantity, int SlotOffset, int CountOffset);

/// <summary>The inventory or the storage. The game keeps each one in a main and a second list.</summary>
public sealed record ItemStore(string Place, int MainCount, int SecondCount, IReadOnlyList<SavedItem> Goods);

/// <summary>The items in the save of one character.</summary>
public sealed partial record SaveFile(byte[] Data, ItemStore Inventory, ItemStore Storage)
{
    private const int FileSize = 0x140000;
    internal const int SlotSize = 16;
    private const int MainSlots = 1984;
    private const int SecondSlots = 64;
    private const int SecondListOffset = sizeof(uint) + MainSlots * SlotSize;
    private const int StoreSize = SecondListOffset + sizeof(uint) + SecondSlots * SlotSize;
    private const uint NoItem = 0xFFFFFFFF;
    private const uint GoodsType = 0x4; // top four bits of the item ID
    private const uint GoodsHandleType = 0xB; // top four bits of the handle
    private const uint LowestHandleType = 0x8;
    private const uint IdMask = 0x0FFFFFFF;

    public IEnumerable<SavedItem> Goods => Inventory.Goods.Concat(Storage.Goods);

    public static string SavesFolder(string engineFolder) => Path.Combine(engineFolder, "user", "savedata");

    /// <summary>Finds a save by its name, such as userdata0000, in the folder of Lantern Engine.</summary>
    public static string Find(string engineFolder, string name)
    {
        if (!CharacterSaveName().IsMatch(name))
            throw new ArgumentException($"'{name}' is not a character save. Use a name from userdata0000 to userdata0009.");

        string saves = SavesFolder(engineFolder);
        if (!Directory.Exists(saves))
            throw new DirectoryNotFoundException($"The save folder '{saves}' does not exist.");

        // the folders are: user number, game code, name of the save data
        string[] found = [.. Directory.GetDirectories(saves).SelectMany(Directory.GetDirectories)
            .Select(game => Path.Combine(game, "SPRJ0005", name)).Where(File.Exists)];
        return found.Length switch
        {
            0 => throw new FileNotFoundException($"There is no '{name}' in '{saves}'."),
            1 => found[0],
            _ => throw new GameFormatException($"There are several '{name}': {string.Join(", ", found)}."),
        };
    }

    public static SaveFile Load(string path)
    {
        // let other programs keep using the file
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] save = new byte[stream.Length];
        stream.ReadExactly(save);
        return Read(save);
    }

    public static SaveFile Read(byte[] save)
    {
        if (save.Length != FileSize)
            throw new GameFormatException($"The save has {save.Length} bytes instead of {FileSize}.");
        if (save.AsSpan().IndexOfAnyExcept((byte)0) < 0)
            throw new GameFormatException("The save is empty: it has no character.");

        // find the item lists by their structure, because their position can change
        var stores = new List<int>();
        for (int offset = 0; offset + StoreSize <= save.Length;)
            if (IsList(save, offset, MainSlots) && IsList(save, offset + SecondListOffset, SecondSlots))
            {
                stores.Add(offset);
                offset += StoreSize;
            }
            else
                offset += sizeof(uint);

        if (stores.Count != 2)
            throw new GameFormatException(
                $"The save has {stores.Count} groups of item lists instead of 2 (inventory and storage).");
        return new SaveFile(save, ReadStore(save, stores[0], "inventory"), ReadStore(save, stores[1], "storage"));
    }

    /// <summary>A copy of the save without some of its items. The other slots stay where they are.</summary>
    public byte[] Without(IReadOnlyCollection<SavedItem> items)
    {
        byte[] save = [.. Data];
        foreach (SavedItem item in items)
        {
            save.AsSpan(item.SlotOffset, SlotSize).Clear();
            SetUInt32(save, item.SlotOffset + 4, NoItem);
            SetUInt32(save, item.CountOffset, UInt32At(save, item.CountOffset) - 1);
        }

        // each item that stays accounts for one item ID and one handle
        foreach (int id in items.Select(item => item.Id).Distinct())
        {
            int remaining = Goods.Except(items).Count(item => item.Id == id);
            if (CountValues(save, GoodsType << 28 | (uint)id) != remaining
                || CountValues(save, GoodsHandleType << 28 | (uint)id) != remaining)
                throw new GameFormatException(
                    $"The item {id} is also used in another part of the save, so it cannot be removed safely.");
        }
        return save;
    }

    private static int CountValues(byte[] save, uint value)
    {
        int count = 0;
        for (int offset = 0; offset < save.Length; offset += sizeof(uint))
            if (UInt32At(save, offset) == value)
                count++;
        return count;
    }

    /// <summary>A list is a count and a fixed number of slots, of which as many as the count are filled.</summary>
    private static bool IsList(byte[] save, int offset, int slots)
    {
        uint count = UInt32At(save, offset);
        if (count > slots)
            return false;

        int filled = 0;
        for (int i = 0; i < slots; i++)
        {
            int slot = SlotAt(offset, i);
            uint handle = UInt32At(save, slot);
            uint id = UInt32At(save, slot + 4);
            uint quantity = UInt32At(save, slot + 8);
            if (handle == 0 && id == NoItem && quantity == 0)
                continue;
            if (handle >> 28 < LowestHandleType || id == NoItem || quantity == 0)
                return false;
            filled++;
        }
        return filled == count;
    }

    private static ItemStore ReadStore(byte[] save, int offset, string place)
    {
        var goods = new List<SavedItem>();
        ReadGoods(offset, MainSlots);
        ReadGoods(offset + SecondListOffset, SecondSlots);
        return new ItemStore(
            place, (int)UInt32At(save, offset), (int)UInt32At(save, offset + SecondListOffset), goods);

        void ReadGoods(int list, int slots)
        {
            for (int i = 0; i < slots; i++)
            {
                int slot = SlotAt(list, i);
                uint handle = UInt32At(save, slot);
                uint id = UInt32At(save, slot + 4);
                if (handle == 0 || id >> 28 != GoodsType)
                    continue;
                if (handle != (GoodsHandleType << 28 | id & IdMask))
                    throw new GameFormatException($"The item at 0x{slot:X} of the save is not the expected one.");
                goods.Add(new SavedItem(place, (int)(id & IdMask), UInt32At(save, slot + 8), slot, list));
            }
        }
    }

    private static int SlotAt(int list, int index) => list + sizeof(uint) + index * SlotSize;

    [GeneratedRegex(@"^userdata000[0-9]\z")]
    private static partial Regex CharacterSaveName();
}
