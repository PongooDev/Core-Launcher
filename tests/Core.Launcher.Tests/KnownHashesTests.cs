using System.Security.Cryptography;
using Core.Launcher.Hosting.Components;

namespace Core.Launcher.Tests;

public sealed class KnownHashesTests
{
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [Fact]
    public async Task AFileIsReadOnceUntilItChangesOrIsDoubted()
    {
        using var folder = new TempFolder();
        var file = folder.Combine("a.pak");
        var list = folder.Combine("Cache", "hashes.json");
        byte[] first = [1, 2, 3], second = [4, 5, 6];
        File.WriteAllBytes(file, first);
        var written = File.GetLastWriteTimeUtc(file);
        Task<string> Ask() => new KnownHashes(list).Sha256Async(file, TestContext.Current.CancellationToken);

        Assert.Equal(Hash(first), await Ask());

        // The same size and times: the remembered one. This is how the test sees that the file isn't read.
        File.WriteAllBytes(file, second);
        File.SetLastWriteTimeUtc(file, written);
        Assert.Equal(Hash(first), await Ask());

        new KnownHashes(list).Forget(folder.Path);
        Assert.Equal(Hash(second), await Ask());

        File.WriteAllBytes(file, first);
        File.SetLastWriteTimeUtc(file, written.AddSeconds(1));
        Assert.Equal(Hash(first), await Ask());

        File.WriteAllBytes(file, [1, 2, 3, 4]);
        File.SetLastWriteTimeUtc(file, written.AddSeconds(1));
        Assert.Equal(Hash([1, 2, 3, 4]), await Ask());
    }

    [Fact]
    public async Task AFileJustWrittenThatCannotBeFlushedIsNotRemembered()
    {
        using var folder = new TempFolder();
        var file = folder.Combine("a.pak");
        var list = folder.Combine("hashes.json");
        File.WriteAllBytes(file, [1, 2, 3]);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await new KnownHashes(list).Sha256Async(file, TestContext.Current.CancellationToken);
        }

        Assert.False(File.Exists(list));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    [InlineData("[null, {\"Path\":\"x\"}]")]
    public async Task ADamagedListOnlyCostsTheTime(string content)
    {
        using var folder = new TempFolder();
        var file = folder.Combine("a.pak");
        var list = folder.Combine("hashes.json");
        File.WriteAllBytes(file, [1, 2, 3]);
        File.WriteAllText(list, content);

        Assert.Equal(Hash([1, 2, 3]), await new KnownHashes(list).Sha256Async(file, TestContext.Current.CancellationToken));
    }
}
