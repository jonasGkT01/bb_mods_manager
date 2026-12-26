using System.Globalization;
using BbModsManager.Core.Formats;

namespace BbModsManager.Core.Saves;

/// <summary>Removes items from a save on disk, after a verified backup.</summary>
public static class SaveCleaner
{
    /// <summary>
    /// Backs up all the saves, then replaces this one. Stops without changing it if a check
    /// fails. Returns the folder of the backup.
    /// </summary>
    /// <param name="findRunning">Gives the names of the open programs that could use the save.</param>
    public static string Clean(
        string engineFolder,
        string savePath,
        SaveFile save,
        IReadOnlyCollection<SavedItem> items,
        Func<IReadOnlyList<string>> findRunning)
    {
        byte[] cleaned = save.Without(items);
        CheckOnlyRemoved(save, items, cleaned);

        CheckClosed(findRunning);
        CheckUnchanged(savePath, save);
        string backup = BackUp(engineFolder);

        // the name does not look like a save, and the folder is the same so that the file can be replaced at once
        string temporary = savePath + ".cleaned";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write))
            {
                stream.Write(cleaned);
                stream.Flush(flushToDisk: true);
            }
            CheckOnlyRemoved(save, items, File.ReadAllBytes(temporary));

            CheckClosed(findRunning);
            CheckUnchanged(savePath, save);
            File.Replace(temporary, savePath, null);
        }
        finally
        {
            File.Delete(temporary);
        }

        if (!File.ReadAllBytes(savePath).AsSpan().SequenceEqual(cleaned))
            throw new IOException($"The save was not written correctly. Restore it from '{backup}'.");
        return backup;
    }

    /// <summary>Stops if the game or Lantern Engine is open, because it could write the save too.</summary>
    public static void CheckClosed(Func<IReadOnlyList<string>> findRunning)
    {
        IReadOnlyList<string> running = findRunning();
        if (running.Count > 0)
            throw new IOException($"Close the game and Lantern Engine first. Open now: {string.Join(", ", running)}.");
    }

    private static void CheckUnchanged(string savePath, SaveFile save)
    {
        if (!File.ReadAllBytes(savePath).AsSpan().SequenceEqual(save.Data))
            throw new IOException("The save changed after its items were listed. It was not cleaned. Try again.");
    }

    private static string BackUp(string engineFolder)
    {
        string time = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        string backup = Path.Combine(engineFolder, "user", $"save-backup_{time}");
        string unfinished = backup + ".unfinished";
        if (Path.Exists(backup) || Path.Exists(unfinished))
            throw new IOException($"'{backup}' already exists. Try again.");

        string saves = SaveFile.SavesFolder(engineFolder);
        try
        {
            foreach (string file in Directory.GetFiles(saves, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(unfinished, Path.GetFileName(saves), Path.GetRelativePath(saves, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
                if (!File.ReadAllBytes(copy).AsSpan().SequenceEqual(File.ReadAllBytes(file)))
                    throw new IOException($"The backup of '{file}' is not correct. The save was not changed.");
            }
            Directory.Move(unfinished, backup);
        }
        catch
        {
            if (Directory.Exists(unfinished))
                Directory.Delete(unfinished, recursive: true);
            throw;
        }
        return backup;
    }

    /// <summary>Checks the result on its own, by reading it again and comparing it with the original.</summary>
    private static void CheckOnlyRemoved(SaveFile save, IReadOnlyCollection<SavedItem> items, byte[] cleaned)
    {
        SaveFile result = SaveFile.Read(cleaned);
        bool correct = result.Goods.SequenceEqual(save.Goods.Except(items))
            && Total(result) == Total(save) - items.Count;

        byte[] before = [.. save.Data];
        byte[] after = [.. cleaned];
        foreach (SavedItem item in items)
            foreach (byte[] data in new[] { before, after })
            {
                data.AsSpan(item.SlotOffset, SaveFile.SlotSize).Clear();
                data.AsSpan(item.CountOffset, sizeof(uint)).Clear();
            }
        if (!correct || !before.AsSpan().SequenceEqual(after))
            throw new GameFormatException("Removing the items would change something else. The save was not changed.");

        static int Total(SaveFile file) =>
            file.Inventory.MainCount + file.Inventory.SecondCount + file.Storage.MainCount + file.Storage.SecondCount;
    }
}
