namespace BbModsManager.Core.Merging;

/// <summary>
/// Several mods changed the same thing in different ways. The mods are in order, so the
/// last one is the lowest and its change is used.
/// </summary>
public sealed record Conflict(string File, string Item, IReadOnlyList<string> Mods)
{
    public string Winner => Mods[^1];
}

internal static class ThreeWay
{
    /// <summary>
    /// Returns the value of the lowest mod that changed the original, or the original if none
    /// did. Reports a conflict when the mods changed it in different ways.
    /// </summary>
    public static T Resolve<T>(
        T original,
        IReadOnlyList<(string Mod, T Value)> mods,
        Func<T, T, bool> same,
        Action<IReadOnlyList<string>> reportConflict)
    {
        var changes = mods.Where(mod => !same(original, mod.Value)).ToList();
        if (changes.Count == 0)
            return original;

        T winner = changes[^1].Value;
        if (changes.Any(change => !same(change.Value, winner)))
            reportConflict([.. changes.Select(change => change.Mod)]);
        return winner;
    }
}
