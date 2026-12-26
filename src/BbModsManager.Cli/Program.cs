using System.Text;
using BbModsManager.Core;
using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;

const string Usage = """
    Usage:
      bb_mods_manager merge --mod <top mod folder> --mod <lowest mod folder> --out <new folder>
      bb_mods_manager merge --mod <top mod folder> --mod <lowest mod folder> --dry-run

    Give --mod once per mod, from the top to the lowest. When mods change the same thing in
    different ways, the lowest one wins. With --dry-run nothing is written.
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
        if (options[i] == "--dry-run")
            dryRun = true;
        else if (options[i] == "--mod" && i + 1 < options.Length)
            paths.Add(options[++i]);
        else if (options[i] == "--out" && i + 1 < options.Length && output is null)
            output = options[++i];
        else
            throw new ArgumentException($"Unexpected option '{options[i]}'.\n\n{Usage}");

    if (paths.Count < 2)
        throw new ArgumentException($"Give at least two mods to merge.\n\n{Usage}");
    if (output is null && !dryRun)
        throw new ArgumentException($"Give the new folder with --out, or add --dry-run to see only the report.\n\n{Usage}");

    Config config = Config.Load(Path.GetFullPath(Config.FileName));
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
