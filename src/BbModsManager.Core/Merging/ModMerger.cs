using BbModsManager.Core.Formats;

namespace BbModsManager.Core.Merging;

/// <summary>A param or text list inside a merged archive, with how much each mod changes in it.</summary>
public sealed record MergedPart(string Name, IReadOnlyList<(string Mod, int Count)> Changes);

/// <summary>
/// One file of the merged mod. It is either a copy of the source file, or an archive put
/// together from several mods. Mods lists those that change the original.
/// </summary>
public sealed record MergedFile(
    string Path, IReadOnlyList<string> Mods, string? Source, Bnd4? Archive, IReadOnlyList<MergedPart> Parts);

/// <summary>An item added by a mod that has no name in a language of the game.</summary>
public sealed record UnnamedItem(int Id, string Language);

public sealed record MergeResult(
    IReadOnlyList<MergedFile> Files, IReadOnlyList<Conflict> Conflicts, IReadOnlyList<UnnamedItem> UnnamedItems);

/// <summary>Works out the contents of the merged mod. It only reads files.</summary>
public sealed class ModMerger
{
    private const string ParamArchive = ".parambnd.dcx";
    private const string TextArchive = ".msgbnd.dcx";
    private const string ItemParam = "EquipParamGoods";
    private const string ItemNames = "アイテム名";

    internal static readonly string GameParamPath = Path.Combine("param", "gameparam", "gameparam.parambnd.dcx");
    private static readonly string DefinitionsPath = Path.Combine("paramdef", "paramdef.paramdefbnd.dcx");

    private readonly string gameFolder;
    private readonly IReadOnlyList<ModFolder> mods;
    private readonly List<Conflict> conflicts = [];
    private readonly Lazy<Dictionary<string, ParamDef>> definitions;

    private ModMerger(string gameFolder, IReadOnlyList<ModFolder> mods)
    {
        this.gameFolder = gameFolder;
        this.mods = mods;
        definitions = new(() => ReadArchive(Path.Combine(gameFolder, DefinitionsPath)).Files
            .Select(file => ParamDef.Read(file.Data)).ToDictionary(definition => definition.TypeName));
    }

    /// <summary>Mods go from the top to the lowest.</summary>
    public static MergeResult Merge(string gameFolder, IReadOnlyList<ModFolder> mods)
    {
        var merger = new ModMerger(gameFolder, mods);
        var files = mods.SelectMany(mod => mod.GameFiles.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(merger.MergeFile)
            .ToList();
        return new MergeResult(files, merger.conflicts, merger.FindUnnamedItems(files));
    }

    private MergedFile MergeFile(string path)
    {
        string gameFile = Path.Combine(gameFolder, path);
        string? original = File.Exists(gameFile) ? gameFile : null;
        var sources = mods.Where(mod => mod.GameFiles.ContainsKey(path))
            .Select(mod => (Mod: mod.Name, File: (string?)mod.GameFiles[path])).ToList();
        var changes = sources.Where(source => !SameContent(original, source.File)).ToList();
        string[] changedBy = [.. changes.Select(change => change.Mod)];

        bool isParams = path.EndsWith(ParamArchive, StringComparison.OrdinalIgnoreCase);
        bool isTexts = path.EndsWith(TextArchive, StringComparison.OrdinalIgnoreCase);
        if (original is not null && (isParams || isTexts)
            && changes.Any(change => !SameContent(change.File, changes[0].File)))
        {
            var (archive, parts) = MergeArchive(
                path,
                ReadArchive(original),
                [.. changes.Select(change => (change.Mod, ReadArchive(change.File!)))],
                isParams ? MergeParam : MergeTexts);
            return new MergedFile(path, changedBy, null, archive, parts);
        }

        string? winner = ThreeWay.Resolve(
            original, sources, SameContent, names => conflicts.Add(new Conflict(path, "whole file", names)));
        return new MergedFile(path, changedBy, winner, null, []);
    }

    private delegate (byte[] Data, int[] Changes) MergePart(
        string name, byte[] original, IReadOnlyList<(string Mod, byte[] Data)> mods);

    private static (Bnd4, List<MergedPart>) MergeArchive(
        string path, Bnd4 original, IReadOnlyList<(string Mod, Bnd4 Archive)> mods, MergePart mergePart)
    {
        foreach (var (mod, archive) in mods)
            if (!archive.Files.Select(file => (file.Id, file.Name)).SequenceEqual(
                original.Files.Select(file => (file.Id, file.Name))))
                throw new GameFormatException($"{path}: '{mod}' does not have the same list of files as the original.");

        var files = new List<BndFile>();
        var parts = new List<MergedPart>();
        for (int i = 0; i < original.Files.Count; i++)
        {
            BndFile file = original.Files[i];
            string name = ShortName(file);
            var (data, changes) = mergePart(name, file.Data, [.. mods.Select(mod => (mod.Mod, mod.Archive.Files[i].Data))]);
            files.Add(file with { Data = data });
            if (changes.Any(count => count > 0))
                parts.Add(new MergedPart(
                    name, [.. mods.Zip(changes, (mod, count) => (mod.Mod, count)).Where(change => change.count > 0)]));
        }
        return (original with { Files = files }, parts);
    }

    private (byte[], int[]) MergeParam(string name, byte[] original, IReadOnlyList<(string Mod, byte[] Data)> mods) =>
        MergeChanged(
            original, mods, Param.Read, ParamMerger.CountChanges,
            (param, changed) => ParamMerger.Merge(
                name, param, changed, definitions.Value.GetValueOrDefault(param.TypeName), conflicts).Write());

    private (byte[], int[]) MergeTexts(string name, byte[] original, IReadOnlyList<(string Mod, byte[] Data)> mods) =>
        MergeChanged(
            original, mods, Fmg.Read, FmgMerger.CountChanges,
            (texts, changed) => FmgMerger.Merge(name, texts, changed, conflicts).Write());

    /// <summary>Rewrites a param or text list only if several mods change it. Otherwise its bytes are kept.</summary>
    private static (byte[], int[]) MergeChanged<T>(
        byte[] original,
        IReadOnlyList<(string Mod, byte[] Data)> mods,
        Func<byte[], T> read,
        Func<T, T, int> countChanges,
        Func<T, IReadOnlyList<(string, T)>, byte[]> merge)
    {
        T before = read(original);
        var after = mods.Select(mod => (mod.Mod, Value: read(mod.Data))).ToList();
        int[] changes = [.. after.Select(mod => countChanges(before, mod.Value))];
        int[] changed = [.. Enumerable.Range(0, mods.Count).Where(i => changes[i] > 0)];
        byte[] data = changed.Length switch
        {
            0 => original,
            1 => mods[changed[0]].Data,
            _ => merge(before, [.. changed.Select(i => after[i])]),
        };
        return (data, changes);
    }

    /// <summary>The game shows an item without a name as "?GoodsName?".</summary>
    private List<UnnamedItem> FindUnnamedItems(IReadOnlyList<MergedFile> files)
    {
        if (!files.Any(file => IsAt(file, GameParamPath) && file.Mods.Count > 0))
            return [];

        int[] added = [.. ItemIds(FinalArchive(GameParamPath)).Except(ItemIds(ReadArchive(Path.Combine(gameFolder, GameParamPath))))];
        string textFolder = Path.Combine(gameFolder, "msg");
        if (added.Length == 0 || !Directory.Exists(textFolder))
            return [];

        var unnamed = new List<UnnamedItem>();
        foreach (string folder in Directory.GetDirectories(textFolder).Order())
        {
            string language = Path.GetFileName(folder);
            string path = Path.Combine("msg", language, "item.msgbnd.dcx");
            if (!File.Exists(Path.Combine(gameFolder, path)))
                continue;
            Fmg names = Fmg.Read(Part(FinalArchive(path), ItemNames));
            unnamed.AddRange(added
                .Where(id => string.IsNullOrEmpty(names.Texts.GetValueOrDefault(id)))
                .Select(id => new UnnamedItem(id, language)));
        }
        return unnamed;

        Bnd4 FinalArchive(string path)
        {
            MergedFile? file = files.FirstOrDefault(file => IsAt(file, path));
            return file?.Archive ?? ReadArchive(file?.Source ?? Path.Combine(gameFolder, path));
        }

        static bool IsAt(MergedFile file, string path) => file.Path.Equals(path, StringComparison.OrdinalIgnoreCase);
    }

    internal static IEnumerable<int> ItemIds(Bnd4 gameParam) =>
        Param.Read(Part(gameParam, ItemParam)).Rows.Select(row => row.Id);

    private static byte[] Part(Bnd4 archive, string name) =>
        archive.Files.SingleOrDefault(file => ShortName(file) == name)?.Data
        ?? throw new GameFormatException($"The archive does not have exactly one '{name}'.");

    private static string ShortName(BndFile file) => Path.GetFileNameWithoutExtension(file.Name);

    internal static Bnd4 ReadArchive(string path)
    {
        try
        {
            return Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(path)));
        }
        catch (GameFormatException e)
        {
            throw new GameFormatException($"'{path}': {e.Message}", e);
        }
    }

    // a file that was only compressed again is not a change
    private static bool SameContent(string? path, string? other)
    {
        if (path is null || other is null)
            return path == other;

        byte[] a = File.ReadAllBytes(path);
        byte[] b = File.ReadAllBytes(other);
        return a.AsSpan().SequenceEqual(b) || Uncompressed(a).AsSpan().SequenceEqual(Uncompressed(b));
    }

    private static byte[] Uncompressed(byte[] file)
    {
        try
        {
            return Dcx.Decompress(file);
        }
        catch (GameFormatException)
        {
            return file; // not compressed this way, so compare it as it is
        }
    }
}
