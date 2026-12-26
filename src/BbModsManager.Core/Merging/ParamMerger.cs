using BbModsManager.Core.Formats;
using static BbModsManager.Core.Formats.Bytes;

namespace BbModsManager.Core.Merging;

/// <summary>Merges the changes that several mods make to one param.</summary>
public static class ParamMerger
{
    /// <summary>
    /// Mods go from the top to the lowest. Conflicts are added to the given list. The
    /// definition is needed only when several mods change the same row.
    /// </summary>
    public static Param Merge(
        string file,
        Param original,
        IReadOnlyList<(string Mod, Param Param)> mods,
        ParamDef? definition,
        List<Conflict> conflicts)
    {
        foreach (var (mod, param) in mods)
            CheckSameStructure(file, original, mod, param);
        CheckRepeatedIds(file, original, mods);
        if (definition is not null && !Describes(definition, original))
            definition = null;

        Dictionary<RowKey, ParamRow> originalRows = RowsByKey(original);
        var modRows = mods.Select(mod => (mod.Mod, Rows: RowsByKey(mod.Param))).ToList();

        var merged = new List<ParamRow>();
        foreach (RowKey key in MergedOrder(original, mods))
        {
            ParamRow? row = MergeRow(
                file,
                key,
                originalRows.GetValueOrDefault(key),
                [.. modRows.Select(mod => (mod.Mod, mod.Rows.GetValueOrDefault(key)))],
                definition,
                conflicts);
            if (row is not null)
                merged.Add(row);
        }
        return original with { Rows = merged };
    }

    /// <summary>The number of rows that are added, deleted or have different data.</summary>
    public static int CountChanges(Param original, Param changed)
    {
        Dictionary<RowKey, ParamRow> before = RowsByKey(original);
        Dictionary<RowKey, ParamRow> after = RowsByKey(changed);
        return before.Keys.Union(after.Keys).Count(
            key => !SameData(before.GetValueOrDefault(key), after.GetValueOrDefault(key)));
    }

    private static ParamRow? MergeRow(
        string file,
        RowKey key,
        ParamRow? original,
        IReadOnlyList<(string Mod, ParamRow? Row)> mods,
        ParamDef? definition,
        List<Conflict> conflicts)
    {
        var changes = mods.Where(mod => !SameData(original, mod.Row)).ToList();
        bool severalEdits = original is not null
            && changes.All(change => change.Row is not null)
            && changes.Any(change => !SameData(change.Row, changes[0].Row));
        if (!severalEdits)
        {
            ParamRow? row = ThreeWay.Resolve(
                original, mods, SameData, names => conflicts.Add(new Conflict(file, key.ToString(), names)));
            return original is not null && row is not null ? original with { Data = row.Data } : row;
        }

        if (definition is null)
            throw new GameFormatException(
                $"{file}: several mods change {key}, but the game's description of its fields is missing or does not match.");

        var changedData = changes.Select(change => (change.Mod, change.Row!.Data)).ToList();
        byte[] data = [.. original!.Data];
        foreach (ParamField field in definition.Fields)
        {
            byte[] source = ThreeWay.Resolve(
                original.Data,
                changedData,
                field.SameValue,
                names => conflicts.Add(new Conflict(file, $"{key}, field {field.Name}", names)));
            field.Copy(source, data);
        }
        return original with { Data = data };
    }

    private static bool Describes(ParamDef definition, Param param) =>
        definition.TypeName == param.TypeName
        && definition.Version == UInt16At(param.Header, 0x08)
        && param.Rows.All(row => row.Data.Length == definition.RowSize);

    /// <summary>The original order, with each added row after the row that precedes it in its mod.</summary>
    private static LinkedList<RowKey> MergedOrder(Param original, IReadOnlyList<(string Mod, Param Param)> mods)
    {
        var order = new LinkedList<RowKey>();
        var nodes = new Dictionary<RowKey, LinkedListNode<RowKey>>();
        foreach (RowKey key in Keys(original))
            nodes.Add(key, order.AddLast(key));
        var originalKeys = nodes.Keys.ToHashSet();

        foreach (var (_, param) in mods)
        {
            LinkedListNode<RowKey>? previous = null;
            foreach (RowKey key in Keys(param))
            {
                if (!nodes.TryGetValue(key, out LinkedListNode<RowKey>? node))
                {
                    // go past lower IDs that other mods added here, so that sorted rows stay sorted
                    LinkedListNode<RowKey>? next = previous is null ? order.First : previous.Next;
                    while (next is not null && !originalKeys.Contains(next.Value) && next.Value.Id < key.Id)
                        next = next.Next;
                    node = next is null ? order.AddLast(key) : order.AddBefore(next, key);
                    nodes.Add(key, node);
                }
                previous = node;
            }
        }
        return order;
    }

    private static void CheckSameStructure(string file, Param original, string mod, Param param)
    {
        // compare the header without the row count and the positions, which depend on the rows
        bool sameHeader = original.Header.AsSpan(0x04, 6).SequenceEqual(param.Header.AsSpan(0x04, 6))
            && original.Header.AsSpan(0x0C, 0x24).SequenceEqual(param.Header.AsSpan(0x0C, 0x24));
        bool sameRowSize = original.Rows.Count == 0 || param.Rows.Count == 0
            || original.Rows[0].Data.Length == param.Rows[0].Data.Length;
        if (!sameHeader || !sameRowSize)
            throw new GameFormatException($"{file}: the param of '{mod}' has a different structure from the original.");
    }

    // with a different number of rows with the same ID, there is no way to tell which is which
    private static void CheckRepeatedIds(string file, Param original, IReadOnlyList<(string Mod, Param Param)> mods)
    {
        var counts = new Dictionary<int, int>();
        foreach (var (mod, param) in mods.Prepend(("the original", original)))
            foreach (var rows in param.Rows.CountBy(row => row.Id))
                if (!counts.TryAdd(rows.Key, rows.Value) && counts[rows.Key] != rows.Value)
                    throw new GameFormatException(
                        $"{file}: the ID {rows.Key} appears {rows.Value} times in '{mod}', but {counts[rows.Key]} times elsewhere.");
    }

    private static bool SameData(ParamRow? a, ParamRow? b) =>
        a is null || b is null ? a is null && b is null : a.Data.AsSpan().SequenceEqual(b.Data);

    private static Dictionary<RowKey, ParamRow> RowsByKey(Param param) =>
        Keys(param).Zip(param.Rows).ToDictionary(pair => pair.First, pair => pair.Second);

    private static IEnumerable<RowKey> Keys(Param param)
    {
        var seen = new Dictionary<int, int>();
        foreach (ParamRow row in param.Rows)
        {
            int occurrence = seen.GetValueOrDefault(row.Id) + 1;
            seen[row.Id] = occurrence;
            yield return new RowKey(row.Id, occurrence);
        }
    }

    /// <summary>A row, told apart from others with the same ID by its occurrence, from 1.</summary>
    private readonly record struct RowKey(int Id, int Occurrence)
    {
        public override string ToString() =>
            Occurrence == 1 ? $"row {Id}" : $"row {Id} (occurrence {Occurrence})";
    }
}
