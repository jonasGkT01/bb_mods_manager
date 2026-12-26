using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;

namespace BbModsManager.Tests;

public class FmgMergerTests
{
    private static readonly Fmg Original = Texts((1, "one"), (2, "two"), (3, null));

    private readonly List<Conflict> conflicts = [];

    [Fact]
    public void DifferentChangesAreAllKept()
    {
        Fmg merged = Merge(
            Texts((1, "ONE"), (2, "two"), (3, null), (10, "ten")),
            Texts((1, "one"), (3, ""), (5, null)));

        Assert.Equal(Texts((1, "ONE"), (3, ""), (5, null), (10, "ten")).Texts, merged.Texts);
        Assert.Empty(conflicts);
    }

    [Fact]
    public void SameChangeInSeveralModsIsNotAConflict()
    {
        Fmg changed = Texts((1, "ONE"), (2, "two"), (3, null), (4, "four"));

        Assert.Equal(changed.Texts, Merge(changed, changed).Texts);
        Assert.Empty(conflicts);
    }

    [Fact]
    public void LowestModWinsATextChangedDifferently()
    {
        Fmg merged = Merge(Texts((1, "first"), (2, "two"), (3, null)), Texts((1, "second"), (2, "two"), (3, null)), Original);

        Assert.Equal("second", merged.Texts[1]);
        AssertConflict("text 1");
    }

    [Fact]
    public void LowestModWinsBetweenDeletingAndEditingAText()
    {
        Fmg merged = Merge(Texts((1, "ONE"), (2, "two"), (3, null)), Texts((2, "two"), (3, null)));

        Assert.False(merged.Texts.ContainsKey(1));
        AssertConflict("text 1");
    }

    private Fmg Merge(params Fmg[] mods) => FmgMerger.Merge(
        "Test", Original, [.. mods.Select((mod, i) => ($"mod{i + 1}", mod))], conflicts);

    private static Fmg Texts(params (int Id, string? Text)[] texts) =>
        new(new SortedDictionary<int, string?>(texts.ToDictionary(text => text.Id, text => text.Text)));

    private void AssertConflict(string item)
    {
        Conflict conflict = Assert.Single(conflicts);
        Assert.Equal(("Test", item, "mod2"), (conflict.File, conflict.Item, conflict.Winner));
        Assert.Equal(["mod1", "mod2"], conflict.Mods);
    }
}
