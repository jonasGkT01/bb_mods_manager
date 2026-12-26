using System.Text.Json;

namespace BbModsManager.Core;

/// <summary>The install paths of the user, kept in one file.</summary>
public sealed record Config(string Game, string? Engine)
{
    public const string FileName = "config.json";

    public static Config Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(
                $"'{path}' is missing. Copy config.example.json to {FileName} and write your paths in it.");

        Config? config;
        try
        {
            config = JsonSerializer.Deserialize<Config>(File.ReadAllText(path), JsonSerializerOptions.Web);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"'{path}' is not valid: {e.Message}", e);
        }

        if (string.IsNullOrWhiteSpace(config?.Game))
            throw new InvalidDataException($"'{path}' does not give the path of the original game (\"game\").");
        if (!Directory.Exists(Path.Combine(config.Game, "param")))
            throw new DirectoryNotFoundException(
                $"'{config.Game}' is not the dvdroot_ps4 folder of the original game. Check \"game\" in '{path}'.");
        return config;
    }

    /// <summary>The folder of Lantern Engine, which only some commands need.</summary>
    public string RequireEngine() =>
        Engine is not null && File.Exists(Path.Combine(Engine, "mods.json"))
            ? Engine
            : throw new DirectoryNotFoundException(
                $"\"engine\" in {FileName} must be the folder of Lantern Engine that contains mods.json.");
}
