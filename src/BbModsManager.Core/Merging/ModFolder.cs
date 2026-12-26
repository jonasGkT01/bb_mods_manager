using BbModsManager.Core.Formats;

namespace BbModsManager.Core.Merging;

/// <summary>
/// The files of a mod: game files by their path inside dvdroot_ps4, and the names of the
/// files left out because they are not part of the game, such as readmes.
/// </summary>
public sealed record ModFolder(
    string Name, IReadOnlyDictionary<string, string> GameFiles, IReadOnlyList<string> LeftOut)
{
    public const string GameRoot = "dvdroot_ps4";

    public static ModFolder Open(string path, string gameFolder)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(path))
            throw new DirectoryNotFoundException($"The mod folder '{path}' does not exist.");

        // some mods have the game folders directly at the top
        string withRoot = Path.Combine(path, GameRoot);
        bool hasRoot = Directory.Exists(withRoot);
        string root = hasRoot ? withRoot : path;

        var gameFiles = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var leftOut = new List<string>();
        foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file);
            if (IsGameFile(relative))
                gameFiles.Add(relative, file);
            else
                leftOut.Add(Path.GetRelativePath(path, file));
        }

        if (gameFiles.Count == 0)
            throw new GameFormatException(
                $"'{path}' has no game files. It must contain {GameRoot}, or game folders such as param.");
        return new ModFolder(Path.GetFileName(path), gameFiles, leftOut);

        bool IsGameFile(string relative)
        {
            string top = relative.Split(Path.DirectorySeparatorChar)[0];
            if (top == "..")
                return false;
            return top == relative
                ? File.Exists(Path.Combine(gameFolder, top))
                : hasRoot || Directory.Exists(Path.Combine(gameFolder, top));
        }
    }
}
