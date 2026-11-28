using Leaflet.Core;
using Xunit;

namespace Leaflet.Tests;

public class SettingsTests
{
    [Fact]
    public void MacDataDir_IsApplicationSupport() =>
        Assert.Equal(Path.Combine("/Users/u", "Library", "Application Support", "Leaflet"), Settings.PlatformDataDir(true, "/Users/u", "/Users/u/.config"));

    [Fact]
    public void WindowsDataDir_IsAppData() =>
        Assert.Equal(Path.Combine(@"C:\AppData", "Leaflet"), Settings.PlatformDataDir(false, @"C:\Users\u", @"C:\AppData"));
}
