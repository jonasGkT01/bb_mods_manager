using BbModsManager.Core.Formats;

namespace BbModsManager.Core.Merging;

/// <summary>Merges the changes that several mods make to one list of texts.</summary>
public static class FmgMerger
{
    /// <summary>Mods go from the top to the lowest. Conflicts are added to the given list.</summary>
    public static Fmg Merge(
        string file, Fmg original, IReadOnlyList<(string Mod, Fmg Fmg)> mods, List<Conflict> conflicts)
    {
        var merged = new SortedDictionary<int, string?>();
        foreach (int id in mods.SelectMany(mod => mod.Fmg.Texts.Keys).Union(original.Texts.Keys))
        {
            var (exists, text) = ThreeWay.Resolve(
                Entry(original, id),
                [.. mods.Select(mod => (mod.Mod, Entry(mod.Fmg, id)))],
                (a, b) => a == b,
                names => conflicts.Add(new Conflict(file, $"text {id}", names)));
            if (exists)
                merged.Add(id, text);
        }
        return new Fmg(merged);
    }

    /// <summary>The number of texts that are added, deleted or different.</summary>
    public static int CountChanges(Fmg original, Fmg changed) =>
        original.Texts.Keys.Union(changed.Texts.Keys).Count(id => Entry(original, id) != Entry(changed, id));

    // an ID that is not in the list is not the same as an ID with a missing text
    private static (bool Exists, string? Text) Entry(Fmg fmg, int id) =>
        (fmg.Texts.TryGetValue(id, out string? text), text);
}
