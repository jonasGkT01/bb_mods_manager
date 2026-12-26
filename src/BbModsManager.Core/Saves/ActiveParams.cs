using System.Text.Json;
using System.Text.Json.Serialization;
using BbModsManager.Core.Merging;

namespace BbModsManager.Core.Saves;

/// <summary>The items that exist in the game with the mods that are enabled now.</summary>
public sealed record ActiveParams(string Source, IReadOnlySet<int> ItemIds)
{
    public const string OriginalGame = "original game";

    private sealed record ModList(string[]? Order, string[]? Disabled);

    private sealed record EngineSettings([property: JsonPropertyName("mods_enabled")] bool? ModsEnabled);

    /// <param name="settingsPath">The settings file of Lantern Engine, which has the switch of the mods loader.</param>
    public static ActiveParams Load(string engineFolder, string settingsPath, string gameFolder)
    {
        bool modsEnabled = ReadJson<EngineSettings>(settingsPath)?.ModsEnabled
            ?? throw new InvalidDataException($"'{settingsPath}' does not have the expected setting \"mods_enabled\".");
        if (!modsEnabled)
            return ReadOriginal(gameFolder);

        string listPath = Path.Combine(engineFolder, "mods.json");
        ModList? list = ReadJson<ModList>(listPath);
        if (list?.Order is null || list.Disabled is null)
            throw new InvalidDataException($"'{listPath}' does not have the expected lists \"order\" and \"disabled\".");

        string modsFolder = Path.Combine(engineFolder, "mods");
        foreach (string folder in Directory.GetDirectories(modsFolder))
        {
            string name = Path.GetFileName(folder);
            if (GameParamOf(folder) is not null
                && !list.Order.Concat(list.Disabled).Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException(
                    $"The mod '{name}' is not in '{listPath}', so it is not clear if it is enabled. "
                    + "Open Lantern Engine, enable or disable it, and try again.");
        }

        // the lowest enabled mod wins
        foreach (string name in list.Order.Reverse().Except(list.Disabled, StringComparer.OrdinalIgnoreCase))
            if (GameParamOf(Path.Combine(modsFolder, name)) is string path)
                return Read(name, path);
        return ReadOriginal(gameFolder);
    }

    private static T? ReadJson<T>(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonSerializerOptions.Web);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"'{path}' is not valid: {e.Message}", e);
        }
    }

    private static ActiveParams ReadOriginal(string gameFolder) =>
        Read(OriginalGame, Path.Combine(gameFolder, ModMerger.GameParamPath));

    private static ActiveParams Read(string source, string path) =>
        new(source, ModMerger.ItemIds(ModMerger.ReadArchive(path)).ToHashSet());

    // some mods have the game folders directly at the top
    private static string? GameParamOf(string modFolder) =>
        new[] { Path.Combine(modFolder, ModFolder.GameRoot), modFolder }
            .Select(root => Path.Combine(root, ModMerger.GameParamPath)).FirstOrDefault(File.Exists);
}
