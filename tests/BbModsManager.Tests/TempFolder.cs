namespace BbModsManager.Tests;

/// <summary>A folder for made-up files, deleted at the end of the test.</summary>
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("bb_mods_manager_").FullName;

    /// <summary>Writes a file and its folders. Returns the full path.</summary>
    public string Write(string relative, byte[] data)
    {
        string path = System.IO.Path.Combine(Path, relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, data);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
