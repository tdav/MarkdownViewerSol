using Leaflet.Core;
using Xunit;

namespace Leaflet.Tests;

public sealed class TrashTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("leaflet-trash-").FullName;
    string Src => Path.Combine(_root, "notes");
    string Bin => Path.Combine(_root, "trash");

    public TrashTests() { Directory.CreateDirectory(Src); Directory.CreateDirectory(Bin); }
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void MovesFile()
    {
        string a = Path.Combine(Src, "a.md");
        File.WriteAllText(a, "new");
        string result = Vault.MoveToMacTrash(a, Bin);
        Assert.Equal(Path.Combine(Bin, "a.md"), result);
        Assert.False(File.Exists(a));
        Assert.Equal("new", File.ReadAllText(result));
    }

    [Fact]
    public void NameClash_AddsNumber()
    {
        File.WriteAllText(Path.Combine(Bin, "a.md"), "old");
        File.WriteAllText(Path.Combine(Bin, "a 2.md"), "older");
        string a = Path.Combine(Src, "a.md");
        File.WriteAllText(a, "new");
        string result = Vault.MoveToMacTrash(a, Bin);
        Assert.Equal(Path.Combine(Bin, "a 3.md"), result);
        Assert.Equal("old", File.ReadAllText(Path.Combine(Bin, "a.md")));
        Assert.Equal("older", File.ReadAllText(Path.Combine(Bin, "a 2.md")));
        Assert.Equal("new", File.ReadAllText(result));
    }
}
