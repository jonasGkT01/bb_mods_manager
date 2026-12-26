namespace BbModsManager.Tests;

/// <summary>The local copies of real game files, which are never committed.</summary>
public static class TestData
{
    public static string Folder { get; } = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "testdata"));

    /// <summary>The param and text archives below a folder of the test data.</summary>
    public static string[] Archives(string subfolder)
    {
        string folder = Path.Combine(Folder, subfolder);
        string[] files = new[] { "*parambnd.dcx", "*.paramdefbnd.dcx", "*.msgbnd.dcx" }
            .SelectMany(pattern => Directory.GetFiles(folder, pattern, SearchOption.AllDirectories))
            .ToArray();
        Assert.NotEmpty(files);
        return files;
    }
}

/// <summary>A test that needs the real game files, skipped where they are missing.</summary>
public sealed class RealFilesFactAttribute : FactAttribute
{
    public RealFilesFactAttribute()
    {
        if (!Directory.Exists(TestData.Folder))
            Skip = "The testdata folder is missing.";
    }
}
