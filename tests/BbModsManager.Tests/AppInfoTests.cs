using BbModsManager.Core;

namespace BbModsManager.Tests;

public class AppInfoTests
{
    [Fact]
    public void VersionMatchesTheProjectVersion()
    {
        Assert.Equal("0.1.0", AppInfo.Version);
    }
}
