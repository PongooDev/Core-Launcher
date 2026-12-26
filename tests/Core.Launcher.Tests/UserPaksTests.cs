using System.Security.Cryptography;
using System.Text;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Paks;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>The player's own paks, on made-up builds of a few small files.</summary>
public sealed class UserPaksTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly List<string> _log = [];
    private readonly UserPaks _paks;

    public UserPaksTests() => _paks = NewLauncher();

    public void Dispose() => _temp.Dispose();

    private UserPaks NewLauncher() => new(_temp.Combine("data", "UserPaks"), _log.Add);

    private BuildSettings Build(int changelist = 4980805, bool signed = false, int version = 7, string folder = "build")
    {
        var paks = Directory.CreateDirectory(ServerAssets.PaksFolder(_temp.Combine(folder))).FullName;
        File.WriteAllBytes(Path.Combine(paks, "pakchunk0-WindowsClient.pak"), Pak("game", version));
        if (signed)
        {
            File.WriteAllText(Path.Combine(paks, "pakchunk0-WindowsClient.sig"), "sig");
        }

        return new BuildSettings { Name = "Made up", Path = _temp.Combine(folder), Changelist = changelist, ClientDlls = [DllRole.Redirect] };
    }

    private static string Folder(BuildSettings build) => Path.Combine(ServerAssets.PaksFolder(build.Path), UserPaks.FolderName);

    /// <summary>Every file of the build with its bytes' hash, to show nothing of it changed.</summary>
    private static string[] Everything(BuildSettings build) =>
        [.. Directory.GetFileSystemEntries(build.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(path => path + (File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : ""))];

    /// <summary>A pak of one file, its footer written the way <paramref name="version"/> has it.</summary>
    private static byte[] Pak(string text, int version = 3, bool encryptedIndex = false, bool encryptedFile = false, string method = "", bool fourMethods = false, bool oddName = false)
    {
        var pak = ConfigPak.Build([("FortniteGame/Content/Skin.uasset", Encoding.UTF8.GetBytes(text))]);
        var footer = pak[^44..];
        var body = pak[..^44];
        var indexOffset = (int)BitConverter.ToInt64(footer, 8);
        var index = body[indexOffset..];
        if (fourMethods)
        {
            // 4.22 writes an entry's compression method as one byte.
            index = [.. index[..^29], .. index[^26..]];
        }

        if (encryptedFile)
        {
            index[^5] = 1;
        }

        if (oddName)
        {
            // The first file's name says it is 4 GB long. It follows the mount point and the number of files.
            BitConverter.TryWriteBytes(index.AsSpan(4 + BitConverter.ToInt32(index) + 4), int.MinValue);
        }

        body = [.. body[..indexOffset], .. index];
        BitConverter.TryWriteBytes(footer.AsSpan(4), version);
        BitConverter.TryWriteBytes(footer.AsSpan(16), (long)index.Length);
        SHA1.HashData(index).CopyTo(footer, 24);
        var names = version < 8 ? [] : new byte[32 * (fourMethods ? 4 : 5)];
        if (names.Length > 0)
        {
            Encoding.ASCII.GetBytes(method).CopyTo(names, 0);
        }

        byte[] flag = version >= 4 ? [(byte)(encryptedIndex ? 1 : 0)] : [];
        byte[] frozen = version == 9 ? [0] : [];
        return [.. body, .. new byte[version >= 7 ? 16 : 0], .. flag, .. footer, .. frozen, .. names];
    }

    private string Source(string name, byte[] bytes)
    {
        var path = Path.Combine(Directory.CreateDirectory(_temp.Combine("downloads")).FullName, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string? Problem(byte[] bytes, int buildVersion = 7, string name = "skin.pak", string method = "", bool buildFourMethods = false)
    {
        using var own = new MemoryStream(Pak("game", buildVersion, method: method, fourMethods: buildFourMethods));
        return PakFile.Problem(Source(name, bytes), PakFile.Read(own));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(11)]
    public void Every_pak_versions_footer_is_read(int version)
    {
        using var file = new MemoryStream(Pak("skin", version));
        var pak = PakFile.Read(file);

        Assert.NotNull(pak);
        Assert.Equal(version, pak.Version);
        Assert.False(pak.EncryptedIndex);
    }

    [Fact]
    public void A_good_pak_of_the_builds_version_or_older_is_taken()
    {
        Assert.Null(Problem(Pak("skin", 3)));
        Assert.Null(Problem(Pak("skin", 7)));
        Assert.Null(Problem(Pak("skin", 8, method: "Zlib"), 9));
        Assert.Null(Problem(Pak("skin", 8, method: "Oodle"), 9, method: "Oodle"));
        Assert.Null(Problem(Pak("skin", 8, fourMethods: true), 8, buildFourMethods: true));
    }

    [Fact]
    public void A_list_of_files_that_cant_be_followed_doesnt_throw() => Assert.Null(Problem(Pak("skin", 7, oddName: true)));

    [Fact]
    public void What_is_wrong_with_a_pak_is_said_plainly()
    {
        var good = Pak("skin", 7);
        Assert.Contains("isn't a .pak file", Problem(good, name: "skin.zip"));
        Assert.Contains("isn't a pak file Fortnite can read, or it is cut off", Problem(Encoding.UTF8.GetBytes(new string('x', 5000))));
        Assert.Contains("cut off", Problem([]));
        Assert.Contains("cut off", Problem(good[..^10]));
        Assert.Contains("damaged", Problem(good[60..])); // its start is missing
        Assert.Contains("damaged", Problem([.. good[..^80], (byte)~good[^80], .. good[^79..]]));
        Assert.Contains("is encrypted", Problem(Pak("skin", 7, encryptedIndex: true)));
        Assert.Contains("encrypted files in it", Problem(Pak("skin", 7, encryptedFile: true)));
        Assert.Contains("another game version (pak version 11; this one reads up to 7)", Problem(Pak("skin", 11)));
        Assert.Contains("compressed with Oodle", Problem(Pak("skin", 8, method: "Oodle"), 8, method: "Zlib"));
        Assert.Contains("another game version", Problem(Pak("skin", 8, fourMethods: true), 8));
        Assert.Contains("another game version", Problem(Pak("skin", 8), 8, buildFourMethods: true));
    }

    [Fact]
    public void Adding_copies_the_file_and_leaves_the_players_own_alone()
    {
        var build = Build();
        var source = Source("Skin.pak", Pak("one", 7));
        var before = File.ReadAllBytes(source);

        Assert.Null(_paks.Add(build, source));
        Assert.Null(_paks.Add(build, source));

        Assert.Equal(["Skin.pak", "Skin (2).pak"], _paks.List(build).Select(pak => pak.File));
        Assert.All(_paks.List(build), pak => Assert.True(pak.Enabled));
        Assert.Null(_paks.Remove(build, "Skin.pak"));
        Assert.Equal(["Skin (2).pak"], NewLauncher().List(build).Select(pak => pak.File));
        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.Empty(Directory.GetFiles(_paks.FolderOf(build), "*.tmp"));
    }

    [Fact]
    public void A_copy_the_launcher_was_closed_in_the_middle_of_goes()
    {
        var build = Build();
        var root = _temp.Combine("unfinished");
        var paks = new UserPaks(root, _ => { });
        Assert.Null(paks.Add(build, Source("skin.pak", Pak("skin"))));
        var copy = Path.Combine(paks.FolderOf(build), $"{Guid.NewGuid():N}.tmp");
        File.WriteAllText(copy, "half a pak");
        File.SetAttributes(copy, FileAttributes.ReadOnly);

        new UserPaks(root, _ => { }).TakeAwayLeftovers();

        Assert.False(File.Exists(copy));
        Assert.Single(paks.List(build));
    }

    [Fact]
    public void A_bad_file_is_not_added()
    {
        var build = Build();
        Assert.Contains("cut off", _paks.Add(build, Source("Skin.pak", Pak("one", 7)[..^1])));
        Assert.Contains("Couldn't add Gone.pak", _paks.Add(build, _temp.Combine("Gone.pak")));
        Assert.Empty(_paks.List(build));
    }

    [Fact]
    public void Each_version_has_its_own_list()
    {
        var build = Build();
        var other = Build(changelist: 13649278, folder: "other");
        var unknown = Build(changelist: 0, folder: "unknown");
        _paks.Add(build, Source("Skin.pak", Pak("one", 7)));

        Assert.Single(_paks.List(build));
        Assert.Empty(_paks.List(other));
        Assert.Empty(_paks.List(unknown));
        Assert.Equal(3, new[] { build, other, unknown }.Select(_paks.FolderOf).Distinct().Count());
    }

    [Fact]
    public void A_pak_put_in_the_folder_by_hand_or_a_lost_list_is_off()
    {
        var build = Build();
        _paks.Add(build, Source("Skin.pak", Pak("one", 7)));
        File.WriteAllBytes(Path.Combine(_paks.FolderOf(build), "Hand.pak"), Pak("two", 7));
        Assert.Equal([("Skin.pak", true), ("Hand.pak", false)], _paks.List(build).Select(pak => (pak.File, pak.Enabled)));

        File.WriteAllText(Path.Combine(_paks.FolderOf(build), "paks.json"), "{ not json");
        Assert.All(_paks.List(build), pak => Assert.False(pak.Enabled));
    }

    [Fact]
    public void Without_a_pak_turned_on_a_launch_touches_nothing()
    {
        var build = Build();
        var before = Everything(build);
        Assert.Null(_paks.Place(build, _log.Add));
        Assert.False(Directory.Exists(_temp.Combine("data")));

        _paks.Add(build, Source("Skin.pak", Pak("one", 7)));
        _paks.SetEnabled(build, "Skin.pak", false);
        _log.Clear();
        Assert.Null(_paks.Place(build, _log.Add));
        Assert.Empty(_log);
        Assert.Equal(before, Everything(build));
    }

    [Fact]
    public void Paks_are_in_the_build_only_while_a_client_runs()
    {
        var build = Build();
        var before = Everything(build);
        _paks.Add(build, Source("Skin.pak", Pak("one", 7)));
        _paks.Add(build, Source("Off.pak", Pak("off", 7)));
        _paks.Add(build, Source("Emote.pak", Pak("two", 7)));
        _paks.SetEnabled(build, "Off.pak", false);

        var first = _paks.Place(build, _log.Add);
        var placed = Directory.GetFiles(Folder(build)).OrderBy(file => file.Split('_')[^2]).ToList();
        Assert.Equal(2, placed.Count);
        Assert.Matches(@"\\pakchunkCoreUserPak-[0-9a-f]{8}_1_P\.pak$", placed[0]);
        Assert.Equal(Pak("one", 7), File.ReadAllBytes(placed[0]));
        Assert.Matches(@"_2_P\.pak$", placed[1]);
        Assert.Equal(Pak("two", 7), File.ReadAllBytes(placed[1]));

        // A second client shares them, and they stay until both have ended.
        var second = _paks.Place(build, _log.Add);
        first!.Dispose();
        first.Dispose();
        _paks.TakeAwayLeftovers();
        Assert.Equal(2, Directory.GetFiles(Folder(build)).Length);
        second!.Dispose();

        Assert.Equal(before, Everything(build));
        Assert.Equal(3, _paks.List(build).Count);
    }

    [Fact]
    public void A_signing_build_gets_a_sig_beside_each_pak()
    {
        var build = Build(signed: true);
        var pak = Pak(string.Concat(Enumerable.Repeat("0123456789abcdef", 10000)), 7); // more than two 64 KiB chunks
        _paks.Add(build, Source("Skin.pak", pak));

        using var use = _paks.Place(build, _log.Add);
        Assert.Equal(ConfigPak.Signature(pak), File.ReadAllBytes(Assert.Single(Directory.GetFiles(Folder(build), "*.sig"))));
    }

    [Fact]
    public void After_a_crash_the_next_start_takes_exactly_its_own_files_away()
    {
        var build = Build(signed: true);
        _paks.Add(build, Source("Skin.pak", Pak("one", 7)));
        Assert.NotNull(_paks.Place(build, _log.Add)); // never disposed: the launcher crashed
        var foreign = Path.Combine(Folder(build), "someone-elses.pak");
        File.WriteAllText(foreign, "not the launcher's");

        NewLauncher().TakeAwayLeftovers();
        Assert.Equal([foreign], Directory.GetFileSystemEntries(Folder(build)));

        File.Delete(foreign);
        Assert.NotNull(NewLauncher().Place(build, _log.Add));
        NewLauncher().TakeAwayLeftovers();
        Assert.False(Directory.Exists(Folder(build)));
        Assert.Single(_paks.List(build));
    }

    [Fact]
    public void A_file_still_open_is_taken_away_later()
    {
        var build = Build();
        _paks.Add(build, Source("Skin.pak", Pak("one", 7)));
        var use = _paks.Place(build, _log.Add);
        // As the engine opens it: reading is shared, deleting isn't.
        using (File.Open(Directory.GetFiles(Folder(build)).Single(), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            use!.Dispose();
            Assert.Single(Directory.GetFiles(Folder(build)));
            Assert.Contains(_log, line => line.Contains("couldn't be emptied yet"));
        }

        _paks.TakeAwayLeftovers();
        Assert.False(Directory.Exists(Folder(build)));
    }

    [Fact]
    public void A_pak_that_went_bad_is_left_out_and_the_others_still_load()
    {
        var build = Build();
        _paks.Add(build, Source("Bad.pak", Pak("one", 7)));
        _paks.Add(build, Source("Good.pak", Pak("two", 7)));
        File.WriteAllText(Path.Combine(_paks.FolderOf(build), "Bad.pak"), "gone wrong");

        using var use = _paks.Place(build, _log.Add);
        Assert.Contains(_log, line => line.Contains("left out Bad.pak"));
        Assert.Equal(Pak("two", 7), File.ReadAllBytes(Assert.Single(Directory.GetFiles(Folder(build)))));
    }

    [Fact]
    public void The_text_says_servers_dont_need_them_and_where_one_gets_them_anyway()
    {
        Assert.EndsWith("Game servers don't need them.", new UserPaksViewModel(_paks, Build(KnownBuilds.Fortnite840)).Intro);
        Assert.Contains("one that starts while your game is open loads them too", new UserPaksViewModel(_paks, Build(KnownBuilds.Fortnite830)).Intro);
    }

    [Fact]
    public async Task The_list_adds_turns_off_and_removes()
    {
        var build = Build();
        var model = new UserPaksViewModel(_paks, build) { PickFiles = () => [Source("Skin.pak", Pak("one", 7)), Source("Bad.pak", [1, 2, 3])] };
        await model.AddCommand.ExecuteAsync(null);

        var row = Assert.Single(model.Paks);
        Assert.True(row.Enabled);
        Assert.Contains("Bad.pak", model.Message);
        row.Enabled = false;
        Assert.False(_paks.List(build).Single().Enabled);
        Assert.False(model.HasMessage);
        row.RemoveCommand.Execute(null);
        Assert.Empty(model.Paks);
        Assert.Empty(_paks.List(build));
    }
}
