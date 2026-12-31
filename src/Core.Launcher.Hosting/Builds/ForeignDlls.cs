using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Builds;

/// <summary>
/// DLLs beside the game's exe that something else left there under the name of one Windows or the game has: the game loads
/// the one in its own folder first. CoreV2 #1275: another project's XAPOFX1_5.dll kept 15.30 from starting.
/// </summary>
public static class ForeignDlls
{
    /// <summary>
    /// The copies of Microsoft's that builds ship (signed by Epic on 15.21 and 15.50), then the names of Windows' own that
    /// a DLL takes to be loaded in its place. Any other DLL there isn't loaded by its name alone, so it isn't judged.
    /// </summary>
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "XAPOFX1_5.dll", "X3DAudio1_7.dll", "XAudio2_7.dll", "xinput1_3.dll", "dbghelp.dll",
        "bcrypt.dll", "cryptbase.dll", "cryptsp.dll", "d3d10.dll", "d3d11.dll", "d3d12.dll", "d3d9.dll", "dbgcore.dll",
        "dinput8.dll", "dsound.dll", "dwmapi.dll", "dxgi.dll", "hid.dll", "iphlpapi.dll", "msimg32.dll", "opengl32.dll",
        "profapi.dll", "propsys.dll", "secur32.dll", "userenv.dll", "uxtheme.dll", "version.dll", "winhttp.dll",
        "wininet.dll", "winmm.dll", "wtsapi32.dll", "xinput1_4.dll", "xinput9_1_0.dll",
    };

    /// <summary>The names of those that neither Epic nor Microsoft signed. Throws what reading the folder throws.</summary>
    public static List<string> Find(BuildSettings build)
    {
        var folder = Path.GetDirectoryName(build.ExecutablePath);
        return !Directory.Exists(folder) ? []
            : [.. Directory.EnumerateFiles(folder, "*.dll").Where(path => Names.Contains(Path.GetFileName(path)) && IsForeign(path))
                .Select(path => Path.GetFileName(path)!).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>What is said about them, or null when there are none or the folder can't be read.</summary>
    public static string? Problem(BuildSettings build)
    {
        try
        {
            var names = Find(build);
            return names.Count == 0 ? null
                : $"{string.Join(", ", names)} in {Path.GetDirectoryName(build.ExecutablePath)} {(names.Count == 1 ? "isn't" : "aren't")} the game's own. Another project may have left {(names.Count == 1 ? "it" : "them")} there, and that can stop the game or a server from starting. Move {(names.Count == 1 ? "it" : "them")} out of the folder, or copy the build again.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsForeign(string path)
    {
        // Reading an online-only file would make OneDrive download it.
        if (BuildCheck.IsOnlineOnly(path))
        {
            return false;
        }

        // One that can't be opened throws here: below it would look like one without a signature.
        using (File.OpenRead(path))
        {
        }

        try
        {
#pragma warning disable SYSLIB0057 // X509CertificateLoader reads certificates only, not the signer of a file.
            using var signer = X509Certificate.CreateFromSignedFile(path);
#pragma warning restore SYSLIB0057
            return !signer.Subject.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)
                && !signer.Subject.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        }
        catch (CryptographicException)
        {
            // Without a signature in it. Windows keeps some of its own files' signatures elsewhere: a copy of one is fine.
            var windows = Path.Combine(Environment.SystemDirectory, Path.GetFileName(path));
            return !File.Exists(windows) || new FileInfo(windows).Length != new FileInfo(path).Length
                || !File.ReadAllBytes(windows).AsSpan().SequenceEqual(File.ReadAllBytes(path));
        }
    }
}
