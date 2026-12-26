using BbModsManager.Core.Formats;

namespace BbModsManager.Tests;

/// <summary>The local copies of real game files, which are never committed.</summary>
public static class TestData
{
    public static string Folder { get; } = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "testdata"));

    /// <summary>The param and text archives below a folder of the test data.</summary>
    public static string[] Archives(string subfolder) =>
        Find(subfolder, "*parambnd.dcx", "*.paramdefbnd.dcx", "*.msgbnd.dcx");

    /// <summary>The archives with the main params below a folder of the test data.</summary>
    public static string[] GameParams(string subfolder) => Find(subfolder, "gameparam.parambnd.dcx");

    /// <summary>The archives with the game texts below a folder of the test data.</summary>
    public static string[] TextArchives(string subfolder) => Find(subfolder, "*.msgbnd.dcx");

    /// <summary>The main params below a folder of the test data, by short name.</summary>
    public static Dictionary<string, Param> Params(string subfolder) =>
        Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(Assert.Single(GameParams(subfolder))))).Files
            .ToDictionary(file => Path.GetFileNameWithoutExtension(file.Name), file => Param.Read(file.Data));

    /// <summary>The descriptions of the param fields, by param type.</summary>
    public static Dictionary<string, ParamDef> Definitions() =>
        Bnd4.Read(Dcx.Decompress(File.ReadAllBytes(Assert.Single(Find("original", "*.paramdefbnd.dcx"))))).Files
            .Select(file => ParamDef.Read(file.Data)).ToDictionary(def => def.TypeName);

    private static string[] Find(string subfolder, params string[] patterns)
    {
        string folder = Path.Combine(Folder, subfolder);
        string[] files = patterns
            .SelectMany(pattern => Directory.GetFiles(folder, pattern, SearchOption.AllDirectories))
            .ToArray();
        Assert.NotEmpty(files);
        return files;
    }
}

/// <summary>Like <see cref="RealFilesFactAttribute"/>, for a test that runs with several inputs.</summary>
public sealed class RealFilesTheoryAttribute : TheoryAttribute
{
    public RealFilesTheoryAttribute() => Skip = new RealFilesFactAttribute().Skip;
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
