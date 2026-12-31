using Core.Launcher.Hosting.Components;

namespace Core.Launcher.Tests;

public sealed class MarkerFileTests
{
    private sealed record Marker(string Id);

    [Fact]
    public void ItIsReadAgainOnlyWhenItChanged()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("installed.json");
        var file = new MarkerFile<Marker>(path);
        Assert.Null(file.Read());

        File.WriteAllText(path, """{"Id":"one"}""");
        var first = file.Read();
        Assert.Equal("one", first!.Id);
        Assert.Same(first, file.Read());

        File.WriteAllText(path, """{"Id":"two"}""");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(2));
        Assert.Equal("two", file.Read()!.Id);

        File.Delete(path);
        Assert.Null(file.Read());
    }
}
