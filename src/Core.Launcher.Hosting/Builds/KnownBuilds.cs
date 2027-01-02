using System.Text.RegularExpressions;
using Core.Launcher.Hosting.Backend;
using Core.Launcher.Hosting.Components;
using Core.Launcher.Hosting.Dlls;
using Core.Launcher.Hosting.Paks;
using Core.Launcher.Hosting.Settings;

namespace Core.Launcher.Hosting.Builds;

/// <summary>How far Core supports a build (<see cref="KnownBuilds.SupportOf"/>).</summary>
public enum BuildSupport
{
    /// <summary>Not a build Core knows: turned away unless <see cref="LauncherSettings.AllowUnsupportedBuilds"/> is on.</summary>
    Unsupported,

    /// <summary>Core knows the build and is working on it: it plays and hosts like a supported build, marked as in progress.</summary>
    InProgress,

    /// <summary>Supported: Core is tested on it.</summary>
    Full,
}

/// <summary>A region servers can advertise: its code for -McpRegion= and the name the client's settings show for it.</summary>
public sealed record ServerRegion(string Code, string Name);

/// <summary>
/// Per-build launch settings, keyed by changelist. A build missing here gets the same shape with no DLLs, or Core's
/// defaults when <see cref="LauncherSettings.AllowUnsupportedBuilds"/> is on.
/// </summary>
public static partial class KnownBuilds
{
    /// <summary>Fortnite 1.1, ++Fortnite+Release-Cert (its files carry no version number; players call it 1.1).</summary>
    public const int Cert = 3532353;

    /// <summary>
    /// Fortnite 1.2, also ++Fortnite+Release-Cert on UE 4.16.0. Same layout and launch line as 1.1: its exe takes the same
    /// switches (-httpproxy, -McpRegion, -SkipPatchCheck, -nullrhi, -nosound, -AUTH_*).
    /// </summary>
    public const int Fortnite12 = 3541083;

    /// <summary>Fortnite 1.7.2, ++Fortnite+Release-Cert CL-3700114 on UE 4.16.0: the first build with Battle Royale.</summary>
    public const int Fortnite172 = 3700114;

    /// <summary>
    /// Fortnite 1.8, ++Fortnite+Release-Live CL-3724489 on UE 4.16.0. Plays like 1.7.2; its exe drops -nullrhi unless the
    /// command line whitelist lets it through (<see cref="ExePatcher"/>).
    /// </summary>
    public const int Fortnite18 = 3724489;

    /// <summary>Fortnite 1.8.1, ++Fortnite+Release-Cert CL-3729133 on UE 4.16.0: 1.8's patch (voice chat muting, Battle Royale
    /// fixes).</summary>
    public const int Fortnite181 = 3729133;

    /// <summary>Fortnite 1.8.2, ++Fortnite+Release-Cert CL-3741772 on UE 4.16.0: the Bush and the Battle Royale Season Shop.</summary>
    public const int Fortnite182 = 3741772;

    /// <summary>Fortnite 1.9, ++Fortnite+Release-Live CL-3757339 on UE 4.16.0: Battle Royale launch pads and per playlist loot.</summary>
    public const int Fortnite19 = 3757339;

    /// <summary>Fortnite 1.9.1, ++Fortnite+Release-Cert CL-3775276 on UE 4.16.0: smoke grenades and the end of Fortnitemares.</summary>
    public const int Fortnite191 = 3775276;

    /// <summary>Fortnite 1.10, ++Fortnite+Release-Cert CL-3790078 on UE 4.19.0: fixed Mutant Storm targets, the 50v50 mode and the Winter Bus, on the first UE 4.19 build.</summary>
    public const int Fortnite110 = 3790078;

    /// <summary>Fortnite 1.11, ++Fortnite+Release-Cert CL-3807424 on UE 4.19.0: the Winterfest update, with the holiday map, Snowfall and the Frostnite mode.</summary>
    public const int Fortnite111 = 3807424;

    /// <summary>Fortnite 2.1, ++Fortnite+Release-Cert CL-3825894 on UE 4.19.0: the first 2.x build, in Season 2.</summary>
    public const int Fortnite21 = 3825894;

    /// <summary>Fortnite 2.2, ++Fortnite+Release-Cert CL-3841827 on UE 4.19.0: Season 2's 2.2.0 update.</summary>
    public const int Fortnite22 = 3841827;

    /// <summary>Fortnite 2.3, ++Fortnite+Release-Cert CL-3847564 on UE 4.19.0: Season 2's 2.3.0 update.</summary>
    public const int Fortnite23 = 3847564;

    /// <summary>Fortnite 2.4, ++Fortnite+Release-Cert CL-3858292 on UE 4.19.0: Season 2's 2.4.0 update.</summary>
    public const int Fortnite24 = 3858292;

    /// <summary>Fortnite 2.4.2, ++Fortnite+Release-Next CL-3870737 on UE 4.19.0: Season 2's 2.4.2 update.</summary>
    public const int Fortnite242 = 3870737;

    /// <summary>Fortnite 2.5, ++Fortnite+Release-2.5 CL-3889387 on UE 4.20.0: Season 2's 2.5.0 update.</summary>
    public const int Fortnite25 = 3889387;

    /// <summary>Fortnite 3.0, ++Fortnite+Release-3.0.0 CL-3901517 on UE 4.20.0: the first build of Season 3.</summary>
    public const int Fortnite30 = 3901517;

    /// <summary>Fortnite 3.1, ++Fortnite+Release-3.1 CL-3915963 on UE 4.20.0: Season 3's 3.1.0 update.</summary>
    public const int Fortnite31 = 3915963;

    /// <summary>Fortnite 3.1.1, ++Fortnite+Release-3.1 CL-3917250 on UE 4.20.0: 3.1.1 — crash fixes on top of 3.1.</summary>
    public const int Fortnite311 = 3917250;

    /// <summary>Fortnite 3.2, ++Fortnite+Release-3.2 CL-3935073 on UE 4.20.0: Season 3's 3.2 update.</summary>
    public const int Fortnite32 = 3935073;

    /// <summary>
    /// Fortnite 3.3, ++Fortnite+Release-3.3 CL-3942182 on UE 4.20.0, released 15 March 2018: Battle Royale gets Remote Explosives
    /// (a rare, aim-down-sights detonated explosive, stacks of 4) and the Supply Llama (3 per match at random spots, opened
    /// like a chest), loses the Smoke Grenade to the vault, and the Hunting Rifle drops its 'No Scope' name. Treasure chests
    /// get 500 health and ammo boxes 250. The Blitz mode (short storm, more loot) is enabled on 19 March. Save the World gets
    /// the Luck of the Storm questline and the Shamrock Reclaimer Outlander, and reverts v3.2's Critical Chance change.
    /// </summary>
    public const int Fortnite33 = 3942182;

    /// <summary>
    /// Fortnite 3.5.1, ++Fortnite+Release-3.5 CL-4000805 on UE 4.20.0, the 11 April 2018 update (v3.50 plus its 3.5.1 hotfix):
    /// Battle Royale gets Replay Mode, the Port-A-Fort (an epic thrown item that builds a three-story metal fort at the impact
    /// point; stacks of 1, up to 5), a short equip time on slower weapons, a weaker Guided Missile and the updated 50v50 mode.
    /// Save the World gets the Cyberpunk Heroes and Neon Weapons. The 3.5.1 hotfix fixes sprint-fire and Replay crashes.
    /// </summary>
    public const int Fortnite351 = 4000805;

    /// <summary>
    /// Fortnite 3.5.2, ++Fortnite+Release-3.5 CL-4008490 on UE 4.20, a later build of 3.5's content update. The archive is Battle
    /// Royale only, like 3.5.1's, with only pakchunk0, so Save the World content is not in it.
    /// </summary>
    public const int Fortnite352 = 4008490;

    /// <summary>
    /// Fortnite 3.6, ++Fortnite+Release-3.6 CL-4019403 on UE 4.20. The archive is Battle Royale only, like 3.5.x's, with only
    /// pakchunk0, so Save the World content is not in it.
    /// </summary>
    public const int Fortnite36 = 4019403;

    /// <summary>
    /// Fortnite 4.0, ++Fortnite+Release-4.0 CL-4039451 on UE 4.20, Season 4's launch build. Unlike 3.5 and 3.6, the archive is a
    /// full install with the Save the World paks (pakchunk1, 2, 5, 7, 8 and 9) next to Battle Royale's.
    /// </summary>
    public const int Fortnite40 = 4039451;

    /// <summary>
    /// Fortnite 4.1, ++Fortnite+Release-4.1 CL-4053532 on UE 4.20: Season 4's 4.1 update. Like 4.0, the archive is a full install
    /// with the Save the World paks next to Battle Royale's.
    /// </summary>
    public const int Fortnite41 = 4053532;

    /// <summary>Fortnite 4.2, ++Fortnite+Release-4.2 CL-4072250 on UE 4.20: Season 4's 4.2 update.</summary>
    public const int Fortnite42 = 4072250;

    /// <summary>Fortnite 4.4.0, ++Fortnite+Release-4.4 CL-4117433 on UE 4.20: Season 4's 4.4 update (4.3 was skipped, nobody has a build of it).</summary>
    public const int Fortnite440 = 4117433;

    /// <summary>Fortnite 4.4.1, ++Fortnite+Release-4.4 CL-4127312 on UE 4.20: the first 4.4 hotfix.</summary>
    public const int Fortnite441 = 4127312;

    /// <summary>Fortnite 4.4.2, CL-4132537 on UE 4.20: the second 4.4 hotfix, named "Release-4.4.x" by CUE4Parse and its paks.</summary>
    public const int Fortnite442 = 4132537;

    /// <summary>Fortnite 4.5, ++Fortnite+Release-4.5 CL-4159770 on UE 4.20: the earlier of the two builds called v4.5 (its paks say 4.5.0).</summary>
    public const int Fortnite45 = 4159770;

    /// <summary>Fortnite 4.5, ++Fortnite+Release-4.5 CL-4166199 on UE 4.20: the later of the two builds called v4.5.</summary>
    public const int Fortnite45Later = 4166199;

    /// <summary>Fortnite 5.0, ++Fortnite+Release-5.0 CL-4204761 on UE 4.21, Season 5: the earlier of the two builds called v5.00 (Core-ServerAssets names its pak 5.00).</summary>
    public const int Fortnite50 = 4204761;

    /// <summary>
    /// Fortnite 5.0, ++Fortnite+Release-5.0 CL-4214610 on UE 4.21.0: the later of the two builds called v5.00 (Core-ServerAssets
    /// names its pak 5.0.1, but the exe's own build string is Release-5.0). 5.0 is the first UE 4.21 build Core knows.
    /// </summary>
    public const int Fortnite50Later = 4214610;

    /// <summary>Fortnite 5.10, ++Fortnite+Release-5.10 CL-4225813 on UE 4.21, Season 5: the earlier of the two builds called v5.10.</summary>
    public const int Fortnite510Earlier = 4225813;

    /// <summary>Fortnite 5.10, ++Fortnite+Release-5.10 CL-4240749 on UE 4.21, Season 5: the later of the two builds called v5.10.</summary>
    public const int Fortnite510 = 4240749;

    /// <summary>Fortnite 5.21, ++Fortnite+Release-5.21 CL-4288479 on UE 4.21, Season 5.</summary>
    public const int Fortnite521 = 4288479;

    /// <summary>Fortnite 5.30, ++Fortnite+Release-5.30 CL-4305896 on UE 4.21, Season 5.</summary>
    public const int Fortnite530 = 4305896;

    /// <summary>Fortnite 5.40, ++Fortnite+Release-5.40 CL-4352937 on UE 4.21, Season 5.</summary>
    public const int Fortnite540 = 4352937;

    /// <summary>Fortnite 5.41, ++Fortnite+Release-5.41 CL-4363240 on UE 4.21, Season 5 (the 5.41 hotfix).</summary>
    public const int Fortnite541 = 4363240;

    /// <summary>Fortnite 6.00, ++Fortnite+Release-6.00 CL-4395664 on UE 4.21, Season 6: the earlier of the two builds called v6.00 (https://fortnite.fandom.com/wiki/Update_v6.00).</summary>
    public const int Fortnite600Earlier = 4395664;

    /// <summary>Fortnite 6.00, ++Fortnite+Release-6.00 CL-4402180 on UE 4.21, Season 6: the later of the two builds called v6.00.</summary>
    public const int Fortnite600 = 4402180;

    /// <summary>Fortnite 6.01, ++Fortnite+Release-6.01 CL-4417689 on UE 4.21, Season 6: the earlier of the two builds called v6.01 (https://fortnite.fandom.com/wiki/Update_v6.01).</summary>
    public const int Fortnite601Earlier = 4417689;

    /// <summary>Fortnite 6.01, ++Fortnite+Release-6.01 CL-4424678 on UE 4.21, Season 6: the later of the two builds called v6.01.</summary>
    public const int Fortnite601 = 4424678;

    /// <summary>Fortnite 6.02, ++Fortnite+Release-6.02 CL-4442095 on UE 4.21, Season 6: the earlier of the two builds called v6.02, with the Disco Domination limited time mode and the Quad Rocket Launcher (https://fortnite.fandom.com/wiki/Update_v6.02).</summary>
    public const int Fortnite602Earlier = 4442095;

    /// <summary>Fortnite 6.02, ++Fortnite+Release-6.02 CL-4461277 on UE 4.21, Season 6: the later of the two builds called v6.02.</summary>
    public const int Fortnite602 = 4461277;

    /// <summary>Fortnite 6.10, ++Fortnite+Release-6.10 CL-4464155 on UE 4.21, Season 6: the earliest of the three builds called v6.10, with the Quadcrasher two-seater vehicle and the Events tab for in-game tournaments (https://fortnite.fandom.com/wiki/Update_v6.10).</summary>
    public const int Fortnite610Earliest = 4464155;

    /// <summary>Fortnite 6.10, ++Fortnite+Release-6.10 CL-4476098 on UE 4.21, Season 6: the middle of the three builds called v6.10.</summary>
    public const int Fortnite610Earlier = 4476098;

    /// <summary>Fortnite 6.10, ++Fortnite+Release-6.10 CL-4480234 on UE 4.21, Season 6: the latest of the three builds called v6.10.</summary>
    public const int Fortnite610 = 4480234;

    /// <summary>Fortnite 6.20, ++Fortnite+Release-6.20 CL-4497486 on UE 4.21, Season 6: the Fortnitemares event with Cube Monsters, the Six Shooter, Glider Re-Deploy and a redesigned Social List (https://fortnite.fandom.com/wiki/Update_v6.20).</summary>
    public const int Fortnite620 = 4497486;

    /// <summary>Fortnite 6.21, ++Fortnite+Release-6.21 CL-4526925 on UE 4.21, Season 6: adds the Balloons item, the Dim Mak Igor Hero in Save the World, and vaults the Semi-Auto Sniper, Guided Missile and Dual Pistols (https://fortnite.fandom.com/wiki/Update_v6.21).</summary>
    public const int Fortnite621 = 4526925;

    /// <summary>Fortnite 6.22, ++Fortnite+Release-6.22 CL-4543176 on UE 4.21, Season 6: adds the Heavy Assault Rifle, the Team Terror limited-time mode with Cube Monsters and a returning Blitz mode, and NFL outfits (https://fortnite.fandom.com/wiki/Update_v6.22).</summary>
    public const int Fortnite622 = 4543176;

    /// <summary>Fortnite 6.30, ++Fortnite+Release-6.30 CL-4573096 on UE 4.21, Season 6: adds the Food Fight limited-time mode and the Mounted Turret trap, and in Save the World the Homebase menus with Upgrades and Research pages and the Last Word Revolver (per press coverage, https://wccftech.com/fortnite-update-6-30-save-the-world/; the wiki page https://fortnite.fandom.com/wiki/Update_v6.30 could not be fetched).</summary>
    public const int Fortnite630 = 4573096;

    /// <summary>Fortnite 6.31, ++Fortnite+Release-6.31 CL-4573279 on UE 4.21, Season 6: adds the Team Rumble limited-time mode and Epic and Legendary Pump Shotguns, and in Save the World the R.O.S.I.E. Constructor, the Six Feet Under Shovel and Canny Valley Act 2 (https://fortnite.fandom.com/wiki/Update_v6.31).</summary>
    public const int Fortnite631 = 4573279;

    /// <summary>Fortnite 7.00, ++Fortnite+Release-7.00 CL-4629139 on UE 4.22 (the first 4.22 build), Season 7 (released 6 December 2018): moves Battle Royale to the iceberg map with Polar Peak and Frosty Flights, adds the X-4 Stormwing plane, Wraps, ziplines and Creative early access, and in Save the World Canny Valley Act 3 (https://fortnite.fandom.com/wiki/Update_v7.00).</summary>
    public const int Fortnite700 = 4629139;

    /// <summary>Fortnite 7.10, ++Fortnite+Release-7.10 CL-4667333 on UE 4.22, Season 7 (released 18 December 2018): brings the 14 Days of Fortnite event with new and returning limited-time modes, Heavy Assault Rifle and Balloon changes and ground vehicles that slide on ice, and in Save the World the Frostnite survival mode (https://fortnite.fandom.com/wiki/Update_v7.10).</summary>
    public const int Fortnite710 = 4667333;

    /// <summary>Fortnite 7.20, ++Fortnite+Release-7.20 CL-4727874 on UE 4.22, Season 7 (released 15 January 2019): the season's next content update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v7.20).</summary>
    public const int Fortnite720 = 4727874;

    /// <summary>Fortnite 7.30, ++Fortnite+Release-7.30 CL-4834550 on UE 4.22, Season 7 (released 29 January 2019): the season's next content update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v7.30).</summary>
    public const int Fortnite730 = 4834550;

    /// <summary>Fortnite 7.40, ++Fortnite+Release-7.40 CL-5046157 on UE 4.22, Season 7 (released 14 February 2019): the season's next content update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v7.40).</summary>
    public const int Fortnite740 = 5046157;

    /// <summary>Fortnite 8.00, ++Fortnite+Release-8.00 CL-5203069 on UE 4.22, Season 8 (released 28 February 2019): the season's first build, with the volcano and its lava and volcanic vents, Sunny Steps and Lazy Lagoon, the Pirate Cannon and Party Assist in Battle Royale, Creative's voice channels and jungle hub, and Save the World's Hero Loadout (https://fortnite.fandom.com/wiki/Update_v8.00).</summary>
    public const int Fortnite800 = 5203069;

    /// <summary>Fortnite 8.20, ++Fortnite+Release-8.20 CL-5625478 on UE 4.22, Season 8 (released 27 March 2019): the season's next content update (8.10 and 8.11 are skipped), with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v8.20).</summary>
    public const int Fortnite820 = 5625478;

    /// <summary>Fortnite 8.30, ++Fortnite+Release-8.30 CL-5793395 on UE 4.23, Season 8 (released 10 April 2019): the season's next content update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v8.30).</summary>
    public const int Fortnite830 = 5793395;

    /// <summary>Fortnite 8.40, ++Fortnite+Release-8.40 CL-6005771 on UE 4.23, Season 8 (released 17 April 2019): the season's next content update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v8.40).</summary>
    public const int Fortnite840 = 6005771;

    /// <summary>Fortnite 8.50, ++Fortnite+Release-8.50 CL-6058028 on UE 4.23, Season 8 (released 25 April 2019): the season's next content update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v8.50).</summary>
    public const int Fortnite850 = 6058028;

    /// <summary>Fortnite 8.51, ++Fortnite+Release-8.51 CL-6165369 on UE 4.23, Season 8 (released 2 May 2019): the season's hotfix update, adding the Shadow Bomb, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v8.51).</summary>
    public const int Fortnite851 = 6165369;

    /// <summary>Fortnite 9.00, ++Fortnite+Release-9.00 CL-6337466 on UE 4.23, Season 9 (released 9 May 2019): the season's launch, with Neo Tilted, Mega Mall and the Slipstreams, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.00).</summary>
    public const int Fortnite900 = 6337466;

    /// <summary>Fortnite 9.01, ++Fortnite+Release-9.01 CL-6428087 on UE 4.23, Season 9: the season's first hotfix update, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.01).</summary>
    public const int Fortnite901 = 6428087;

    /// <summary>Fortnite 9.10, ++Fortnite+Release-9.10 CL-6573057 on UE 4.23, Season 9: the earlier of the two builds called v9.10.</summary>
    public const int Fortnite910Earlier = 6573057;

    /// <summary>Fortnite 9.10, ++Fortnite+Release-9.10 CL-6639283 on UE 4.23, Season 9: the later of the two builds called v9.10, the content update.</summary>
    public const int Fortnite910 = 6639283;

    /// <summary>Fortnite 9.20, ++Fortnite+Release-9.20 CL-6822798 on UE 4.23, Season 9, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.20).</summary>
    public const int Fortnite920 = 6822798;

    /// <summary>Fortnite 9.21, ++Fortnite+Release-9.21 CL-6922310 on UE 4.23, Season 9, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.21).</summary>
    public const int Fortnite921 = 6922310;

    /// <summary>Fortnite 9.30, ++Fortnite+Release-9.30 CL-7095426 on UE 4.23, Season 9, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.30 and https://fortnite.fandom.com/wiki/Content_Update_v9.30).</summary>
    public const int Fortnite930 = 7095426;

    /// <summary>Fortnite 9.40, ++Fortnite+Release-9.40 CL-7315705 on UE 4.23, Season 9, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.40).</summary>
    public const int Fortnite940 = 7315705;

    /// <summary>Fortnite 9.41, ++Fortnite+Release-9.41 CL-7609292 on UE 4.23, Season 9, with the changes listed in its patch notes (https://fortnite.fandom.com/wiki/Update_v9.41).</summary>
    public const int Fortnite941 = 7609292;

    /// <summary>Fortnite 10.00, ++Fortnite+Release-10.00 CL-7658179 on UE 4.23, Season X: the earlier of the two builds called v10.00 (https://fortnite.fandom.com/wiki/Update_v10.00).</summary>
    public const int Fortnite1000Earlier = 7658179;

    /// <summary>Fortnite 10.00, ++Fortnite+Release-10.00 CL-7704164 on UE 4.23, Season X: the later of the two builds called v10.00, the content update (https://fortnite.fandom.com/wiki/Content_Update_v10.00).</summary>
    public const int Fortnite1000 = 7704164;

    /// <summary>Fortnite 10.10, ++Fortnite+Release-10.10 CL-7955722 on UE 4.23, Season X (https://fortnite.fandom.com/wiki/Update_v10.10).</summary>
    public const int Fortnite1010 = 7955722;

    /// <summary>Fortnite 10.20, ++Fortnite+Release-10.20 CL-8456527 on UE 4.23, Season X (https://fortnite.fandom.com/wiki/Update_v10.20).</summary>
    public const int Fortnite1020 = 8456527;

    /// <summary>Fortnite 10.30, ++Fortnite+Release-10.30 CL-8569414 on UE 4.23, Season X (https://fortnite.fandom.com/wiki/Update_v10.30).</summary>
    public const int Fortnite1030 = 8569414;

    /// <summary>Fortnite 10.31, ++Fortnite+Release-10.31 CL-8723043 on UE 4.23, Season X (https://fortnite.fandom.com/wiki/Update_v10.31).</summary>
    public const int Fortnite1031 = 8723043;

    /// <summary>Fortnite 10.40, ++Fortnite+Release-10.40 CL-9380822 on UE 4.23, Season X (https://fortnite.fandom.com/wiki/Update_v10.40).</summary>
    public const int Fortnite1040 = 9380822;

    /// <summary>Fortnite 11.00, ++Fortnite+Release-11.00 CL-9562734 on UE 4.24, Chapter 2 Season 1: the earlier of the two builds called v11.00 (https://fortnite.fandom.com/wiki/Update_v11.00).</summary>
    public const int Fortnite1100Earlier = 9562734;

    /// <summary>Fortnite 11.00, ++Fortnite+Release-11.00 CL-9603448 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.00).</summary>
    public const int Fortnite1100 = 9603448;

    /// <summary>Fortnite 11.01, ++Fortnite+Release-11.01 CL-9728272 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.01).</summary>
    public const int Fortnite1101 = 9728272;

    /// <summary>Fortnite 11.10, ++Fortnite+Release-11.10 CL-9901083 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.10).</summary>
    public const int Fortnite1110 = 9901083;

    /// <summary>Fortnite 11.11, ++Fortnite+Release-11.11 CL-10082788 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.11).</summary>
    public const int Fortnite1111 = 10082788;

    /// <summary>Fortnite 11.20, ++Fortnite+Release-11.20 CL-10297577 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.20).</summary>
    public const int Fortnite1120 = 10297577;

    /// <summary>Fortnite 11.21, ++Fortnite+Release-11.21 CL-10481509 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.21).</summary>
    public const int Fortnite1121 = 10481509;

    /// <summary>Fortnite 11.30, ++Fortnite+Release-11.30 CL-10708866 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.30).</summary>
    public const int Fortnite1130 = 10708866;

    /// <summary>Fortnite 11.31, ++Fortnite+Release-11.31 CL-10800459 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.31).</summary>
    public const int Fortnite1131 = 10800459;

    /// <summary>Fortnite 11.40, ++Fortnite+Release-11.40 CL-11039906 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.40).</summary>
    public const int Fortnite1140 = 11039906;

    /// <summary>Fortnite 11.50, ++Fortnite+Release-11.50 CL-11265652 on UE 4.24, Chapter 2 Season 1 (https://fortnite.fandom.com/wiki/Update_v11.50).</summary>
    public const int Fortnite1150 = 11265652;

    /// <summary>Fortnite 12.00, ++Fortnite+Release-12.00 CL-11556442 on UE 4.24, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.00).</summary>
    public const int Fortnite1200 = 11556442;

    /// <summary>Fortnite 12.10, ++Fortnite+Release-12.10 CL-11883027 on UE 4.24, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.10).</summary>
    public const int Fortnite1210 = 11883027;

    /// <summary>Fortnite 12.21, ++Fortnite+Release-12.21 CL-12353830 on UE 4.25, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.21). 12.20 is skipped: nobody has a copy of it.</summary>
    public const int Fortnite1221 = 12353830;

    /// <summary>Fortnite 12.30, ++Fortnite+Release-12.30 CL-12493283 on UE 4.25, Chapter 2 Season 2: the earlier of the two builds called v12.30 (https://fortnite.fandom.com/wiki/Update_v12.30). Supported on the owner's approval (Core-Launcher #32) with CL-12624643's game data and server assets.</summary>
    public const int Fortnite1230Earlier = 12493283;

    /// <summary>Fortnite 12.30, ++Fortnite+Release-12.30 CL-12624643 on UE 4.25, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.30).</summary>
    public const int Fortnite1230 = 12624643;

    /// <summary>Fortnite 12.40, ++Fortnite+Release-12.40 CL-12837456 on UE 4.25, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.40).</summary>
    public const int Fortnite1240 = 12837456;

    /// <summary>Fortnite 12.41, ++Fortnite+Release-12.41 CL-12905909 on UE 4.25, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.41).</summary>
    public const int Fortnite1241 = 12905909;

    /// <summary>Fortnite 12.50, ++Fortnite+Release-12.50 CL-13137020 on UE 4.25, Chapter 2 Season 2 (https://fortnite.fandom.com/wiki/Update_v12.50).</summary>
    public const int Fortnite1250 = 13137020;

    /// <summary>Fortnite 12.60, ++Fortnite+Release-12.60 CL-13315662 on UE 4.25, Chapter 2 Season 2, released 20 May 2020 (https://fortnite.fandom.com/wiki/Update_v12.60).</summary>
    public const int Fortnite1260 = 13315662;

    /// <summary>Fortnite 12.61, ++Fortnite+Release-12.61 CL-13498980 on UE 4.25, Chapter 2 Season 2, released 26 May 2020 (https://fortnite.fandom.com/wiki/Update_v12.61).</summary>
    public const int Fortnite1261 = 13498980;

    /// <summary>Fortnite 13.00, ++Fortnite+Release-13.00 CL-13649278 on UE 4.26, Chapter 2 Season 3, released 17 June 2020 (https://fortnite.fandom.com/wiki/Update_v13.00).</summary>
    public const int Fortnite1300 = 13649278;

    /// <summary>Fortnite 13.20, ++Fortnite+Release-13.20 CL-13777676 on UE 4.26, Chapter 2 Season 3, released 30 June 2020 (https://fortnite.fandom.com/wiki/Update_v13.20).</summary>
    public const int Fortnite1320 = 13777676;

    /// <summary>Fortnite 13.30, ++Fortnite+Release-13.30 CL-13884634 on UE 4.26, Chapter 2 Season 3, released 21 July 2020 (https://fortnite.fandom.com/wiki/Update_v13.30).</summary>
    public const int Fortnite1330 = 13884634;

    /// <summary>Fortnite 13.40, ++Fortnite+Release-13.40 CL-14113327 on UE 4.26, Chapter 2 Season 3, released 5 August 2020 (https://fortnite.fandom.com/wiki/Update_v13.40).</summary>
    public const int Fortnite1340 = 14113327;

    /// <summary>Fortnite 14.00, ++Fortnite+Release-14.00 CL-14211474 on UE 4.26, Chapter 2 Season 4, released 27 August 2020 (https://fortnite.fandom.com/wiki/Update_v14.00).</summary>
    public const int Fortnite1400 = 14211474;

    /// <summary>Fortnite 14.10, ++Fortnite+Release-14.10 CL-14312695 on UE 4.26, Chapter 2 Season 4, released September 2020 (https://fortnite.fandom.com/wiki/Update_v14.10).</summary>
    public const int Fortnite1410 = 14312695;

    /// <summary>Fortnite 14.20, ++Fortnite+Release-14.20 CL-14354056 on UE 4.26, Chapter 2 Season 4, released 23 September 2020 (https://fortnite.fandom.com/wiki/Update_v14.20).</summary>
    public const int Fortnite1420 = 14354056;

    /// <summary>
    /// The changelist the shared 14.20 is named after ("14.20-CL-14384759"), though its exe says
    /// <see cref="Fortnite1420"/>. v1.9.1 knew 14.20 by this one only, so a build saved with it stays known.
    /// </summary>
    public const int Fortnite1420FolderName = 14384759;

    /// <summary>Fortnite 14.30, ++Fortnite+Release-14.30 CL-14456520 on UE 4.26, Chapter 2 Season 4, released 13 October 2020 (https://fortnite.fandom.com/wiki/Update_v14.30).</summary>
    public const int Fortnite1430 = 14456520;

    /// <summary>
    /// Fortnite 14.40, ++Fortnite+Release-14.40 CL-14550713 on UE 4.26, Chapter 2 Season 4 (https://fortnite.fandom.com/wiki/Update_v14.40).
    /// The first build whose packages are in IoStore containers: a .utoc and .ucas beside each .pak (<see cref="IoStore"/>).
    /// </summary>
    public const int Fortnite1440 = 14550713;

    /// <summary>Fortnite 14.50, ++Fortnite+Release-14.50 CL-14643651 on UE 4.26, Chapter 2 Season 4 (https://fortnite.fandom.com/wiki/Update_v14.50).</summary>
    public const int Fortnite1450 = 14643651;

    /// <summary>Fortnite 14.60, ++Fortnite+Release-14.60 CL-14786821 on UE 4.26, Chapter 2 Season 4 (https://fortnite.fandom.com/wiki/Update_v14.60).</summary>
    public const int Fortnite1460 = 14786821;

    /// <summary>Fortnite 15.00, ++Fortnite+Release-15.00 CL-14835335 on UE 4.26, Chapter 2 Season 5 (https://fortnite.fandom.com/wiki/Update_v15.00).</summary>
    public const int Fortnite1500 = 14835335;

    /// <summary>Fortnite 15.10, ++Fortnite+Release-15.10 CL-14937640 on UE 4.26, Chapter 2 Season 5: the earlier of the two builds called v15.10. Not tested yet.</summary>
    public const int Fortnite1510Earlier = 14937640;

    /// <summary>Fortnite 15.10, ++Fortnite+Release-15.10 CL-15014719 on UE 4.26, Chapter 2 Season 5 (https://fortnite.fandom.com/wiki/Update_v15.10).</summary>
    public const int Fortnite1510 = 15014719;

    /// <summary>Fortnite 15.20, ++Fortnite+Release-15.20 CL-15070882 on UE 4.26, Chapter 2 Season 5 (https://fortnite.fandom.com/wiki/Update_v15.20).</summary>
    public const int Fortnite1520 = 15070882;

    /// <summary>Fortnite 15.21, ++Fortnite+Release-15.21 CL-15083856 on UE 4.26, Chapter 2 Season 5 (https://fortnite.fandom.com/wiki/Update_v15.21).</summary>
    public const int Fortnite1521 = 15083856;

    /// <summary>Fortnite 15.30, ++Fortnite+Release-15.30 CL-15341163 on UE 4.26, Chapter 2 Season 5 (https://fortnite.fandom.com/wiki/Update_v15.30).</summary>
    public const int Fortnite1530 = 15341163;

    /// <summary>Fortnite 15.50, ++Fortnite+Release-15.50 CL-15526472 on UE 4.26, Chapter 2 Season 5 (https://fortnite.fandom.com/wiki/Update_v15.50).</summary>
    public const int Fortnite1550 = 15526472;

    /// <summary>Fortnite 16.00, ++Fortnite+Release-16.00 CL-15685441 on UE 4.26, Chapter 2 Season 6 (https://fortnite.fandom.com/wiki/Update_v16.00).</summary>
    public const int Fortnite1600 = 15685441;

    /// <summary>Fortnite 16.10, ++Fortnite+Release-16.10 CL-15913292 on UE 4.26, Chapter 2 Season 6 (https://fortnite.fandom.com/wiki/Update_v16.10).</summary>
    public const int Fortnite1610 = 15913292;

    /// <summary>Fortnite 16.20, ++Fortnite+Release-16.20 CL-15987165 on UE 4.26, Chapter 2 Season 6 (https://fortnite.fandom.com/wiki/Update_v16.20).</summary>
    public const int Fortnite1620 = 15987165;

    /// <summary>Fortnite 16.30, ++Fortnite+Release-16.30 CL-16163563 on UE 4.26, Chapter 2 Season 6 (https://fortnite.fandom.com/wiki/Update_v16.30).</summary>
    public const int Fortnite1630 = 16163563;

    /// <summary>Fortnite 16.40, ++Fortnite+Release-16.40 CL-16218553 on UE 4.26, Chapter 2 Season 6 (https://fortnite.fandom.com/wiki/Update_v16.40).</summary>
    public const int Fortnite1640 = 16218553;

    /// <summary>
    /// What a Battle Royale server gets. Core takes the map and playlist from the build's own data (on 1.7.2 the Battle
    /// Royale zone theme's Athena_Terrain and solo playlist; the match's playlist comes with its assignment) and
    /// registers the server with the matchmaking service that Battle Royale's players queue on, so the launcher needs no
    /// per-build map. Core-Docs/Athena-Plan.md.
    /// <para>
    /// These servers host Creative too, on builds that have it (<see cref="HasCreative"/>): Core has no mode of its own for
    /// Creative. A Creative match is a Battle Royale server's whose matchmaking assignment names Playlist_PlaygroundV2
    /// (PlaylistId 35, 16 players): Core-Backend gives each Creative party a free server of its own at once, and CoreV2
    /// runs Creative's stripped server code (the hub's rifts, islands from the backend's DSS) on 7.00's Creative classes
    /// and that playlist's bEnableCreativeMode (CoreV2 #471, Core-Backend d0ecb0d). Core-Launcher #20.
    /// </para>
    /// </summary>
    public const string BattleRoyaleServerArguments = "-CoreMode=BattleRoyale";

    /// <summary>The Settings → Builds switch that lets unsupported builds use Core, by its label.</summary>
    public const string AllowUnsupportedSetting = "Allow unsupported builds";

    /// <summary>What Home shows next to an in-progress build.</summary>
    public const string InProgressNote = "support in progress, some things may not work yet";

    // No -FORCELOGFLUSH: it can deadlock the game at start-up (see SettingsStore's version 1 migration).
    private const string ClientArguments = "-epicapp=Fortnite -epicenv=Prod -epicportal -SkipPatchCheck";

    private const string ServerArguments = ClientArguments + " -nullrhi -nosplash -nosound";

    /// <summary>
    /// The region a Cert server advertises. Its UQosRegionManager reads -McpRegion= and otherwise answers "NONE", which
    /// never matches the Cert client's matchMakingRequest (REGION_s EQUAL NA). Core-Docs/Session-Plan.md §6 L1.
    /// </summary>
    public const string CertServerRegion = "-McpRegion=NA";

    /// <summary>
    /// The regions a server can advertise (<see cref="Backend.BackendRegion"/>): the client's Matchmaking Region list, the
    /// visible Datacenters of its DefaultEngine.ini (1.8.2: NA, EU, OCE; 1.9 and later add BR and ASIA). A player who
    /// picks one queues for its servers, and Core-Backend sends players whose region has no server to another region's
    /// (Core-Backend #121).
    /// </summary>
    public static IReadOnlyList<ServerRegion> ServerRegions { get; } =
    [
        new("NA", "North America"), new("EU", "Europe"), new("OCE", "Oceania"), new("BR", "Brazil"), new("ASIA", "Asia"),
    ];

    /// <summary>
    /// The build's server arguments with the hosted servers' region (the backend's first Server Region,
    /// <see cref="Backend.BackendRegion"/>) in place of the default <see cref="CertServerRegion"/>. A build whose arguments
    /// name another region keeps it (<see cref="OwnServerRegion"/>): that was set for the build by hand.
    /// </summary>
    public static string WithServerRegion(string arguments, string? region)
    {
        if (string.IsNullOrWhiteSpace(region) || OwnServerRegion(arguments) is not null)
        {
            return arguments;
        }

        var split = Split(arguments);
        var own = RegionSwitch(split);
        return string.Join(' ', split.Where(argument => argument != own).Append($"-McpRegion={region.Trim()}"));
    }

    /// <summary>The region a build's server arguments name by hand (an -McpRegion= other than <see cref="CertServerRegion"/>), else null.</summary>
    public static string? OwnServerRegion(string arguments) =>
        RegionSwitch(Split(arguments)) is { } own && !own.Equals(CertServerRegion, StringComparison.OrdinalIgnoreCase)
            ? own[(own.IndexOf('=') + 1)..]
            : null;

    private static string? RegionSwitch(IEnumerable<string> arguments) =>
        arguments.FirstOrDefault(argument => SwitchName(argument).Equals("-McpRegion", StringComparison.OrdinalIgnoreCase));

    /// <param name="Version">The Fortnite version players call it, for <see cref="SupportSummary"/>.</param>
    /// <param name="FormerNames">Names earlier launchers gave this build, which <see cref="CurrentName"/> renames.</param>
    /// <param name="BattleRoyale">Whether the build has Battle Royale, which some of its servers host.</param>
    /// <param name="Creative">Whether the build has Creative (7.00 on: Season 7's early access), which some of its servers are kept for.</param>
    private sealed record KnownBuild(int Changelist, string Version, string Name, BuildSupport Support, string[] FormerNames, bool BattleRoyale = false,
        bool Creative = false);

    /// <summary>Every known build, for the tests.</summary>
    internal static IEnumerable<int> Changelists => Builds.Select(build => build.Changelist);

    // Core-Docs/Tools/run_server.py and Backend-Evidence-3532353.md (launch line); DLL order from CoreV2 (redirect first).
    // Every known build uses Core's launch settings (WithCore). Oldest first, as Core supports them.
    private static readonly KnownBuild[] Builds =
    [
        new(Cert, "1.1", "Fortnite 1.1 (Cert CL-3532353)", BuildSupport.Full, ["Cert CL-3532353"]),
        new(Fortnite12, "1.2", "Fortnite 1.2 (CL-3541083)", BuildSupport.Full, []),
        new(Fortnite172, "1.7.2", "Fortnite 1.7.2 (CL-3700114)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite18, "1.8", "Fortnite 1.8 (CL-3724489)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite181, "1.8.1", "Fortnite 1.8.1 (CL-3729133)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite182, "1.8.2", "Fortnite 1.8.2 (CL-3741772)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite19, "1.9", "Fortnite 1.9 (CL-3757339)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite191, "1.9.1", "Fortnite 1.9.1 (CL-3775276)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite110, "1.10", "Fortnite 1.10 (CL-3790078)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite111, "1.11", "Fortnite 1.11 (CL-3807424)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite21, "2.1", "Fortnite 2.1 (CL-3825894)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite22, "2.2", "Fortnite 2.2 (CL-3841827)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite23, "2.3", "Fortnite 2.3 (CL-3847564)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite24, "2.4", "Fortnite 2.4 (CL-3858292)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite242, "2.4.2", "Fortnite 2.4.2 (CL-3870737)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite25, "2.5", "Fortnite 2.5 (CL-3889387)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite30, "3.0", "Fortnite 3.0 (CL-3901517)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite31, "3.1", "Fortnite 3.1 (CL-3915963)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite311, "3.1.1", "Fortnite 3.1.1 (CL-3917250)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite32, "3.2", "Fortnite 3.2 (CL-3935073)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite33, "3.3", "Fortnite 3.3 (CL-3942182)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite351, "3.5.1", "Fortnite 3.5.1 (CL-4000805)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite352, "3.5.2", "Fortnite 3.5.2 (CL-4008490)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite36, "3.6", "Fortnite 3.6 (CL-4019403)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite40, "4.0", "Fortnite 4.0 (CL-4039451)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite41, "4.1", "Fortnite 4.1 (CL-4053532)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite42, "4.2", "Fortnite 4.2 (CL-4072250)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite440, "4.4.0", "Fortnite 4.4.0 (CL-4117433)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite441, "4.4.1", "Fortnite 4.4.1 (CL-4127312)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite442, "4.4.2", "Fortnite 4.4.2 (CL-4132537)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite45, "4.5", "Fortnite 4.5 (CL-4159770)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite45Later, "4.5", "Fortnite 4.5 (CL-4166199)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite50, "5.0", "Fortnite 5.0 (CL-4204761)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite50Later, "5.0", "Fortnite 5.0 (CL-4214610)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite510Earlier, "5.10", "Fortnite 5.10 (CL-4225813)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite510, "5.10", "Fortnite 5.10 (CL-4240749)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite521, "5.21", "Fortnite 5.21 (CL-4288479)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite530, "5.30", "Fortnite 5.30 (CL-4305896)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite540, "5.40", "Fortnite 5.40 (CL-4352937)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite541, "5.41", "Fortnite 5.41 (CL-4363240)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite600Earlier, "6.00", "Fortnite 6.00 (CL-4395664)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite600, "6.00", "Fortnite 6.00 (CL-4402180)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite601Earlier, "6.01", "Fortnite 6.01 (CL-4417689)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite601, "6.01", "Fortnite 6.01 (CL-4424678)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite602Earlier, "6.02", "Fortnite 6.02 (CL-4442095)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite602, "6.02", "Fortnite 6.02 (CL-4461277)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite610Earliest, "6.10", "Fortnite 6.10 (CL-4464155)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite610Earlier, "6.10", "Fortnite 6.10 (CL-4476098)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite610, "6.10", "Fortnite 6.10 (CL-4480234)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite620, "6.20", "Fortnite 6.20 (CL-4497486)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite621, "6.21", "Fortnite 6.21 (CL-4526925)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite622, "6.22", "Fortnite 6.22 (CL-4543176)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite630, "6.30", "Fortnite 6.30 (CL-4573096)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite631, "6.31", "Fortnite 6.31 (CL-4573279)", BuildSupport.Full, [], BattleRoyale: true),
        new(Fortnite700, "7.00", "Fortnite 7.00 (CL-4629139)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite710, "7.10", "Fortnite 7.10 (CL-4667333)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite720, "7.20", "Fortnite 7.20 (CL-4727874)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite730, "7.30", "Fortnite 7.30 (CL-4834550)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite740, "7.40", "Fortnite 7.40 (CL-5046157)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite800, "8.00", "Fortnite 8.00 (CL-5203069)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite820, "8.20", "Fortnite 8.20 (CL-5625478)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite830, "8.30", "Fortnite 8.30 (CL-5793395)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite840, "8.40", "Fortnite 8.40 (CL-6005771)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite850, "8.50", "Fortnite 8.50 (CL-6058028)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite851, "8.51", "Fortnite 8.51 (CL-6165369)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite900, "9.00", "Fortnite 9.00 (CL-6337466)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite901, "9.01", "Fortnite 9.01 (CL-6428087)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite910Earlier, "9.10", "Fortnite 9.10 (CL-6573057)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite910, "9.10", "Fortnite 9.10 (CL-6639283)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite920, "9.20", "Fortnite 9.20 (CL-6822798)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite921, "9.21", "Fortnite 9.21 (CL-6922310)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite930, "9.30", "Fortnite 9.30 (CL-7095426)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite940, "9.40", "Fortnite 9.40 (CL-7315705)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite941, "9.41", "Fortnite 9.41 (CL-7609292)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1000Earlier, "10.00", "Fortnite 10.00 (CL-7658179)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1000, "10.00", "Fortnite 10.00 (CL-7704164)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1010, "10.10", "Fortnite 10.10 (CL-7955722)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1020, "10.20", "Fortnite 10.20 (CL-8456527)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1030, "10.30", "Fortnite 10.30 (CL-8569414)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1031, "10.31", "Fortnite 10.31 (CL-8723043)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1040, "10.40", "Fortnite 10.40 (CL-9380822)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1100Earlier, "11.00", "Fortnite 11.00 (CL-9562734)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1100, "11.00", "Fortnite 11.00 (CL-9603448)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1101, "11.01", "Fortnite 11.01 (CL-9728272)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1110, "11.10", "Fortnite 11.10 (CL-9901083)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1111, "11.11", "Fortnite 11.11 (CL-10082788)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1120, "11.20", "Fortnite 11.20 (CL-10297577)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1121, "11.21", "Fortnite 11.21 (CL-10481509)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1130, "11.30", "Fortnite 11.30 (CL-10708866)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1131, "11.31", "Fortnite 11.31 (CL-10800459)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1140, "11.40", "Fortnite 11.40 (CL-11039906)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1150, "11.50", "Fortnite 11.50 (CL-11265652)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1200, "12.00", "Fortnite 12.00 (CL-11556442)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1210, "12.10", "Fortnite 12.10 (CL-11883027)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1221, "12.21", "Fortnite 12.21 (CL-12353830)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1230Earlier, "12.30", "Fortnite 12.30 (CL-12493283)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1230, "12.30", "Fortnite 12.30 (CL-12624643)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1240, "12.40", "Fortnite 12.40 (CL-12837456)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1241, "12.41", "Fortnite 12.41 (CL-12905909)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1250, "12.50", "Fortnite 12.50 (CL-13137020)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1260, "12.60", "Fortnite 12.60 (CL-13315662)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1261, "12.61", "Fortnite 12.61 (CL-13498980)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1300, "13.00", "Fortnite 13.00 (CL-13649278)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1320, "13.20", "Fortnite 13.20 (CL-13777676)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1330, "13.30", "Fortnite 13.30 (CL-13884634)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1340, "13.40", "Fortnite 13.40 (CL-14113327)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1400, "14.00", "Fortnite 14.00 (CL-14211474)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1410, "14.10", "Fortnite 14.10 (CL-14312695)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1420, "14.20", "Fortnite 14.20 (CL-14354056)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1420FolderName, "14.20", "Fortnite 14.20 (CL-14384759)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1430, "14.30", "Fortnite 14.30 (CL-14456520)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1440, "14.40", "Fortnite 14.40 (CL-14550713)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1450, "14.50", "Fortnite 14.50 (CL-14643651)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1460, "14.60", "Fortnite 14.60 (CL-14786821)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1500, "15.00", "Fortnite 15.00 (CL-14835335)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1510Earlier, "15.10", "Fortnite 15.10 (CL-14937640)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1510, "15.10", "Fortnite 15.10 (CL-15014719)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1520, "15.20", "Fortnite 15.20 (CL-15070882)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1521, "15.21", "Fortnite 15.21 (CL-15083856)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1530, "15.30", "Fortnite 15.30 (CL-15341163)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1550, "15.50", "Fortnite 15.50 (CL-15526472)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1600, "16.00", "Fortnite 16.00 (CL-15685441)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1610, "16.10", "Fortnite 16.10 (CL-15913292)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1620, "16.20", "Fortnite 16.20 (CL-15987165)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1630, "16.30", "Fortnite 16.30 (CL-16163563)", BuildSupport.Full, [], BattleRoyale: true, Creative: true),
        new(Fortnite1640, "16.40", "Fortnite 16.40 (CL-16218553)", BuildSupport.InProgress, [], BattleRoyale: true, Creative: true),
    ];

    private static KnownBuild? Find(int changelist) => Array.Find(Builds, build => build.Changelist == changelist);

    /// <summary>
    /// Core's launch settings: what every known build gets, and what <see cref="AllowUnsupportedSetting"/> gives the
    /// others.
    /// </summary>
    private static BuildSettings WithCore(string name) => new()
    {
        Name = name,
        ClientArguments = ClientArguments,
        ServerArguments = ServerArguments + " " + CertServerRegion,
        UseHttpProxy = true,
        ClientDlls = [DllRole.Redirect, DllRole.Client],
        ServerDlls = [DllRole.Redirect, DllRole.Server],
    };

    /// <summary>An unsupported build as added while <see cref="AllowUnsupportedSetting"/> is off: every Core option off.</summary>
    private static BuildSettings WithoutCore(string name) => new()
    {
        Name = name,
        ClientArguments = ClientArguments,
        ServerArguments = ServerArguments,
    };

    /// <summary>A build Core supports fully or is working on: it plays and hosts without <see cref="AllowUnsupportedSetting"/>.</summary>
    public static bool IsKnown(int changelist) => Find(changelist) is not null;

    public static BuildSupport SupportOf(int changelist) => Find(changelist)?.Support ?? BuildSupport.Unsupported;

    /// <summary>How far Core supports the build players call <paramref name="version"/>, "15.20" or "1.7.2". Two builds with one version count as the better one.</summary>
    public static BuildSupport SupportOf(Version version) => Builds
        .Where(build => Version.Parse(build.Version) is var known && known.Major == version.Major && known.Minor == version.Minor && (version.Build < 0 || known.Build == version.Build))
        .Select(build => build.Support).DefaultIfEmpty(BuildSupport.Unsupported).MaxBy(support => support == BuildSupport.Full ? 2 : support == BuildSupport.InProgress ? 1 : 0);

    /// <summary>What the builds players call <paramref name="version"/> are named here: "4.5", and for 4.4 its "4.4.0", "4.4.1" and "4.4.2".</summary>
    public static IReadOnlyList<string> VersionsOf(Version version)
    {
        var known = Builds.Select(build => build.Version).Distinct().Where(name => Version.Parse(name) is var build && build.Major == version.Major && build.Minor == version.Minor && (version.Build < 0 || build.Build == version.Build)).ToList();
        return known.Find(name => Version.Parse(name) == version) is { } exact ? [exact] : known;
    }

    /// <summary>Every build Core knows, in Core's order.</summary>
    public static IEnumerable<(string Version, BuildSupport Support)> All => Builds.Select(build => (build.Version, build.Support));

    /// <summary>The newest build Core knows.</summary>
    public static Version Newest => Builds.Select(build => Version.Parse(build.Version)).Max()!;

    /// <summary>Whether Core hosts Battle Royale on this build (<see cref="ServerSettings.BattleRoyaleInstances"/>).</summary>
    public static bool HasBattleRoyale(int changelist) => Find(changelist)?.BattleRoyale ?? false;

    /// <summary>
    /// Whether the build has Creative (7.00 on, where it came in). Battle Royale's servers host its parties
    /// (<see cref="BattleRoyaleServerArguments"/>), and the Servers page says so (Core-Launcher #20); from 12.00 it can
    /// have servers of its own too (<see cref="Creative"/>).
    /// </summary>
    public static bool HasCreative(int changelist) => Find(changelist)?.Creative ?? false;

    /// <summary>
    /// How many servers the launcher keeps running for this build: Battle Royale's come on top of the others, and the
    /// playlist servers (The Combine's, Creative's, Party Royale's, the Battle Royale island's, the Zero Crisis Finale's) after them (<see cref="HostedPlaylistServers"/>).
    /// </summary>
    public static int ServerCount(ServerSettings servers, BuildSettings? build) =>
        servers.Instances + (build is not null && HasBattleRoyale(build.Changelist) ? servers.BattleRoyaleInstances : 0)
        + HostedPlaylistServers(servers, build).Count;

    /// <summary>
    /// The Combine (Playlist_Crucible_Solo, from 10.40) plays on a map of its own, Athena_Crucible, which Epic ran on servers
    /// of their own. CoreV2 (#809, 20856c99) makes a server started there with -CoreMap serve only that playlist and every
    /// other server exclude it, and Core-Backend (a9d9622) sends the playlist's tickets only to the server serving it, so
    /// its queue waits until such a server runs. The map and the playlist stay in the paks after 10.40 (11.00 CL-9603448's
    /// have Athena_Crucible, Athena_Crucible_Gameplay and Playlist_Crucible_Solo; Core-Launcher #26). From 14.60 (CL-14786821) the
    /// playlist is gone and the map still there: the game ends such a server as its session registers, "This server probably intends
    /// to host a playlist that does not exist" (Core-Launcher #37).
    /// </summary>
    public static readonly PlaylistServer TheCombine = new("The Combine", "Playlist_Crucible_Solo", "/Game/Athena/Maps/Crucible/Athena_Crucible?playlistId=997");

    /// <summary>
    /// Creative (Playlist_PlaygroundV2) from 12.00 (CL-11556442): Epic ran it on servers of its own started on
    /// Creative_NoApollo_Terrain, Creative's persistent map without the Battle Royale island, which the paks have from
    /// 12.00 (11.31's don't). A Battle Royale server streams the hub in on top of Apollo_Terrain's island (CoreV2 #1109).
    /// CoreV2 (74bb135a) makes a server started there serve only Creative; other servers keep taking Creative parties, and
    /// Core-Backend sends Creative's tickets to a server serving it first. Before 12.00, Creative stays on the Battle
    /// Royale servers (<see cref="HasCreative"/>).
    /// </summary>
    public static readonly PlaylistServer Creative = new("Creative", "Playlist_PlaygroundV2", "/Game/Creative/Maps/Creative_NoApollo_Terrain?playlist=Playlist_PlaygroundV2");

    /// <summary>
    /// Party Royale (Playlist_Papaya, PlaylistId 288, one team of 48) from 12.50 (CL-13137020): the playlist names no map of
    /// its own, and Epic ran it on servers started on Apollo_Papaya, the Party Royale island. CoreV2 (46d08eca) makes a
    /// server started there serve Playlist_Papaya, Playlist_PapayaSmall and Playlist_PapayaBig and every other server
    /// exclude them, and Core-Backend (db62b719) sends their tickets only to a server serving them, so without it their
    /// queue waits.
    /// </summary>
    public static readonly PlaylistServer PartyRoyale = new("Party Royale", "Playlist_Papaya", "/Game/Athena/Apollo/Maps/Special/Papaya/Apollo_Papaya?playlist=Playlist_Papaya");

    /// <summary>
    /// Creative with the whole Battle Royale map as one island (BRIsland_Mega, in the builds from 13.00, CL-13649278, on). Not
    /// something Epic ran. CoreV2 (7cca0fb17) makes a server started with this switch, on the build's Battle Royale map, serve
    /// only Playlist_PlaygroundV2, one player's island at a time, and load no other island. Players have the island only while
    /// Core-Backend's unreleasedIslands setting is on (a1aead5f). Its matchmaking knows both kinds by the playlist alone, so with
    /// <see cref="Creative"/>'s server running too it sends a party to whichever free one registered first.
    /// </summary>
    public static readonly PlaylistServer BattleRoyaleIsland = new("Battle Royale island", "Playlist_PlaygroundV2", null, "-CoreCreativeBattleRoyaleIsland");

    /// <summary>
    /// The Zero Crisis Finale (Playlist_Yogurt, up to 48 players, a team each), the story mission of Chapter 2 Season 6 (16.00 to 16.20 have its map and
    /// playlist, CL-15987165's paks looked at): a player's
    /// first launch plays it before the lobby, on a map of its own. CoreV2 makes a server started there serve only that playlist
    /// and every other server exclude it, and Core-Backend gives players the mission only while such a server runs: without
    /// one they go straight to the lobby.
    /// </summary>
    public static readonly PlaylistServer ZeroCrisisFinale = new("Zero Crisis Finale", "Playlist_Yogurt", "/Yogurt/Levels/Apollo_Terrain_Yogurt?playlist=Playlist_Yogurt");

    /// <summary>
    /// The playlists this build plays on servers of their own: <see cref="TheCombine"/> from 10.40 to 14.50, <see cref="Creative"/>
    /// on 12.00 and later, <see cref="PartyRoyale"/> on 12.50 and later, <see cref="BattleRoyaleIsland"/> on 13.00 and later,
    /// <see cref="ZeroCrisisFinale"/> on every 16.x. Empty for an unsupported build.
    /// </summary>
    public static IReadOnlyList<PlaylistServer> PlaylistServersOf(int changelist) =>
        Find(changelist) is not { BattleRoyale: true } build ? []
        : [.. changelist is >= Fortnite1040 and < Fortnite1460 ? [TheCombine] : Array.Empty<PlaylistServer>(),
           .. build.Creative && changelist >= Fortnite1200 ? [Creative] : Array.Empty<PlaylistServer>(),
           .. changelist >= Fortnite1250 ? [PartyRoyale] : Array.Empty<PlaylistServer>(),
           .. build.Creative && changelist >= Fortnite1300 ? [BattleRoyaleIsland] : Array.Empty<PlaylistServer>(),
           .. build.Version.StartsWith("16.", StringComparison.Ordinal) ? [ZeroCrisisFinale] : Array.Empty<PlaylistServer>()];

    /// <summary>
    /// The <see cref="PlaylistServersOf"/> servers the launcher runs for <paramref name="build"/>: each one whose switch is on
    /// (<see cref="ServerSettings.HostTheCombine"/>, <see cref="ServerSettings.HostCreative"/>, <see cref="ServerSettings.HostPartyRoyale"/>,
    /// <see cref="ServerSettings.HostBattleRoyaleIsland"/>, <see cref="ServerSettings.HostZeroCrisisFinale"/>).
    /// </summary>
    public static IReadOnlyList<PlaylistServer> HostedPlaylistServers(ServerSettings servers, BuildSettings? build) =>
        build is null ? []
        : [.. PlaylistServersOf(build.Changelist).Where(playlist =>
            (playlist == TheCombine && servers.HostTheCombine) || (playlist == Creative && servers.HostCreative)
            || (playlist == PartyRoyale && servers.HostPartyRoyale) || (playlist == BattleRoyaleIsland && servers.HostBattleRoyaleIsland)
            || (playlist == ZeroCrisisFinale && servers.HostZeroCrisisFinale))];

    /// <summary>The known build's name ("Fortnite 1.2 (CL-3541083)"), or null for an unsupported changelist.</summary>
    public static string? NameOf(int changelist) => Find(changelist)?.Name;

    /// <summary>The Fortnite version players call the known build ("1.1", "6.30"), or null for an unsupported changelist.</summary>
    public static string? VersionOf(int changelist) => Find(changelist)?.Version;

    /// <summary>"Fortnite 1.1 to 1.7.2" (the fully supported builds, for messages).</summary>
    public static string SupportedNames => Versions(BuildSupport.Full);

    /// <summary>"Fortnite 1.8", "Fortnite 13.00 and 13.20" or "Fortnite 13.00 to 13.30" (the builds whose support is in progress, for messages), or "" when none is.</summary>
    public static string InProgressNames => Versions(BuildSupport.InProgress);

    /// <summary>"Fortnite 1.1 to 1.7.2, and support for Fortnite 1.8 is in progress".</summary>
    public static string SupportSummary =>
        InProgressNames.Length == 0 ? SupportedNames : $"{SupportedNames}, and support for {InProgressNames} is in progress";

    /// <summary>
    /// The builds with this support as ranges of versions, so the messages stay short however many there are: one for each
    /// run of builds in Core's order ("Fortnite 1.1 to 14.00 and 14.20" while 14.10 is in progress). Two versions are
    /// named one by one: "to" would suggest there are builds between them.
    /// </summary>
    private static string Versions(BuildSupport support)
    {
        var runs = new List<List<string>>();
        BuildSupport? previous = null;
        foreach (var build in Builds)
        {
            if (build.Support == support)
            {
                if (previous != support)
                {
                    runs.Add([]);
                }
                if (!runs[^1].Contains(build.Version))
                {
                    runs[^1].Add(build.Version);
                }
            }
            previous = build.Support;
        }
        var names = runs.SelectMany(run => run.Count > 2 ? [$"{run[0]} to {run[^1]}"] : run).ToArray();
        return names.Length switch
        {
            0 => "",
            1 => $"Fortnite {names[0]}",
            _ => $"Fortnite {string.Join(", ", names[..^1])} and {names[^1]}",
        };
    }

    /// <summary>
    /// Whether Core can run this build as set up: it is a known build, or it has the Core DLLs (by hand, or from
    /// <see cref="AllowUnsupportedSetting"/>). An unsupported build left as added would start the client against Epic's
    /// own services and "servers" without Core.dll.
    /// </summary>
    public static bool CanPlay(BuildSettings build) => build.UseHttpProxy || build.ClientDlls.Contains(DllRole.Redirect);

    public static bool CanHost(BuildSettings build) => build.ServerDlls.Contains(DllRole.Server);

    /// <summary>Why the build can't play or host (<see cref="CanPlay"/>, <see cref="CanHost"/>).</summary>
    public static string NotSupported(BuildSettings build, bool allowUnsupported) =>
        IsKnown(build.Changelist) || allowUnsupported
            ? $"{build.Name} has the Core DLLs turned off (Settings → Builds)"
            : NotSupportedYet(build.Name);

    /// <summary>The message for an unsupported build while <see cref="AllowUnsupportedSetting"/> is off.</summary>
    private static string NotSupportedYet(string name) =>
        $"Core doesn't support {name} yet. It supports {SupportSummary}. Turn on {AllowUnsupportedSetting} in Settings → Builds to try it.";

    /// <summary>The warning for an unsupported build while <see cref="AllowUnsupportedSetting"/> is on.</summary>
    public static string UnsupportedWarning(string name) =>
        $"{name} isn't supported and may not work: Core is only tested on {SupportSummary}.";

    /// <summary>The note for a build whose support is in progress (<see cref="BuildSupport.InProgress"/>).</summary>
    public static string InProgressWarning(int changelist) =>
        $"Core's support for {NameOf(changelist) ?? $"CL-{changelist}"} is in progress: some things may not work yet.";

    /// <summary>What a game's log starts with about its build: null for a fully supported one.</summary>
    public static string? SupportWarning(BuildSettings build) => SupportOf(build.Changelist) switch
    {
        BuildSupport.Full => null,
        BuildSupport.InProgress => InProgressWarning(build.Changelist),
        _ => UnsupportedWarning(build.Name),
    };

    /// <summary>
    /// What the player is told when the backend in use doesn't know this build yet, or null. Core-Backend says which build is
    /// its newest since 14.50; one that doesn't say is older. The game still logs in (an older backend answers it as its
    /// season's latest build), so Play isn't blocked.
    /// </summary>
    public static string? OlderBackend(BuildSettings build, RemoteBackendStatus? backend, bool friends) =>
        backend is not { Reachable: true } || build.Changelist < Fortnite1450 || !IsKnown(build.Changelist) || backend.NewestBuild >= build.Changelist ? null
        : friends ? $"This backend is older than Core's support for {build.Name}: its shop, challenges and events may be wrong. Ask your friend to update Core-Backend."
        : $"Your Core-Backend is older than Core's support for {build.Name}: its shop, challenges and events may be wrong. Update Core-Backend.";

    /// <summary>
    /// Whether this copy of the build came without Save the World, whose content is pakchunk11 from 13.00 on (12.x and
    /// older are not checked). Its server starts and the mission select screen opens, but no mission's map loads
    /// (Core-Backend #585). CoreV2 looks for the same files (FPakPlatformFile::MountUnrequestedPaks).
    /// The first of a split chunk's paks has no _s number, so pakchunk11_s1 alone is half of it: one shared 14.30 has only
    /// that one, and in another pakchunk11-WindowsClient.pak is cut short, so it counts only with its footer. From 14.40 on
    /// the content is in the container beside it (<see cref="IoStore"/>).
    /// </summary>
    public static bool LacksSaveTheWorld(BuildSettings build)
    {
        var paks = ServerAssets.PaksFolder(build.Path);
        if (!ChecksSaveTheWorld(build) || !Directory.Exists(paks))
        {
            return false;
        }

        try
        {
            return !Directory.EnumerateFiles(paks, "pakchunk11*.pak", SearchOption.AllDirectories)
                .Any(path => Path.GetFileName(path)["pakchunk11".Length] is '-' && !IsCutShort(path) && (!UsesIoStore(build) || IoStore.Problem(path) is null));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether a copy or download of the pak stopped early: it has no footer. One that can't be read counts as whole.</summary>
    internal static bool IsCutShort(string pak)
    {
        try
        {
            using var file = new FileStream(pak, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return PakFile.Read(file) is null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether the build's packages are in IoStore containers beside its paks (<see cref="IoStore"/>).</summary>
    internal static bool UsesIoStore(BuildSettings build) => build.Changelist >= Fortnite1440 && IsKnown(build.Changelist);

    /// <summary>Whether <see cref="LacksSaveTheWorld"/> looks at this build's pakchunk11.</summary>
    internal static bool ChecksSaveTheWorld(BuildSettings build) => build.Changelist >= Fortnite1300 && IsKnown(build.Changelist);

    /// <summary>
    /// The line in the log of a Save the World server on <see cref="LacksSaveTheWorld"/>. Nothing else says it: the server
    /// starts anyway, and no other mode needs these files.
    /// </summary>
    public static string SaveTheWorldMissing(BuildSettings build) => $"Save the World's missions aren't in this copy of {build.Name}.";

    public static BuildSettings Create(string folder, BuildVersion version, bool allowUnsupported)
    {
        BuildSettings build;
        if (Find(version.Changelist) is { } known)
        {
            build = WithCore(known.Name);
        }
        else
        {
            var name = version.Changelist == 0 ? "Fortnite build"
                : version.ShortName.Length > 0 ? $"Fortnite {version.ShortName} CL-{version.Changelist}"
                : $"Fortnite CL-{version.Changelist}";
            build = allowUnsupported ? WithCore(name) : WithoutCore(name);
            build.CoreDefaultsAdded = allowUnsupported;
        }

        build.Path = folder;
        build.Changelist = version.Changelist;
        return build;
    }

    /// <summary>
    /// The settings' build for a folder the player picked, made the selected one: the build saved with that folder; else the
    /// one of the same name whose own copy is gone, which moves to it; else a new one, named apart ("14.20 (2)") from another
    /// copy of the same version.
    /// </summary>
    public static BuildSettings Use(LauncherSettings settings, DetectedBuild detected)
    {
        var build = settings.Builds.FirstOrDefault(existing => string.Equals(existing.Path, detected.Folder, StringComparison.OrdinalIgnoreCase));
        if (build is null)
        {
            var created = Create(detected.Folder, detected.Version, settings.AllowUnsupportedBuilds);
            var name = created.Name;
            build = settings.Builds.FirstOrDefault(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase) && !File.Exists(existing.ExecutablePath));
            if (build is not null)
            {
                build.Path = detected.Folder;
            }
            else
            {
                build = created;
                for (var copy = 2; settings.Builds.Any(existing => string.Equals(existing.Name, build.Name, StringComparison.OrdinalIgnoreCase)); ++copy)
                {
                    build.Name = $"{name} ({copy})";
                }

                settings.Builds.Add(build);
            }
        }

        settings.SelectedBuild = build.Name;
        return build;
    }

    /// <summary>
    /// Makes a saved build of a known changelist that was added while Core didn't know it the known build. It keeps its
    /// name, path and options, but is no longer marked as given Core's defaults by <see cref="AllowUnsupportedSetting"/>
    /// (so turning that off leaves it alone); one that still has every Core option off, as it was added with the switch
    /// off, gets Core's; and its servers get <see cref="CertServerRegion"/> unless they set a region.
    /// </summary>
    public static void MakeKnown(BuildSettings build)
    {
        if (Find(build.Changelist) is not { } known)
        {
            return;
        }

        var core = WithCore(known.Name);
        build.CoreDefaultsAdded = false;
        if (HasCoreOff(build))
        {
            build.UseHttpProxy = core.UseHttpProxy;
            build.ClientDlls = core.ClientDlls;
            build.ServerDlls = core.ServerDlls;
        }

        build.ServerArguments = WithArguments(build.ServerArguments, CertServerRegion);
    }

    /// <summary>
    /// The known build's name for a build saved under a name an earlier launcher made up for it: a former known name
    /// ("Cert CL-3532353") or an unsupported build's ("Fortnite Cert CL-3541083"), keeping Add build's " (2)". Null for
    /// a name set by hand, a current name, or an unsupported changelist.
    /// </summary>
    public static string? CurrentName(string name, int changelist)
    {
        if (Find(changelist) is not { } known)
        {
            return null;
        }

        var match = CopySuffix().Match(name);
        var baseName = match.Groups["name"].Value;
        var generated = known.FormerNames.Contains(baseName, StringComparer.OrdinalIgnoreCase)
            || Regex.IsMatch(baseName, $@"^Fortnite (?:\S+ )?CL-{changelist}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return generated ? known.Name + match.Groups["copy"].Value : null;
    }

    /// <summary>Whether every Core option (-httpproxy and the DLLs) is off, as for an unsupported build when it was added.</summary>
    public static bool HasCoreOff(BuildSettings build) => !build.UseHttpProxy && build.ClientDlls.Count == 0 && build.ServerDlls.Count == 0;

    /// <summary>
    /// Turns <see cref="LauncherSettings.AllowUnsupportedBuilds"/> on or off. On, every unsupported build that still has
    /// every Core option off gets Core's defaults; off, the ones that got them that way and still have them unchanged go
    /// back to how they were. Known builds (supported or in progress) and builds set up by hand are left alone. Returns
    /// the builds it changed.
    /// </summary>
    public static IReadOnlyList<BuildSettings> SetAllowUnsupported(LauncherSettings settings, bool allow)
    {
        settings.AllowUnsupportedBuilds = allow;
        var changed = new List<BuildSettings>();
        foreach (var build in settings.Builds.Where(build => !IsKnown(build.Changelist)))
        {
            if (allow && HasCoreOff(build))
            {
                var core = WithCore(build.Name);
                build.UseHttpProxy = core.UseHttpProxy;
                build.ClientDlls = core.ClientDlls;
                build.ServerDlls = core.ServerDlls;
                build.ClientArguments = WithArguments(build.ClientArguments, core.ClientArguments);
                build.ServerArguments = WithArguments(build.ServerArguments, core.ServerArguments);
                build.CoreDefaultsAdded = true;
                changed.Add(build);
            }
            else if (!allow && build.CoreDefaultsAdded)
            {
                build.CoreDefaultsAdded = false;
                if (HasCoreDefaults(build))
                {
                    var core = WithCore(build.Name);
                    var without = WithoutCore(build.Name);
                    build.UseHttpProxy = false;
                    build.ClientDlls = [];
                    build.ServerDlls = [];
                    build.ClientArguments = WithoutArguments(build.ClientArguments, core.ClientArguments, without.ClientArguments);
                    build.ServerArguments = WithoutArguments(build.ServerArguments, core.ServerArguments, without.ServerArguments);
                    changed.Add(build);
                }
            }
        }

        return changed;
    }

    private static bool HasCoreDefaults(BuildSettings build)
    {
        var core = WithCore(build.Name);
        return build.UseHttpProxy == core.UseHttpProxy
            && build.ClientDlls.SequenceEqual(core.ClientDlls)
            && build.ServerDlls.SequenceEqual(core.ServerDlls)
            && Split(core.ClientArguments).All(Split(build.ClientArguments).Contains)
            && Split(core.ServerArguments).All(Split(build.ServerArguments).Contains);
    }

    /// <summary>Adds each of <paramref name="defaults"/> the arguments don't already set (a -Name=value counts as set whatever its value).</summary>
    private static string WithArguments(string arguments, string defaults)
    {
        var present = Split(arguments).Select(SwitchName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Join(' ', Split(arguments).Concat(Split(defaults).Where(argument => !present.Contains(SwitchName(argument)))));
    }

    /// <summary>Removes the arguments <paramref name="core"/> adds over <paramref name="without"/>.</summary>
    private static string WithoutArguments(string arguments, string core, string without)
    {
        var added = Split(core).Except(Split(without), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return string.Join(' ', Split(arguments).Where(argument => !added.Contains(argument)));
    }

    private static string[] Split(string arguments) => arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string SwitchName(string argument) => argument.Split('=', 2)[0];

    /// <summary>A build name and the " (2)" Add build gives a second build of the same name.</summary>
    [GeneratedRegex(@"^(?<name>.*?)(?<copy> \(\d+\))?$", RegexOptions.CultureInvariant)]
    private static partial Regex CopySuffix();
}

/// <summary>A playlist played on a map of its own, by a Battle Royale server started on <see cref="MapUrl"/> (-CoreMap), or on the build's own with <see cref="ServerSwitch"/>.</summary>
public sealed record PlaylistServer(string Name, string Playlist, string? MapUrl, string? ServerSwitch = null);
