using System.Text;
using BbModsManager.Core;
using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;
using BbModsManager.Core.Saves;

const string Usage = """
    Usage:
      bb_mods_manager merge --mod <top mod folder> --mod <lowest mod folder> --out <folder>
      bb_mods_manager merge --mod <top mod folder> --mod <lowest mod folder> --dry_run
      bb_mods_manager clean_save --save userdata0000 [--id <item ID>] [--dry_run]

    merge: give --mod once per mod, from the top to the lowest. When mods change the same
    thing in different ways, the lowest one wins. The merged mod is created in the --out
    folder and is called all_merged_mods. With --dry_run nothing is written.

    clean_save: lists the items in the save that do not exist in the game with the mods
    enabled now, and asks which ones to remove. To look for certain items instead, give
    --id once per item. All the saves are backed up before a change. With --dry_run nothing
    is changed.
    """;

Console.OutputEncoding = Encoding.UTF8;
try
{
    switch (args)
    {
        case []:
            Console.WriteLine($"{AppInfo.Name} {AppInfo.Version}\n\n{Usage}");
            return 0;
        case ["merge", .. string[] options]:
            Merge(options);
            return 0;
        case ["clean_save", .. string[] options]:
            CleanSave(options);
            return 0;
        default:
            throw new ArgumentException($"Unknown command '{args[0]}'.\n\n{Usage}");
    }
}
catch (Exception e) when (e is ArgumentException or GameFormatException or IOException
    or InvalidDataException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 1;
}

static void Merge(string[] options)
{
    var paths = new List<string>();
    string? output = null;
    bool dryRun = false;
    for (int i = 0; i < options.Length; i++)
        if (options[i] == "--dry_run")
            dryRun = true;
        else if (options[i] == "--mod" && i + 1 < options.Length)
            paths.Add(options[++i]);
        else if (options[i] == "--out" && i + 1 < options.Length && output is null)
            output = Path.Combine(options[++i], ModWriter.ModName);
        else
            throw new ArgumentException($"Unexpected option '{options[i]}'.\n\n{Usage}");

    if (paths.Count < 2)
        throw new ArgumentException($"Give at least two mods to merge.\n\n{Usage}");
    if (output is null && !dryRun)
        throw new ArgumentException($"Give the folder for the merged mod with --out, or add --dry_run to see only the report.\n\n{Usage}");

    Config config = Config.Load(Path.Combine(AppContext.BaseDirectory, Config.FileName));
    string[] protectedFolders = [GameInstallFolder(config.Game), .. paths];
    if (output is not null)
        ModWriter.CheckOutput(output, protectedFolders);

    ModFolder[] mods = [.. paths.Select(path => ModFolder.Open(path, config.Game))];
    if (mods.DistinctBy(mod => mod.Name, StringComparer.OrdinalIgnoreCase).Count() < mods.Length)
        throw new ArgumentException("Two of the mod folders have the same name.");

    MergeResult result = ModMerger.Merge(config.Game, mods);
    PrintReport(mods, result);
    if (dryRun || output is null)
    {
        Console.WriteLine("Dry run: nothing was written.");
        return;
    }

    ModWriter.Write(result, output, protectedFolders);
    Console.WriteLine($"\nWritten and checked: {Path.GetFullPath(output)} ({result.Files.Count} files)");
    Console.WriteLine("Move this folder into the mods folder of Lantern Engine and disable the mods it replaces.");
}

// dvdroot_ps4 is only a part of the game, so protect the whole folder that contains it
static string GameInstallFolder(string game)
{
    string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(game));
    return Path.GetFileName(folder).Equals(ModFolder.GameRoot, StringComparison.OrdinalIgnoreCase)
        ? Path.GetDirectoryName(folder)!
        : folder;
}

static void CleanSave(string[] options)
{
    string? name = null;
    var ids = new List<int>();
    bool dryRun = false;
    for (int i = 0; i < options.Length; i++)
        if (options[i] == "--save" && i + 1 < options.Length && name is null)
            name = options[++i];
        else if (options[i] == "--id" && i + 1 < options.Length && int.TryParse(options[i + 1], out int id))
        {
            ids.Add(id);
            i++;
        }
        else if (options[i] == "--dry_run")
            dryRun = true;
        else
            throw new ArgumentException($"Unexpected option '{options[i]}'.\n\n{Usage}");
    if (name is null)
        throw new ArgumentException($"Give the save with --save.\n\n{Usage}");

    Config config = Config.Load(Path.Combine(AppContext.BaseDirectory, Config.FileName));
    string engine = config.RequireEngine();
    string path = SaveFile.Find(engine, name);
    SaveFile save = SaveFile.Load(path);
    Console.WriteLine($"Save: {path}");
    foreach (ItemStore store in new[] { save.Inventory, save.Storage })
        Console.WriteLine($"  {store.Place}: {store.MainCount} items in the main list, {store.SecondCount} in the second");

    SavedItem[] items;
    if (ids.Count > 0)
    {
        items = [.. save.Goods.Where(item => ids.Contains(item.Id))];
        PrintItems("Items with the given IDs", items);
        PrintList("IDs not in the save", ids.Except(save.Goods.Select(item => item.Id)).Select(id => $"{id}"));
    }
    else
    {
        string settings = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lantern Engine", "settings.json");
        ActiveParams active = ActiveParams.Load(engine, settings, config.Game);
        Console.WriteLine($"Active gameparam: {active.Source}");
        items = [.. save.Goods.Where(item => !active.ItemIds.Contains(item.Id))];
        PrintItems("Items that do not exist in the game now", items);
        if (items.Length == 0 && active.Source != ActiveParams.OriginalGame)
            Console.WriteLine(
                $"\nThe mod '{active.Source}' is enabled, so its items count as existing. "
                + "To remove them, disable it in Lantern Engine first.");
    }

    SavedItem[] chosen = [];
    if (items.Length > 0 && !dryRun)
    {
        SaveCleaner.CheckClosed(FindRunning);
        chosen = AskItems(items);
    }
    if (chosen.Length == 0)
    {
        Console.WriteLine("\nThe save was not changed.");
        return;
    }

    string backup = SaveCleaner.Clean(engine, path, save, chosen, FindRunning);
    Console.WriteLine($"\nRemoved and checked: {string.Join(", ", chosen.Select(item => item.Id))}");
    Console.WriteLine($"Backup of all the saves: {backup}");
    WarnAboutGameBackup(path, chosen);

    IReadOnlyList<string> FindRunning() => RunningPrograms.Find(engine);
}

static void PrintItems(string title, SavedItem[] items) =>
    PrintList(title, items.Select((item, i) => $"{i + 1}. {item.Id}, quantity {item.Quantity}, in the {item.Place}"));

static SavedItem[] AskItems(SavedItem[] items)
{
    Console.Write("\nNumbers in the list to remove, separated by spaces, or \"all\". Press Enter to remove none: ");
    string answer = Console.ReadLine()?.Trim() ?? "";
    if (answer.Equals("all", StringComparison.OrdinalIgnoreCase))
        return items;
    return [.. answer.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Select(
        text => int.TryParse(text, out int number) && number >= 1 && number <= items.Length
            ? items[number - 1]
            : throw new ArgumentException($"'{text}' is not a number in the list. The save was not changed."))];
}

// the game keeps its own copy of a save, such as backup0000 for userdata0000
static void WarnAboutGameBackup(string path, SavedItem[] removed)
{
    string copy = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileName(path).Replace("userdata", "backup"));
    if (!File.Exists(copy))
        return;
    try
    {
        if (SaveFile.Load(copy).Goods.Any(item => removed.Any(other => other.Id == item.Id)))
            Console.WriteLine($"Warning: the game's own copy, {Path.GetFileName(copy)}, still has removed items. It was not changed.");
    }
    catch (GameFormatException e)
    {
        Console.WriteLine($"Warning: the game's own copy, {Path.GetFileName(copy)}, could not be checked. {e.Message}");
    }
}

static void PrintReport(ModFolder[] mods, MergeResult result)
{
    Console.WriteLine("Mods, from the top to the lowest:");
    foreach (ModFolder mod in mods)
        Console.WriteLine($"  {mod.Name} ({mod.GameFiles.Count} game files)");

    MergedFile[] copied = [.. result.Files.Where(file => file.Archive is null && file.Mods.Count > 0)];
    MergedFile[] merged = [.. result.Files.Where(file => file.Archive is not null)];
    PrintList("Copied files", copied.Select(file => $"{file.Path} ({file.Mods[^1]})"));
    PrintList("Same as the original game", result.Files.Where(file => file.Mods.Count == 0).Select(file => file.Path));

    Console.WriteLine($"\nMerged files: {merged.Length}");
    foreach (MergedFile file in merged)
    {
        Console.WriteLine($"  {file.Path}");
        foreach (MergedPart part in file.Parts)
            Console.WriteLine(
                $"    {part.Name}: {string.Join(", ", part.Changes.Select(change => $"{change.Count} changed by {change.Mod}"))}");
    }

    PrintList("Conflicts", result.Conflicts.Select(conflict =>
        $"{conflict.File}, {conflict.Item}: changed by {string.Join(", ", conflict.Mods)}. Used: {conflict.Winner}"));
    PrintList("Left out, not game files", mods.SelectMany(mod => mod.LeftOut.Select(file => $"{mod.Name}: {file}")));
    PrintList("Items without a name, shown as ?GoodsName? in the game", result.UnnamedItems
        .GroupBy(item => item.Id, item => item.Language)
        .Select(item => $"{item.Key}, in: {string.Join(", ", item)}"));

    Console.WriteLine("\nPatches are not merged. Enable the ones your mods need in Lantern Engine.");
}

static void PrintList(string title, IEnumerable<string> lines)
{
    string[] all = [.. lines];
    Console.WriteLine($"\n{title}: {all.Length}");
    foreach (string line in all)
        Console.WriteLine($"  {line}");
}
