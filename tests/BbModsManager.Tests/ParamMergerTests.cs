using BbModsManager.Core.Formats;
using BbModsManager.Core.Merging;

namespace BbModsManager.Tests;

public class ParamMergerTests
{
    // rows of two bytes: "low" and "high" share the first one, "last" is the second
    private static readonly ParamDef Definition = new("", 0, 2, [
        new ParamField("low", 0, [0x0F]), new ParamField("high", 0, [0xF0]), new ParamField("last", 1, [0xFF])]);

    private static readonly Param Original = Table((10, 0x11, 1), (30, 0x11, 1), (20, 0x11, 1));

    private readonly List<Conflict> conflicts = [];

    [Fact]
    public void ChangesToDifferentRowsAreAllKept()
    {
        Param merged = Merge(
            Table((10, 0x22, 1), (30, 0x11, 1), (20, 0x11, 1)),
            Table((10, 0x11, 1), (30, 0x11, 1), (20, 0x11, 7)));

        AssertRows(merged, (10, 0x22, 1), (30, 0x11, 1), (20, 0x11, 7));
        Assert.Empty(conflicts);
    }

    [Fact]
    public void ChangesToDifferentFieldsOfARowAreAllKept()
    {
        Param merged = Merge(
            Table((10, 0x12, 1), (30, 0x11, 1), (20, 0x11, 1)),
            Table((10, 0x31, 1), (30, 0x11, 1), (20, 0x11, 1)),
            Table((10, 0x11, 9), (30, 0x11, 1), (20, 0x11, 1)));

        AssertRows(merged, (10, 0x32, 9), (30, 0x11, 1), (20, 0x11, 1));
        Assert.Empty(conflicts);
    }

    [Fact]
    public void LowestModWinsTheSameFieldAndOtherFieldsAreKept()
    {
        Param merged = Merge(
            Table((10, 0x12, 5), (30, 0x11, 1), (20, 0x11, 1)),
            Table((10, 0x13, 1), (30, 0x11, 1), (20, 0x11, 1)),
            Original);

        AssertRows(merged, (10, 0x13, 5), (30, 0x11, 1), (20, 0x11, 1));
        AssertConflict("row 10, field low", "mod1", "mod2");
    }

    [Fact]
    public void SameChangeInSeveralModsIsNotAConflict()
    {
        Param changed = Table((10, 0x12, 5), (30, 0x11, 1), (20, 0x11, 1), (40, 1, 1));

        AssertRows(Merge(changed, changed), (10, 0x12, 5), (30, 0x11, 1), (20, 0x11, 1), (40, 1, 1));
        Assert.Empty(conflicts);
    }

    [Fact]
    public void AddedRowsGoWhereTheModsPlacedThem()
    {
        Param merged = Merge(
            Table((5, 0, 0), (10, 0x11, 1), (11, 0, 0), (14, 0, 0), (30, 0x11, 1), (20, 0x11, 1)),
            Table((10, 0x11, 1), (12, 0, 0), (13, 0, 0), (30, 0x11, 1), (20, 0x11, 1), (21, 0, 0)));

        Assert.Equal([5, 10, 11, 12, 13, 14, 30, 20, 21], merged.Rows.Select(row => row.Id));
        Assert.Empty(conflicts);
    }

    [Fact]
    public void LowestModWinsARowAddedDifferently()
    {
        Param merged = Merge(
            Table((10, 0x11, 1), (30, 0x11, 1), (20, 0x11, 1), (40, 1, 2)),
            Table((10, 0x11, 1), (30, 0x11, 1), (20, 0x11, 1), (40, 3, 1)));

        AssertRows(merged, (10, 0x11, 1), (30, 0x11, 1), (20, 0x11, 1), (40, 3, 1));
        AssertConflict("row 40", "mod1", "mod2");
    }

    [Fact]
    public void RowDeletedByOneModIsDeleted()
    {
        AssertRows(Merge(Table((10, 0x11, 1), (20, 0x11, 1)), Original), (10, 0x11, 1), (20, 0x11, 1));
        Assert.Empty(conflicts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LowestModWinsBetweenDeletingAndEditingARow(bool deletionIsLowest)
    {
        Param deleted = Table((10, 0x11, 1), (20, 0x11, 1));
        Param edited = Table((10, 0x11, 1), (30, 0x55, 1), (20, 0x11, 1));

        Param merged = deletionIsLowest ? Merge(edited, deleted) : Merge(deleted, edited);

        AssertRows(merged, [.. (deletionIsLowest ? deleted : edited).Rows.Select(row => (row.Id, row.Data[0], row.Data[1]))]);
        AssertConflict("row 30", "mod1", "mod2");
    }

    [Fact]
    public void RowsWithARepeatedIdAreToldApart()
    {
        Param original = Table((10, 1, 1), (10, 2, 2));

        Param merged = ParamMerger.Merge("Test", original, [
            ("mod1", Table((10, 1, 9), (10, 2, 3))), ("mod2", Table((10, 1, 1), (10, 2, 4)))], Definition, conflicts);

        AssertRows(merged, (10, 1, 9), (10, 2, 4));
        AssertConflict("row 10 (occurrence 2), field last", "mod1", "mod2");
    }

    [Fact]
    public void ChangedNumberOfRowsWithTheSameIdIsRejected() =>
        Assert.Throws<GameFormatException>(
            () => Merge(Table((10, 0x11, 1), (10, 0x11, 1), (30, 0x11, 1), (20, 0x11, 1))));

    [Fact]
    public void DefinitionIsNeededOnlyWhenSeveralModsChangeTheSameRow()
    {
        Param first = Table((10, 0x12, 1), (30, 0x11, 1), (20, 0x11, 1));
        Param second = Table((10, 0x31, 1), (30, 0x11, 1), (20, 0x11, 1));

        foreach (ParamDef? unusable in new[] { null, Definition with { RowSize = 3 }, Definition with { Version = 1 }, Definition with { TypeName = "X" } })
        {
            AssertRows(
                ParamMerger.Merge("Test", Original, [("mod1", first)], unusable, conflicts),
                (10, 0x12, 1), (30, 0x11, 1), (20, 0x11, 1));
            Assert.Throws<GameFormatException>(
                () => ParamMerger.Merge("Test", Original, [("mod1", first), ("mod2", second)], unusable, conflicts));
        }
    }

    [Fact]
    public void ParamWithAnotherStructureIsRejected()
    {
        Param otherVersion = Table((10, 1, 1));
        otherVersion.Header[0x08] = 9;
        Param otherRowSize = Original with { Rows = [new ParamRow(10, null, [1, 2, 3])] };

        Assert.Throws<GameFormatException>(() => Merge(otherVersion));
        Assert.Throws<GameFormatException>(() => Merge(otherRowSize));
    }

    [RealFilesTheory]
    [InlineData("Normal Amount of Grinding 1.1", "HuntersTempest_v2.0.1")]
    [InlineData("HuntersTempest_v2.0.1", "Normal Amount of Grinding 1.1")]
    public void RealModsMergeIntoTheExistingMergedFile(params string[] mods)
    {
        Dictionary<string, Param> original = TestData.Params("original");
        Dictionary<string, Param> expected = TestData.Params("expected");
        Dictionary<string, ParamDef> definitions = TestData.Definitions();
        var changed = mods.Select(mod => (mod, Params: TestData.Params(Path.Combine("mods", mod)))).ToList();

        foreach ((string name, Param param) in original)
        {
            Param merged = ParamMerger.Merge(
                name, param, [.. changed.Select(mod => (mod.mod, mod.Params[name]))], definitions[param.TypeName], conflicts);

            Assert.Equal((name, expected[name].Rows.Count), (name, merged.Rows.Count));
            foreach ((ParamRow a, ParamRow b) in expected[name].Rows.Zip(merged.Rows))
                Assert.True(a.Id == b.Id && a.Data.AsSpan().SequenceEqual(b.Data), $"{name}: row {a.Id} / {b.Id}");
        }
        Assert.Empty(conflicts);
    }

    private Param Merge(params Param[] mods) => ParamMerger.Merge(
        "Test", Original, [.. mods.Select((mod, i) => ($"mod{i + 1}", mod))], Definition, conflicts);

    private static Param Table(params (int Id, byte First, byte Second)[] rows) =>
        new(new byte[0x40], [.. rows.Select(row => new ParamRow(row.Id, null, [row.First, row.Second]))]);

    private static void AssertRows(Param param, params (int, byte, byte)[] rows) =>
        Assert.Equal(rows, param.Rows.Select(row => (row.Id, row.Data[0], row.Data[1])));

    private void AssertConflict(string item, params string[] mods)
    {
        Conflict conflict = Assert.Single(conflicts);
        Assert.Equal(("Test", item, mods[^1]), (conflict.File, conflict.Item, conflict.Winner));
        Assert.Equal(mods, conflict.Mods);
    }
}
