using BbModsManager.Core.Formats;

namespace BbModsManager.Core.Merging;

/// <summary>Writes a merged mod to a new folder.</summary>
public static class ModWriter
{
    /// <summary>The name of the folder of every merged mod.</summary>
    public const string ModName = "all_merged_mods";

    /// <summary>Stops if the output exists or is inside a folder that must not change.</summary>
    public static void CheckOutput(string output, IEnumerable<string> protectedFolders)
    {
        output = FullPath(output);
        if (Path.Exists(output))
            throw new IOException($"'{output}' already exists. Move or delete it, or choose another folder.");
        if (!Directory.Exists(Path.GetDirectoryName(output)))
            throw new DirectoryNotFoundException($"The folder that should contain '{output}' does not exist.");
        foreach (string folder in protectedFolders.Select(FullPath))
            if (output.StartsWith(
                Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"'{output}' is inside '{folder}', which must not change. Choose another folder.");
    }

    /// <summary>
    /// Writes the mod and reads every file back to check it. The output folder appears only
    /// when all of it is correct.
    /// </summary>
    public static void Write(MergeResult result, string output, IEnumerable<string> protectedFolders)
    {
        CheckOutput(output, protectedFolders);
        output = FullPath(output);
        string unfinished = output + ".unfinished";
        if (Path.Exists(unfinished))
            throw new IOException($"'{unfinished}' was left by an interrupted merge. Delete it and try again.");

        try
        {
            foreach (MergedFile file in result.Files)
                WriteFile(file, Path.Combine(unfinished, ModFolder.GameRoot, file.Path));
            Directory.Move(unfinished, output);
        }
        catch
        {
            if (Directory.Exists(unfinished))
                Directory.Delete(unfinished, recursive: true);
            throw;
        }
    }

    private static void WriteFile(MergedFile file, string path)
    {
        byte[]? archive = file.Archive?.Write();
        byte[] data = archive is null ? File.ReadAllBytes(file.Source!) : Dcx.Compress(archive);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);

        byte[] written = File.ReadAllBytes(path);
        bool correct = archive is null
            ? written.AsSpan().SequenceEqual(data)
            : Dcx.Decompress(written).AsSpan().SequenceEqual(archive);
        if (!correct)
            throw new IOException($"'{path}' was not written correctly.");
    }

    private static string FullPath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
