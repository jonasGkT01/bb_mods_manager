namespace BbModsManager.Core;

public static class AppInfo
{
    public const string Name = "bb_mods_manager";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetName().Version!.ToString(3);
}
