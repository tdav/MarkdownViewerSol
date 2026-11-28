using Leaflet.Core;
using Xunit;

namespace Leaflet.Tests;

public class FileAssocTests
{
    // macOS: если LaunchServices отказал, «Сделать по умолчанию» не должна ронять приложение.
    [Fact]
    public void Mac_SetDefaultFailure_DoesNotThrow()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var saved = FileAssoc.MacSetter;
        FileAssoc.MacSetter = () => false;
        try { Assert.False(FileAssoc.OpenDefaultSettings()); }
        finally { FileAssoc.MacSetter = saved; }
    }
}
