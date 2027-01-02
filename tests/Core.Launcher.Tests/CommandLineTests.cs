using System.Runtime.InteropServices;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Builds;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Processes;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Tests;

public sealed partial class CommandLineTests
{
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint hMem);

    private static string[] Split(string commandLine)
    {
        var argv = CommandLineToArgvW(commandLine, out var count);
        try
        {
            return [.. Enumerable.Range(0, count).Select(index => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, index * nint.Size))!)];
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("quote\"inside")]
    [InlineData(@"trail\")]
    [InlineData(@"trail space\")]
    [InlineData(@"back\\""q")]
    [InlineData(@"C:\Program Files\x.exe")]
    [InlineData(@"F:\Builds\++Fortnite+Cert-CL-3532353\Fortnite\FortniteGame\Binaries\Win64\FortniteClient-Win64-Shipping.exe")]
    public void QuoteRoundTripsThroughCommandLineToArgvW(string argument)
    {
        Assert.Equal(["first.exe", argument], Split("first.exe " + CommandLine.Quote(argument)));
    }

    [Fact]
    public void QuoteLeavesSimpleArgumentsAlone()
    {
        Assert.Equal(@"F:\Builds\++Fortnite+Cert-CL-3532353\x.exe", CommandLine.Quote(@"F:\Builds\++Fortnite+Cert-CL-3532353\x.exe"));
        Assert.Equal("\"C:\\Program Files\\x.exe\"", CommandLine.Quote(@"C:\Program Files\x.exe"));
    }

    [Fact]
    public void SwitchQuotesValuesWithSpacesAfterTheEquals()
    {
        Assert.Equal("-AUTH_LOGIN=Player", CommandLine.Switch("AUTH_LOGIN", "Player"));
        Assert.Equal("-AUTH_LOGIN=\"Two Words\"", CommandLine.Switch("AUTH_LOGIN", "Two Words"));
        Assert.Throws<ArgumentException>(() => CommandLine.Switch("AUTH_LOGIN", "bad\"name"));
    }

    private static BuildSettings Cert() =>
        KnownBuilds.Create(@"F:\Builds\++Fortnite+Cert-CL-3532353\Fortnite", new BuildVersion(4, 16, 0, 3532353, "++Fortnite+Release-Cert"), allowUnsupported: false);

    [Fact]
    public void BattleRoyaleServersStartOnAthenaAndRegisterForMatchmaking()
    {
        var build = KnownBuilds.Create(@"F:\Builds.7.2", new BuildVersion(4, 16, 0, KnownBuilds.Fortnite172, "++Fortnite+Release-Cert"), allowUnsupported: false);
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(build.Changelist));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite18));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite181));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite182));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite19));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite191));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite110));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite111));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite21));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite22));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite23));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite24));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite242));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite25));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite30));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite31));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite311));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite311));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite32));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite33));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite351));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite352));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite36));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite40));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite41));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite42));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite440));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite441));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite442));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite45));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite45Later));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite50));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite50Later));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite510Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite510));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite521));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite530));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite540));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite541));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite600Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite600));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite600Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite600));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite601Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite601));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite602Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite602));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite610Earliest));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite610Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite610));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite620));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite621));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite622));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite630));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite631));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite700));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite710));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite720));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite730));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite740));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite800));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite820));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite840));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite850));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite851));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite900));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite901));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite910Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite910));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite920));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite921));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite930));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite940));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite941));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1000Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1000));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1000));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1000));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1010));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1010));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1010));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1020));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1020));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1020));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1030));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1030));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1030));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1031));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1031));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1031));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1040));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1040));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1040));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1100Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1100));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1100));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1100));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1101));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1101));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1101));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1110));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1110));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1110));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1111));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1111));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1111));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1120));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1120));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1120));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1121));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1121));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1121));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1130));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1130));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1130));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1131));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1131));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1131));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1140));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1140));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1140));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1150));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1150));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1150));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1200));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1200));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1200));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1210));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1210));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1210));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1221));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1221));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1221));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1230Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1230Earlier));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1230Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1230));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1230));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1230));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1240));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1240));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1240));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1241));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1241));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1241));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1250));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1250));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1250));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1260));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1260));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1260));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1261));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1261));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1261));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1300));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1300));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1300));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1320));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1320));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1320));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1330));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1330));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1330));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1340));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1400));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1410));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1420));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1430));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1440));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1450));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1460));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1500));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1510Earlier));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1510));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1520));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1521));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1530));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1550));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1600));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1610));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1620));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1630));
        Assert.Equal(BuildSupport.InProgress, KnownBuilds.SupportOf(KnownBuilds.Fortnite1640));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1340));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1400));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1410));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1420));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1430));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1440));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1450));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1460));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1500));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1510Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1510));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1520));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1521));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1530));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1550));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1600));
        Assert.Equal(BuildSupport.Full, KnownBuilds.SupportOf(KnownBuilds.Fortnite1420FolderName));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite1420FolderName));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1420FolderName));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1340));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1400));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1410));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1420));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1430));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1440));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1450));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1460));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1500));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1510Earlier));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1510));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1520));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1521));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1530));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1550));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite1600));
        Assert.Null(KnownBuilds.NameOf(12236980));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite941));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite941));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite940));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite940));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite930));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite930));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite921));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite921));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite920));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite920));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite740));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite740));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite800));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite800));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite730));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite730));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite720));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite720));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite710));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite710));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite700));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite631));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite630));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite622));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite621));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite620));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite610Earliest));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite610Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite610));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite602Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite602));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite601Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite601));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite541));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite540));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite530));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite521));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite510Earlier));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite510));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite50));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite50Later));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite191));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite24));
        Assert.True(KnownBuilds.HasBattleRoyale(KnownBuilds.Fortnite18));
        Assert.True(KnownBuilds.HasBattleRoyale(build.Changelist));
        Assert.False(KnownBuilds.HasBattleRoyale(Cert().Changelist));

        Assert.Contains("-CoreMode=BattleRoyale", Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer3", battleRoyale: true)));
        Assert.DoesNotContain("-CoreMode=BattleRoyale", Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1")));

        // By default 1.7.2 keeps one Save the World server and one Battle Royale one, which comes after it; 1.2 one.
        var servers = new ServerSettings();
        Assert.Equal(2, KnownBuilds.ServerCount(servers, build));
        Assert.Equal(1, KnownBuilds.ServerCount(servers, Cert()));
        Assert.False(servers.HostsBattleRoyale(1));
        Assert.True(servers.HostsBattleRoyale(2));
    }

    [Fact]
    public void OnlyBuildsFrom700HaveCreativeWhichBattleRoyaleServersHost()
    {
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite700));
        Assert.True(KnownBuilds.HasCreative(KnownBuilds.Fortnite710));
        foreach (var changelist in new[] { KnownBuilds.Cert, KnownBuilds.Fortnite12, KnownBuilds.Fortnite172, KnownBuilds.Fortnite601, KnownBuilds.Fortnite631 })
        {
            Assert.False(KnownBuilds.HasCreative(changelist));
        }
    }

    [Fact]
    public void ServerArgumentsHaveEveryRunServerSwitchAndTheRedirectsBackend()
    {
        var arguments = LaunchArguments.Server(Cert(), 5595, "CoreServer");

        // Core-Docs/Tools/run_server.py ARGS, CoreRedirect's backend (servers load it first) and the session region.
        string[] expected =
        [
            "-epicapp=Fortnite", "-epicenv=Prod", "-epicportal", "-httpproxy=127.0.0.1:5595", "-AUTH_LOGIN=CoreServer",
            $"-AUTH_PASSWORD={LaunchArguments.Password}", "-AUTH_TYPE=epic", "-SkipPatchCheck", "-nullrhi", "-nosplash", "-nosound",
            "-CoreBackend=http://127.0.0.1:5595", "-unattended", "-saveddirsuffix=CoreServer", "-McpRegion=NA",
        ];
        Assert.Equal(expected.Order(), Split("x.exe " + arguments).Skip(1).Order());
    }

    [Fact]
    public void ServersAdvertiseTheChosenRegionUnlessTheirBuildSetsAnother()
    {
        // The default -McpRegion=NA gives way to the backend's first Server Region (Core-Backend #121, #142; Core-Launcher #8).
        var build = Cert();
        var server = Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1", region: "EU"));
        Assert.Single(server, argument => argument.StartsWith("-McpRegion=", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("-McpRegion=EU", server);
        Assert.Contains("-McpRegion=NA", Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1", region: "NA")));
        Assert.Contains("-McpRegion=NA", Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1")));

        // A build without one gets it; one whose own arguments name another region keeps that.
        build.ServerArguments = "-epicapp=Fortnite";
        Assert.Contains("-McpRegion=OCE", Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1", region: "OCE")));
        build.ServerArguments = "-epicapp=Fortnite -McpRegion=BR";
        server = Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1", region: "EU"));
        Assert.Single(server, argument => argument.StartsWith("-McpRegion=", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("-McpRegion=BR", server);
        Assert.Equal("BR", KnownBuilds.OwnServerRegion(build.ServerArguments));
        Assert.Null(KnownBuilds.OwnServerRegion(Cert().ServerArguments));

        Assert.Equal(["NA", "EU", "OCE", "BR", "ASIA"], KnownBuilds.ServerRegions.Select(region => region.Code));
        Assert.DoesNotContain("-McpRegion", LaunchArguments.Client(Cert(), 5595, "Player"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("-epicapp=Fortnite -SkipPatchCheck", true)]
    [InlineData("-epicportals", true)]
    [InlineData("-EpicPortal -SkipPatchCheck", false)]
    [InlineData("-SkipPatchCheck -NoEpicPortal", false)]
    [InlineData("-SkipPatchCheck\t-epicportal", false)]
    [InlineData("-Name=\"a -epicportal b\"", true)]
    [InlineData("-Name=\"left open -EpicPortal", true)]
    public void AGameNeverOpensTheEpicGamesLauncherInstead(string arguments, bool added)
    {
        var build = Cert();
        (build.ClientArguments, build.ServerArguments) = (arguments, arguments);
        foreach (var line in new[] { LaunchArguments.Client(build, 5595, "Player"), LaunchArguments.Server(build, 5595, "CoreServer1") })
        {
            Assert.Equal(added, line.StartsWith("-epicportal ", StringComparison.Ordinal));
            Assert.Equal(added || arguments.Contains('\t') ? 1 : 0, Split("x.exe " + line).Count(argument => argument == "-epicportal"));
        }
    }

    [Fact]
    public void EveryKnownBuildsClientsAndServersSayTheyCameFromThePortal()
    {
        // Every start goes through LaunchArguments: Play and each further client, the launcher's servers, a friend's backend and
        // CoreServerHost. A build added as unsupported has no Core switches of its own.
        foreach (var changelist in KnownBuilds.Changelists.Append(1))
        {
            var build = KnownBuilds.Create("", BuildVersion.Unknown with { Changelist = changelist }, false);
            string[] lines =
            [
                LaunchArguments.Client(build, 5595, "Player"),
                LaunchArguments.Client(build, BackendEndpoint.Local(5595), "Two Words", "pass word", ["-CoreEditOnRelease"]),
                LaunchArguments.Client(build, new BackendEndpoint("play.example.org", 443, true), "Player"),
                LaunchArguments.Server(build, 5595, "CoreServer1", region: "EU"),
                LaunchArguments.Server(build, 5595, "CoreServer1", battleRoyale: true),
            ];
            Assert.All(lines, line => Assert.Single(Split("x.exe " + line), argument => argument == "-epicportal"));
        }
    }

    [Fact]
    public void AnUneditedBuildsCommandLineIsLeftAsItIs()
    {
        var build = KnownBuilds.Create("", BuildVersion.Unknown with { Changelist = KnownBuilds.Fortnite1440 }, false);
        Assert.Equal("-epicapp=Fortnite -epicenv=Prod -epicportal -SkipPatchCheck -httpproxy=127.0.0.1:5595 -CoreBackend=http://127.0.0.1:5595 "
            + "-AUTH_LOGIN=Player -AUTH_PASSWORD=Core -AUTH_TYPE=epic", LaunchArguments.Client(build, 5595, "Player"));
        Assert.StartsWith($"{build.ServerArguments} -httpproxy=127.0.0.1:5595 ", LaunchArguments.Server(build, 5595, "CoreServer1"));
    }

    [Fact]
    public void ServersAlwaysRunNullRhiAndUnattendedAndClientsNever()
    {
        var build = Cert();
        build.ServerArguments = "-epicapp=Fortnite -epicportal";
        var server = Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1"));
        Assert.Contains("-nullrhi", server);
        Assert.Contains("-unattended", server);

        var client = LaunchArguments.Client(Cert(), 5595, "Player");
        Assert.DoesNotContain("-nullrhi", client);
        Assert.DoesNotContain("-unattended", client);
        Assert.DoesNotContain("-saveddirsuffix", client);
        Assert.DoesNotContain("-McpRegion", client);

        build.ServerArguments += " -NullRHI -Unattended";
        server = Split("x.exe " + LaunchArguments.Server(build, 5595, "CoreServer1"));
        Assert.Single(server, argument => argument.Equals("-nullrhi", StringComparison.OrdinalIgnoreCase));
        Assert.Single(server, argument => argument.Equals("-unattended", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OnlyARedirectedProcessIsToldTheBackendUrl()
    {
        var build = Cert();
        Assert.Contains("-CoreBackend=http://127.0.0.1:6000", LaunchArguments.Client(build, 6000, "Player"));
        Assert.Contains("-CoreBackend=http://127.0.0.1:6000", LaunchArguments.Server(build, 6000, "CoreServer1"));

        build.ServerDlls = [DllRole.Server];
        Assert.DoesNotContain("-CoreBackend", LaunchArguments.Server(build, 6000, "CoreServer1"));
    }

    [Fact]
    public void ServersHostingForAFriendsBackendAreSentToIt()
    {
        var build = Cert();
        build.UseHttpProxy = true;
        var friend = new BackendEndpoint("203.0.113.7", 5600);
        var server = Split("x.exe " + LaunchArguments.Server(build, friend, "CoreServer-DESKTOP7-1", region: "EU"));
        Assert.Contains("-httpproxy=203.0.113.7:5600", server);
        Assert.Contains("-CoreBackend=http://203.0.113.7:5600", server);
        Assert.Contains("-AUTH_LOGIN=CoreServer-DESKTOP7-1", server);
        Assert.Contains("-McpRegion=EU", server);
        Assert.DoesNotContain(server, argument => argument.Contains("127.0.0.1", StringComparison.Ordinal));

        // This PC's own backend is unchanged.
        Assert.Equal(LaunchArguments.Server(build, BackendEndpoint.Local(5595), "CoreServer1"), LaunchArguments.Server(build, 5595, "CoreServer1"));
    }

    [Fact]
    public void ClientArgumentsUseThePlayerAndBackendPort()
    {
        var arguments = Split("x.exe " + LaunchArguments.Client(Cert(), 6000, "Two Words")).Skip(1).ToList();
        Assert.Contains("-httpproxy=127.0.0.1:6000", arguments);
        Assert.Contains("-AUTH_LOGIN=Two Words", arguments);
        Assert.DoesNotContain("-nullrhi", arguments);
    }

    [Fact]
    public void ClientArgumentsUseDefaultCorePasswordWhenUnsetOrWhitespace()
    {
        var b = Cert();
        Assert.Contains($"-AUTH_PASSWORD={LaunchArguments.Password}", LaunchArguments.Client(b, 5595, "Player"));
        Assert.Contains($"-AUTH_PASSWORD={LaunchArguments.Password}", LaunchArguments.Client(b, 5595, "Player", ""));
        Assert.Contains($"-AUTH_PASSWORD={LaunchArguments.Password}", LaunchArguments.Client(b, 5595, "Player", "   "));
        Assert.Contains($"-AUTH_PASSWORD={LaunchArguments.Password}", LaunchArguments.Client(b, 5595, "Player", null));
        Assert.Equal("Core", LaunchArguments.Password);
    }

    [Fact]
    public void ClientArgumentsUseCustomPasswordWhenProvided()
    {
        var b = Cert();
        var arguments = Split("x.exe " + LaunchArguments.Client(b, 5595, "Player", "MyCustomSecret"));
        Assert.Contains("-AUTH_PASSWORD=MyCustomSecret", arguments);
        Assert.DoesNotContain($"-AUTH_PASSWORD={LaunchArguments.Password}", arguments);
    }

    [Fact]
    public void BuildsWithoutHttpProxyGetNone()
    {
        var build = Cert();
        build.UseHttpProxy = false;
        Assert.DoesNotContain("-httpproxy", LaunchArguments.Client(build, 5595, "Player"));
    }
}
