using System.Reflection;
using System.Web;
using Core.Launcher.Hosting;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Logging;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

/// <summary>
/// Report a bug: the right repository, and links the forms understand. Forms/ holds copies of the three repositories' forms on
/// main; when a build is added to them, copy them again. Every name, address and path here is made up.
/// </summary>
public sealed class BugReportTests
{
    private const string Private = @"JaneGamer on DESKTOP-J4N3 at 203.0.113.7 (bobs-house.duckdns.org:5595), id 0123456789abcdef0123456789abcdef, jane@example.com: D:\My Games\Fortnite 14.60\FortniteGame\x.exe and C:\Users\Jane Doe\y.log";

    private static readonly ReportFacts Facts = new("v2.0.0", "14.60", 14786821, "build-1234", "1.2.3 (main-0123456789abcdef0123456789abcdef01234567)");

    private static LogRedactor Redactor() => SupportLogs.Redactor(new LauncherSettings
    {
        PlayerName = "JaneGamer",
        Password = "Hunter2Hunter2",
        Backend = { SavedRemotes = [new RemoteBackend { Name = "Bobby", Address = "bobs-house.duckdns.org:5595" }] },
        Servers = { RemoteName = "DESKTOP-J4N3" },
    }, []);

    private static Dictionary<string, string> Query(string url)
    {
        var query = HttpUtility.ParseQueryString(new Uri(url).Query);
        return query.AllKeys.ToDictionary(key => key!, key => query[key]!);
    }

    /// <summary>The boxes of a form by their ids, each with its choices (none for a text box).</summary>
    private static Dictionary<string, List<string>> Form(string repository, string template)
    {
        var name = $"{repository.Split('/')[1]}.{template}";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new InvalidOperationException($"No copy of {name}");
        var form = new Dictionary<string, List<string>>();
        var choices = new List<string>();
        foreach (var line in new StreamReader(stream).ReadToEnd().Split('\n').Select(line => line.TrimEnd()))
        {
            if (line.StartsWith("    id: ", StringComparison.Ordinal))
            {
                form[line[8..]] = choices = [];
            }
            else if (line.StartsWith("        - ", StringComparison.Ordinal))
            {
                choices.Add(line[10..].Trim('"'));
            }
        }

        return form;
    }

    [Theory]
    [InlineData(ReportAbout.Game, "PongooDev/CoreV2", "bug_report.yml")]
    [InlineData(ReportAbout.Backend, "PongooDev/Core-Backend", "bug_report.yml")]
    [InlineData(ReportAbout.Launcher, "PongooDev/Core-Launcher", "bug_report.yml")]
    [InlineData(ReportAbout.Idea, "PongooDev/CoreV2", "suggestion.yml")]
    public void EveryKindOpensItsFormWithOnlyBoxesItHas(ReportAbout about, string repository, string template)
    {
        var link = BugReport.Link(about, "The shotgun doesn't reload & stays \"empty\" at 100% #1?", Facts with { Mode = "Save the World" }, Redactor());
        Assert.StartsWith($"https://github.com/{repository}/issues/new?", link.Url);
        Assert.False(link.Cut);
        var query = Query(link.Url);
        Assert.Equal(template, query["template"]);
        Assert.Contains("The shotgun doesn't reload & stays \"empty\" at 100% #1?", query["title"]);
        Assert.StartsWith("The shotgun doesn't reload & stays \"empty\" at 100% #1?", query[about == ReportAbout.Idea ? "idea" : "what"]);
        var form = Form(repository, template);
        foreach (var (id, value) in query.Where(field => field.Key is not ("template" or "title")))
        {
            Assert.True(form.ContainsKey(id), $"{template} of {repository} has no {id}");
            if (id is "build" or "mode" && form[id].Count > 0)
            {
                Assert.Contains(value, form[id]);
            }
        }

        Assert.Equal("14.60", query["build"]);
        Assert.Equal(about is ReportAbout.Game or ReportAbout.Backend, query.ContainsKey("mode"));
        // Text in the Logs box would count as logs, and GitHub would take the report without any.
        Assert.DoesNotContain("logs", query.Keys);
        Assert.Equal(about == ReportAbout.Launcher ? "v2.0.0" : null, query.GetValueOrDefault("version"));
    }

    [Theory]
    [InlineData("PongooDev/CoreV2")]
    [InlineData("PongooDev/Core-Backend")]
    [InlineData("PongooDev/Core-Launcher")]
    public void ABugReportNeedsLogs(string repository)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"{repository.Split('/')[1]}.bug_report.yml")!;
        var form = new StreamReader(stream).ReadToEnd();
        Assert.Contains("required: true", form[form.IndexOf("    id: logs", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void EveryBuildAndModeIsInTheDropdownsWordForWord()
    {
        var builds = typeof(KnownBuilds).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral && field.FieldType == typeof(int))
            .Select(field => KnownBuilds.VersionOf((int)field.GetRawConstantValue()!)).OfType<string>().Distinct().ToList();
        Assert.True(builds.Count > 90);
        foreach (var repository in new[] { BugReport.GameRepository, BugReport.BackendRepository })
        {
            var form = Form(repository, "bug_report.yml");
            Assert.All(builds, build => Assert.Contains(build, form["build"]));
            Assert.Contains(BugReport.OtherBuild, form["build"]);
            Assert.Contains("Save the World", form["mode"]);
            Assert.Contains("Battle Royale", form["mode"]);
        }
    }

    [Fact]
    public void WhatIsntKnownIsLeftOut()
    {
        Assert.Equal(BugReport.OtherBuild, Query(BugReport.Link(ReportAbout.Game, "x", new("v2.0.0", null, 123), Redactor()).Url)["build"]);
        Assert.DoesNotContain("build", Query(BugReport.Link(ReportAbout.Game, "x", new("v2.0.0"), Redactor()).Url).Keys);
        Assert.DoesNotContain("build", Query(BugReport.Link(ReportAbout.Launcher, "x", new("v2.0.0", null, 123), Redactor()).Url).Keys);
        Assert.DoesNotContain("mode", Query(BugReport.Link(ReportAbout.Game, "x", Facts, Redactor()).Url).Keys);
    }

    [Theory]
    [InlineData("a word and ")]
    [InlineData("Не работает магазин ")]
    [InlineData("👩‍👩‍👧‍👦 ")]
    [InlineData("%&#+ ")]
    public void ALongTextIsCutWholeCharactersOnlyAndSaysSo(string part)
    {
        var words = string.Concat(Enumerable.Repeat(part, 600 / part.Length)).Trim();
        foreach (var about in Enum.GetValues<ReportAbout>())
        {
            var link = BugReport.Link(about, words, Facts, Redactor());
            Assert.InRange(link.Url.Length, 1, BugReport.MaxLink);
            // Not IsWellFormedUriString: .NET 10 says no to an escaped "·" and to the joiner inside an emoji.
            Assert.Matches("^https://[A-Za-z0-9._~/?&=%-]+$", link.Url);
            Assert.Equal(link.Url, new Uri(link.Url).AbsoluteUri);
            Assert.DoesNotContain("%EF%BF%BD", link.Url);
            var query = Query(link.Url);
            var said = query[about == ReportAbout.Idea ? "idea" : "what"];
            Assert.Equal(link.Cut, !said.StartsWith(words, StringComparison.Ordinal));
            Assert.InRange(query["title"].Length, 1, 82);
        }

        Assert.False(BugReport.Link(ReportAbout.Game, string.Concat(Enumerable.Repeat("a word and ", 50)), Facts, Redactor()).Cut);
    }

    [Fact]
    public void NothingPrivateIsInALinkOrInTheDetails()
    {
        foreach (var about in Enum.GetValues<ReportAbout>())
        {
            var texts = new[]
            {
                Uri.UnescapeDataString(BugReport.Link(about, Private, Facts, Redactor()).Url),
                Uri.UnescapeDataString(BugReport.Known(about, Private, Redactor())),
                BugReport.Details(about, Private, Facts, Redactor()),
            };
            foreach (var secret in new[] { "Jane", "J4N3", "203.0", "bobs-house", "0123456789abcdef0123456789abcdef,", "example.com", "My Games", @":\", "Users", "Doe", "x.exe", "y.log" })
            {
                Assert.All(texts, text => Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    [Fact]
    public void TheSearchKeepsTheWordsThatSaySomething()
    {
        Assert.Equal("is:issue is:open (swimming OR shotgun OR reload)", HttpUtility.ParseQueryString(new Uri(BugReport.Known(ReportAbout.Game, "The shotgun doesn't reload after swimming, please fix", Redactor())).Query)["q"]);
        Assert.Equal("https://github.com/PongooDev/Core-Backend/issues?q=is%3Aissue%20is%3Aopen", BugReport.Known(ReportAbout.Backend, "it is not ok", Redactor()));
    }

    [Theory]
    [InlineData(ReportAbout.Game, "Server_log_1.txt")]
    [InlineData(ReportAbout.Backend, "Backend.log")]
    [InlineData(ReportAbout.Launcher, "Launcher.log")]
    public void TheLogsOfThePartComeFirst(ReportAbout about, string first)
    {
        using var folder = new TempFolder();
        foreach (var name in new[] { "Launcher.log", "Backend.log", "Server_log_1.txt", "Client_log_2.txt" })
        {
            File.WriteAllText(folder.Combine(name), "x");
        }

        var picked = LogBundle.Pick(folder.Path, folder.Path, [], about);
        Assert.Equal(first, picked[0].Name);
        Assert.Equal(4, picked.Count);
    }

    private sealed class Outside
    {
        public List<string> Done { get; } = [];

        public bool NoZip { get; init; }

        public bool NoBrowser { get; init; }

        public ReportDoors Doors => new(
            (first, _) =>
            {
                Done.Add($"pack {first}");
                return Task.FromResult<LogBundleResult?>(NoZip ? null : new(@"C:\Downloads\Core-logs-1.zip", []));
            },
            url =>
            {
                if (NoBrowser)
                {
                    throw new System.ComponentModel.Win32Exception(1155);
                }

                Done.Add($"open {url.Split('?')[0]}");
            },
            path => Done.Add($"show {path}"),
            _ => Done.Add("copy"));
    }

    [Fact]
    public async Task TheDialogAsksForWhatIsMissingThenPacksOpensAndShows()
    {
        var outside = new Outside();
        var report = new ReportViewModel(Facts, Redactor(), outside.Doors);
        await report.SendCommand.ExecuteAsync(null);
        Assert.Equal("Pick what it is about.", report.Problem);
        report.Backend = true;
        Assert.Equal(("", ReportAbout.Backend), (report.Problem, report.About));
        await report.SendCommand.ExecuteAsync(null);
        Assert.Equal("Say it in a few words.", report.Problem);
        Assert.Empty(outside.Done);

        report.Words = "The shop is empty";
        await report.SendCommand.ExecuteAsync(null);
        Assert.Equal(["pack Backend", "open https://github.com/PongooDev/Core-Backend/issues/new", @"show C:\Downloads\Core-logs-1.zip"], outside.Done);
        Assert.Equal((true, true, false, false), (report.Sent, report.OnGitHub, report.Cut, report.Asking));
        Assert.Equal((true, "Core-logs-1.zip"), (report.HasLogs, report.ZipName));

        // Then without an account after all: the same zip.
        await report.UseDiscordCommand.ExecuteAsync(null);
        Assert.Equal((true, false, 3), (report.OnDiscord, report.OnGitHub, outside.Done.Count));
        report.CopyCommand.Execute(null);
        report.OpenDiscordCommand.Execute(null);
        Assert.Equal(["copy", "open https://discord.gg/coreuni"], outside.Done.Skip(3));
    }

    [Fact]
    public async Task WithoutAnAccountNothingOpensOnGitHub()
    {
        var outside = new Outside();
        var report = new ReportViewModel(Facts, Redactor(), outside.Doors, "The update failed", ReportAbout.Launcher);
        await report.UseDiscordCommand.ExecuteAsync(null);
        Assert.Equal((true, true), (report.Sent, report.OnDiscord));
        Assert.Equal(["pack Launcher", @"show C:\Downloads\Core-logs-1.zip"], outside.Done);
    }

    [Fact]
    public async Task AnIdeaNeedsNoLogs()
    {
        var outside = new Outside();
        var report = new ReportViewModel(Facts, Redactor(), outside.Doors, "More llamas") { Idea = true };
        await report.SendCommand.ExecuteAsync(null);
        Assert.Equal(["open https://github.com/PongooDev/CoreV2/issues/new"], outside.Done);
        Assert.Equal((false, false), (report.HasLogs, report.LogsMissing));
    }

    [Fact]
    public async Task AZipOrABrowserThatFailsIsSaid()
    {
        var noZip = new ReportViewModel(Facts, Redactor(), new Outside { NoZip = true }.Doors, "It crashed", ReportAbout.Game);
        await noZip.SendCommand.ExecuteAsync(null);
        Assert.Equal((true, true, false), (noZip.Sent, noZip.LogsMissing, noZip.HasLogs));

        var noBrowser = new ReportViewModel(Facts, Redactor(), new Outside { NoBrowser = true }.Doors, "It crashed", ReportAbout.Game);
        await noBrowser.SendCommand.ExecuteAsync(null);
        Assert.False(noBrowser.Sent);
        Assert.Contains("browser", noBrowser.Problem);
        Assert.False(noBrowser.Busy);
    }

    [Fact]
    public async Task ATextTooLongForTheLinkIsCopied()
    {
        var outside = new Outside();
        var report = new ReportViewModel(Facts, Redactor(), outside.Doors, new string('ж', 900), ReportAbout.Game);
        Assert.Equal(ReportViewModel.MaxWords, report.Words.Length);
        await report.SendCommand.ExecuteAsync(null);
        Assert.True(report.Cut);
        Assert.Contains("copy", outside.Done);
    }
}
