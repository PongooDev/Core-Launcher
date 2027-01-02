# Core-Launcher

**Core-Launcher** is one app for playing and hosting with [Core V2](https://github.com/PongooDev/CoreV2). It installs and starts [Core-Backend](https://github.com/PongooDev/Core-Backend), starts the game with Core's client and redirect DLLs, and hosts game servers for you, always keeping 2 server instances running so a free one is ready.

This repository does NOT include Fortnite game files. Core-Backend, a Node.js runtime for it, and the Core DLLs are downloaded by the launcher.

> Core-Launcher is an independent community project. It is not affiliated with, endorsed by, or supported by Epic Games.
>
> Portions of the materials used are trademarks and/or copyrighted works of Epic Games, Inc. All rights reserved by Epic. This material is not official and is not endorsed by Epic. The Fortnite music and pictures in `src/Core.Launcher/Assets/Fortnite` are Epic's and are not covered by this repository's license.

[Download](https://github.com/PongooDev/Core-Launcher/releases/latest) · [Join the Core Discord](https://discord.gg/coreuni) · [Core V2](https://github.com/PongooDev/CoreV2) · [Core-Backend](https://github.com/PongooDev/Core-Backend) · [Report an issue](https://github.com/PongooDev/Core-Launcher/issues)

## Version support

| Status | Fortnite versions |
| --- | --- |
| Supported ✅ | 1.1 – 16.30 |
| In progress 🚧 | 16.40 |

Core moves forward one build at a time and skips builds nobody has a copy of, so the supported builds are always one range: every build from the first version to the last one listed. Fortnite 3.4, 4.3 and 12.20 are not supported: nobody has a copy of them, so the range skips them. Fortnite 15.40 is skipped too. The build Core V2 is being developed on ([Version support](https://github.com/PongooDev/CoreV2#version-support)) is added here as **in progress** once Core runs on it.

<details>
<summary>Every build by changelist</summary>

| Fortnite version | Build | Status |
| --- | --- | --- |
| 1.1 | Cert CL-3532353 (UE 4.16) | Supported ✅ |
| 1.2 | Release-Cert CL-3541083 (UE 4.16) | Supported ✅ |
| 1.7.2 | Release-Cert CL-3700114 (UE 4.16) | Supported ✅ |
| 1.8 | Release-Live CL-3724489 (UE 4.16) | Supported ✅ |
| 1.8.1 | Release-Cert CL-3729133 (UE 4.16) | Supported ✅ |
| 1.8.2 | Release-Cert CL-3741772 (UE 4.16) | Supported ✅ |
| 1.9 | Release-Live CL-3757339 (UE 4.16) | Supported ✅ |
| 1.9.1 | Release-Cert CL-3775276 (UE 4.16) | Supported ✅ |
| 1.10 | Release-Cert CL-3790078 (UE 4.19) | Supported ✅ |
| 1.11 | Release-Cert CL-3807424 (UE 4.19) | Supported ✅ |
| 2.1 | Release-Cert CL-3825894 (UE 4.19) | Supported ✅ |
| 2.2 | Release-Cert CL-3841827 (UE 4.19) | Supported ✅ |
| 2.3 | Release-Cert CL-3847564 (UE 4.19) | Supported ✅ |
| 2.4 | Release-Cert CL-3858292 (UE 4.19) | Supported ✅ |
| 2.4.2 | Release-Next CL-3870737 (UE 4.19) | Supported ✅ |
| 2.5 | Release-2.5 CL-3889387 (UE 4.20) | Supported ✅ |
| 3.0 | Release-3.0.0 CL-3901517 (UE 4.20) | Supported ✅ |
| 3.1 | Release-3.1 CL-3915963 (UE 4.20) | Supported ✅ |
| 3.1.1 | Release-3.1 CL-3917250 (UE 4.20) | Supported ✅ |
| 3.2 | Release-3.2 CL-3935073 (UE 4.20) | Supported ✅ |
| 3.3 | Release-3.3 CL-3942182 (UE 4.20) | Supported ✅ |
| 3.5.1 | Release-3.5 CL-4000805 (UE 4.20) | Supported ✅ |
| 3.5.2 | Release-3.5 CL-4008490 (UE 4.20) | Supported ✅ |
| 3.6 | Release-3.6 CL-4019403 (UE 4.20) | Supported ✅ |
| 4.0 | Release-4.0 CL-4039451 (UE 4.20) | Supported ✅ |
| 4.1 | Release-4.1 CL-4053532 (UE 4.20) | Supported ✅ |
| 4.2 | Release-4.2 CL-4072250 (UE 4.20) | Supported ✅ |
| 4.4.0 | Release-4.4 CL-4117433 (UE 4.20) | Supported ✅ |
| 4.4.1 | Release-4.4 CL-4127312 (UE 4.20) | Supported ✅ |
| 4.4.2 | Release-4.4.x CL-4132537 (UE 4.20) | Supported ✅ |
| 4.5 | Release-4.5 CL-4159770 (UE 4.20) | Supported ✅ |
| 4.5 | Release-4.5 CL-4166199 (UE 4.20) | Supported ✅ |
| 5.0 | Release-5.0 CL-4204761 (UE 4.21) | Supported ✅ |
| 5.0 | Release-5.0 CL-4214610 (UE 4.21) | Supported ✅ |
| 5.10 | Release-5.10 CL-4225813 (UE 4.21) | Supported ✅ |
| 5.10 | Release-5.10 CL-4240749 (UE 4.21) | Supported ✅ |
| 5.21 | Release-5.21 CL-4288479 (UE 4.21) | Supported ✅ |
| 5.30 | Release-5.30 CL-4305896 (UE 4.21) | Supported ✅ |
| 5.40 | Release-5.40 CL-4352937 (UE 4.21) | Supported ✅ |
| 5.41 | Release-5.41 CL-4363240 (UE 4.21) | Supported ✅ |
| 6.00 | Release-6.00 CL-4395664 (UE 4.21) | Supported ✅ |
| 6.00 | Release-6.00 CL-4402180 (UE 4.21) | Supported ✅ |
| 6.01 | Release-6.01 CL-4417689 (UE 4.21) | Supported ✅ |
| 6.01 | Release-6.01 CL-4424678 (UE 4.21) | Supported ✅ |
| 6.02 | Release-6.02 CL-4442095 (UE 4.21) | Supported ✅ |
| 6.02 | Release-6.02 CL-4461277 (UE 4.21) | Supported ✅ |
| 6.10 | Release-6.10 CL-4464155 (UE 4.21) | Supported ✅ |
| 6.10 | Release-6.10 CL-4476098 (UE 4.21) | Supported ✅ |
| 6.10 | Release-6.10 CL-4480234 (UE 4.21) | Supported ✅ |
| 6.20 | Release-6.20 CL-4497486 (UE 4.21) | Supported ✅ |
| 6.21 | Release-6.21 CL-4526925 (UE 4.21) | Supported ✅ |
| 6.22 | Release-6.22 CL-4543176 (UE 4.21) | Supported ✅ |
| 6.30 | Release-6.30 CL-4573096 (UE 4.21) | Supported ✅ |
| 6.31 | Release-6.31 CL-4573279 (UE 4.21) | Supported ✅ |
| 7.00 | Release-7.00 CL-4629139 (UE 4.22) | Supported ✅ |
| 7.10 | Release-7.10 CL-4667333 (UE 4.22) | Supported ✅ |
| 7.20 | Release-7.20 CL-4727874 (UE 4.22) | Supported ✅ |
| 7.30 | Release-7.30 CL-4834550 (UE 4.22) | Supported ✅ |
| 7.40 | Release-7.40 CL-5046157 (UE 4.22) | Supported ✅ |
| 8.00 | Release-8.00 CL-5203069 (UE 4.22) | Supported ✅ |
| 8.20 | Release-8.20 CL-5625478 (UE 4.22) | Supported ✅ |
| 8.30 | Release-8.30 CL-5793395 (UE 4.23) | Supported ✅ |
| 8.40 | Release-8.40 CL-6005771 (UE 4.23) | Supported ✅ |
| 8.50 | Release-8.50 CL-6058028 (UE 4.23) | Supported ✅ |
| 8.51 | Release-8.51 CL-6165369 (UE 4.23) | Supported ✅ |
| 9.00 | Release-9.00 CL-6337466 (UE 4.23) | Supported ✅ |
| 9.01 | Release-9.01 CL-6428087 (UE 4.23) | Supported ✅ |
| 9.10 | Release-9.10 CL-6573057 (UE 4.23) | Supported ✅ |
| 9.10 | Release-9.10 CL-6639283 (UE 4.23) | Supported ✅ |
| 9.20 | Release-9.20 CL-6822798 (UE 4.23) | Supported ✅ |
| 9.21 | Release-9.21 CL-6922310 (UE 4.23) | Supported ✅ |
| 9.30 | Release-9.30 CL-7095426 (UE 4.23) | Supported ✅ |
| 9.40 | Release-9.40 CL-7315705 (UE 4.23) | Supported ✅ |
| 9.41 | Release-9.41 CL-7609292 (UE 4.23) | Supported ✅ |
| 10.00 | Release-10.00 CL-7658179 (UE 4.23) | Supported ✅ |
| 10.00 | Release-10.00 CL-7704164 (UE 4.23) | Supported ✅ |
| 10.10 | Release-10.10 CL-7955722 (UE 4.23) | Supported ✅ |
| 10.20 | Release-10.20 CL-8456527 (UE 4.23) | Supported ✅ |
| 10.30 | Release-10.30 CL-8569414 (UE 4.23) | Supported ✅ |
| 10.31 | Release-10.31 CL-8723043 (UE 4.23) | Supported ✅ |
| 10.40 | Release-10.40 CL-9380822 (UE 4.23) | Supported ✅ |
| 11.00 | Release-11.00 CL-9562734 (UE 4.24) | Supported ✅ |
| 11.00 | Release-11.00 CL-9603448 (UE 4.24) | Supported ✅ |
| 11.01 | Release-11.01 CL-9728272 (UE 4.24) | Supported ✅ |
| 11.10 | Release-11.10 CL-9901083 (UE 4.24) | Supported ✅ |
| 11.11 | Release-11.11 CL-10082788 (UE 4.24) | Supported ✅ |
| 11.20 | Release-11.20 CL-10297577 (UE 4.24) | Supported ✅ |
| 11.21 | Release-11.21 CL-10481509 (UE 4.24) | Supported ✅ |
| 11.30 | Release-11.30 CL-10708866 (UE 4.24) | Supported ✅ |
| 11.31 | Release-11.31 CL-10800459 (UE 4.24) | Supported ✅ |
| 11.40 | Release-11.40 CL-11039906 (UE 4.24) | Supported ✅ |
| 11.50 | Release-11.50 CL-11265652 (UE 4.24) | Supported ✅ |
| 12.00 | Release-12.00 CL-11556442 (UE 4.24) | Supported ✅ |
| 12.10 | Release-12.10 CL-11883027 (UE 4.24) | Supported ✅ |
| 12.21 | Release-12.21 CL-12353830 (UE 4.25) | Supported ✅ |
| 12.30 | Release-12.30 CL-12493283 (UE 4.25) | Supported ✅ |
| 12.30 | Release-12.30 CL-12624643 (UE 4.25) | Supported ✅ |
| 12.40 | Release-12.40 CL-12837456 (UE 4.25) | Supported ✅ |
| 12.41 | Release-12.41 CL-12905909 (UE 4.25) | Supported ✅ |
| 12.50 | Release-12.50 CL-13137020 (UE 4.25) | Supported ✅ |
| 12.60 | Release-12.60 CL-13315662 (UE 4.25) | Supported ✅ |
| 12.61 | Release-12.61 CL-13498980 (UE 4.25) | Supported ✅ |
| 13.00 | Release-13.00 CL-13649278 (UE 4.26) | Supported ✅ |
| 13.20 | Release-13.20 CL-13777676 (UE 4.26) | Supported ✅ |
| 13.30 | Release-13.30 CL-13884634 (UE 4.26) | Supported ✅ |
| 13.40 | Release-13.40 CL-14113327 (UE 4.26) | Supported ✅ |
| 14.00 | Release-14.00 CL-14211474 (UE 4.26) | Supported ✅ |
| 14.10 | Release-14.10 CL-14312695 (UE 4.26) | Supported ✅ |
| 14.20 | Release-14.20 CL-14354056 (UE 4.26) | Supported ✅ |
| 14.30 | Release-14.30 CL-14456520 (UE 4.26) | Supported ✅ |
| 14.40 | Release-14.40 CL-14550713 (UE 4.26) | Supported ✅ |
| 14.50 | Release-14.50 CL-14643651 (UE 4.26) | Supported ✅ |
| 14.60 | Release-14.60 CL-14786821 (UE 4.26) | Supported ✅ |
| 15.00 | Release-15.00 CL-14835335 (UE 4.26) | Supported ✅ |
| 15.10 | Release-15.10 CL-14937640 (UE 4.26) | Supported ✅ |
| 15.10 | Release-15.10 CL-15014719 (UE 4.26) | Supported ✅ |
| 15.20 | Release-15.20 CL-15070882 (UE 4.26) | Supported ✅ |
| 15.21 | Release-15.21 CL-15083856 (UE 4.26) | Supported ✅ |
| 15.30 | Release-15.30 CL-15341163 (UE 4.26) | Supported ✅ |
| 15.50 | Release-15.50 CL-15526472 (UE 4.26) | Supported ✅ |
| 16.00 | Release-16.00 CL-15685441 (UE 4.26) | Supported ✅ |
| 16.10 | Release-16.10 CL-15913292 (UE 4.26) | Supported ✅ |
| 16.20 | Release-16.20 CL-15987165 (UE 4.26) | Supported ✅ |
| 16.30 | Release-16.30 CL-16163563 (UE 4.26) | Supported ✅ |
| 16.40 | Release-16.40 CL-16218553 (UE 4.26) | In progress 🚧 |

</details>

**Supported** builds are the ones Core is tested on. **In progress** builds play and host the same way (same Core DLLs, `-httpproxy` and server arguments), without any switch, but Core's support for them isn't finished, so some things may not work yet: Home shows "support in progress" next to the build, and each client and server log starts with a note saying so.

Other builds are turned away unless you turn on **Allow unsupported builds** (Settings → Builds): they then get the same Core DLLs, `-httpproxy` and server arguments as 1.1 and can play and host, but Core is only tested on the builds above, so they may not work.

## Contents

- [Getting started](#getting-started)
- [Play with friends](#play-with-friends)
- [Sharing Creative islands](#sharing-creative-islands)
- [What it does](#what-it-does)
- [Updates](#updates)
- [Settings](#settings)
- [Corey, themes and music](#corey-themes-and-music)
- [Your own paks](#your-own-paks)
- [Logs](#logs)
- [For developers](#for-developers)
- [Contributing](#contributing)
- [License](#license)

## Getting started

### Requirements
- Windows 10 or Windows 11, x64
- A Fortnite build Core supports

### Setup
1. Download `CoreLauncher.exe` from the [latest release](https://github.com/PongooDev/Core-Launcher/releases/latest) and run it. Windows may warn that it is from an unknown publisher (the exe isn't code-signed): choose **More info → Run anyway**.
2. Enter a player name and pick your Fortnite build folder (the one with `Engine` and `FortniteGame`).
3. Under **Where you play**, keep **Run my own backend**, or pick **Connect to a friend's backend** and enter its address (see [Play with friends](#play-with-friends)): the launcher checks that it answers, and then installs and runs no backend of its own.
4. Press **Install**. The launcher downloads Node.js and Core-Backend (only for your own backend) and the Core DLLs, then **Continue**.
5. Press **Play**.

Once a game is running, the **+** beside the backend on Home starts one more with a username you choose (same build and DLLs, its own login and log). The running games are listed above it.

The sidebar's **Admin panel** opens Core-Backend's admin panel in your browser (while the backend is running).

To let someone else help run it, set a password under **Settings** → **Backend** → **Remote admin panel** and turn it on (remote access
has to be on too). They open `<your address>:5595/admin` in a browser, or press
**Admin panel** in their own launcher while it plays on your backend, and sign in. A role decides what they may change, and none reaches
your files, connections, players' passwords or cheats, or starts a server.

**Home** has cards of the builds you played last: a click picks one. It says in one line whether you can play, and when something is wrong it offers the fix (for example "Use the running backend" when another program has the backend's port). **Servers** shows each hosted server and lets you change how many run, **Islands** exports and imports your Creative islands ([Sharing Creative islands](#sharing-creative-islands)), **Move profile** takes your progress and items between a friend's backend and yours ([Moving your profile](#moving-your-profile)), **Logs** has every log with Copy, Open logs folder, Wrap lines and Jump to newest, and **Settings** holds the rest, with **Copy diagnostics** and **Report a bug** on About. The window reopens at the size and maximized state it was closed at.

Everything goes in `%LOCALAPPDATA%\Core-Launcher`; nothing is installed system-wide.

## Play with friends

One of you hosts: their launcher runs Core-Backend and the gameservers as usual. Everyone else joins the host's
backend instead of running their own.

**The host:**

1. Open the **Admin panel** (sidebar) → **Friends** and press **Turn on remote access**. Core-Backend only accepts
   connections from your own PC until you do. Once your backend says remote access is on, the launcher offers to open
   Windows Firewall for it (see below); allow Node.js through Windows Firewall too if Windows asks.
2. For friends on the internet, forward these ports on your router to your PC (same numbers on both sides):
   TCP `5595` (the backend), UDP `7777` and up (one game port per server) and UDP `15000` and up (one beacon port per
   server). The Friends page and the Servers page list the exact ports your running servers use. Friends on your network or on a VPN
   (Tailscale, ZeroTier, Hamachi, Radmin) need no forwarding.
3. Give your friends your address: your public IP for the internet, or the network/VPN address the Friends page shows,
   e.g. `203.0.113.7` (add `:port` if your backend doesn't use 5595).

**A friend:**

1. In first-run setup pick **Connect to a friend's backend** and enter the host's address, or later: Settings → Backend → **A friend's backend**. Enter a name and the host's address, press **Test connection**, then
   **Save to list** and **Save**. (Or pick a saved friend under **Play on** on Home; **Join a friend** goes to the same
   settings.)
2. Press **Play**. You log in to the host's backend with your player name (a new account there the first time), and
   matchmaking sends you to the host's servers. The launcher's login also sends a hardware ID: a SHA-256 hash of a
   launcher prefix and your PC's Windows MachineGuid (read only, never sent itself), which the host's backend keeps
   only as a salted hash for its hardware bans (Core-Backend #390). If you're banned, the launcher shows the host's
   reason and, for a timed ban, when it ends.

While you play on a friend's backend the launcher runs no backend, and **Admin panel** opens the host's, if they turned on their
remote admin panel and gave you a sign-in. You need
the same Fortnite build as the host. Choose **My own backend** to go back.

**A backend behind an https domain** (a reverse proxy such as Caddy, nginx or a Cloudflare tunnel with a real
certificate in front of Core-Backend): enter `https://your.domain` (port 443 unless you add one). The certificate is
checked as a browser would, so it has to be valid for that name. The game then reaches the backend through CoreRedirect
alone (no `-httpproxy`), and matchmaking and notifications use `wss://`. The proxy has to pass WebSocket upgrades and
`X-Forwarded-Proto: https` on to the backend; XMPP (friends, parties, chat) is plain TCP that no HTTP proxy carries, so
the backend's own port stays reachable at its public address for it.

**Hosting servers for a friend's backend** (more servers, or servers in another region): with **Host servers** on, a
launcher on a friend's backend hosts its servers for that backend (Core-Launcher #6):

1. The host turns on remote access (above) and, in the admin panel's **Settings** → **Trusted Hosting IPs**, adds your
   PC's IP: your public IP over the internet, or your network/VPN address on theirs. Until then their backend refuses
   your servers (403), and the Servers page says so.
2. Your servers log in to the host's backend as `CoreServer-<your PC name>-{n}` (Settings → Servers → **PC name on a
   friend's backend**; empty uses your computer's name), so they don't share accounts with the host's own
   `CoreServer{n}`, and register with the host's region: the first of the **Server Regions** ticked on the host's
   admin panel (Matchmaking), or NA when none is. To host another region, name it in the build's server arguments
   (Settings → Builds, e.g. `-McpRegion=EU`) and have the host tick it among the Server Regions.
3. Players are sent to your PC's IP: for players on the internet, forward UDP 7777 and 15000 and up to your PC.

**Windows Firewall** (Core-Backend #538): a friend who reaches the host's backend but whose game traffic the host's
firewall blocks hangs on the loading screen and is sent back to the lobby. So when other PCs connect (your backend's
remote access is on, or your servers host for a friend's backend) and Windows Firewall lacks the rules, the launcher
says which ports it would open and why, and opens them only if you press **Open these ports**, in one Windows
administrator prompt (**Skip** changes nothing; **Don't ask again** stops asking). It adds inbound allow rules for
exactly these ports, in the group `Core-Launcher`, and never turns the firewall off:

| Rule | Ports | When |
| --- | --- | --- |
| Core game servers (UDP) | UDP `7777-7800`, `15000-15100` (longer with more servers) | Host servers on, and remote access on or a friend's backend |
| Core-Backend (TCP) | TCP your backend's port (`5595`) | Remote access on |
| Core region ping (UDP) | UDP the backend's `qosPingPort` (`22222`) | Remote access on |
| Core voice chat (UDP) / SIP (TCP) | UDP `5060`, `5062-5199`; TCP `5060` (the backend's `vivoxSipPort`, `vivoxRtpPorts`) | Remote access on and voice chat on in the admin panel |

The rules cover Private and Domain networks, plus Public ones only while your PC is on a network Windows calls Public
(Windows makes a new network Public until you set it to Private): a rule applies by the kind of network your own PC is
on, also for connections forwarded from the internet. Settings → Servers → **Windows Firewall** opens them by hand,
checks them again, or removes them (**Remove Core's rules**). If Windows Firewall has a rule blocking `node.exe` or the
game (left by a declined "Allow access" prompt), the launcher says so: a block rule wins over these.

This needs a Core-Backend with Trusted Hosting IPs and `CoreServer-<PC>-{n}` logins (Core-Backend #125 and later;
the launcher's managed backend updates itself).

Core doesn't check passwords, so anyone who can reach a host's backend can log in with any name: hosts should only
share the address with people they trust.

## Moving your profile

Played on a friend's backend and want that progress on your own, or the other way round? Use the **Move profile** page.
Your own backend has to be running (Home's **Play on** set to this PC's backend), and both backends need a Core-Backend
version with this feature; an older one gets you a message saying so.

1. Enter your friend's address (or pick a saved friend), your account and password there, and your account and password
   on your own backend.
2. Press **Get my profile from my friend** to bring it to your own backend, or **Send my profile to my friend** to
   bring your own there. The launcher first asks whether to **Replace** the profile on the receiving side: profiles are
   never merged.
3. Your friend gets the request in their launcher's **Move profile** page and in their admin panel's **Friends** page,
   and allows or refuses it. If your account there has no password, tell them the code your launcher shows: they need it
   to allow the request. A request waits 30 minutes, and a yes is good for one move within 10 minutes.
4. After the yes the launcher does the rest. Keep it open, and Fortnite closed: a profile isn't moved while its account
   is in the game or was in the last two minutes.

Your levels, items, cosmetics, V-Bucks, Battle Pass, quests, Save the World progress and storm shields, match stats and
the game settings the backend keeps are moved. Your name, password, email, friends, codes, purchase receipts and bans
aren't, and Creative islands have [their own page](#sharing-creative-islands). Items the receiving backend doesn't know
are left out, and the launcher says how many.

What was replaced is backed up first, the newest three each: press **Restore** on the Move profile page for your own
backend; on a friend's backend the host restores it in the admin panel's **Friends** page.

## Sharing Creative islands

On one backend, islands are shared with island codes in game. To take an island to **another** Core backend (a
friend's, or a new one of yours), use the **Islands** page (Core-Launcher #21). It signs in to the backend you play on
(Home's **Play on**) as your player name and password, and lists your Creative islands with how many of each kind
(Island, Arctic Island, The Block, Frosty Fortress) are free.

- **Export…** on an island you have built on saves it as a `.coreisland` file: its save, title and description, and
  the build that saved it. Send the file to whoever you want to share it with.
- **Import island file…** sends a `.coreisland` file to the backend, which makes it a **new** island of yours in your
  first free slot of its kind (one never built on, or reset by the backend's admin). It never replaces one of your
  islands or anyone else's. Open it in game like any of your islands.

An island loads on the build it was saved on or a newer one, so the launcher goes by your selected build: an island
saved on 7.30 can't be imported while 7.20 is selected ("this island is from a newer build"). When every slot of that
kind holds an island, the import is refused ("No free Island slots"): the backend's admin can reset one in the admin
panel (Players → Creative), which keeps a backup of it. This needs a Core-Backend with island files (November 2026 or
later; the launcher's own backend updates itself); an older backend says it doesn't have them yet.

On 10.10 and later (Update v10.10's Island Select: up to 50 islands of any kind, made and deleted in game) an import
makes one more island of yours instead of filling a free slot, deleted islands show as **Deleted** until they are
restored in game or lost, and a published island with more than one version has a choice of which version its code
gives players (Update v10.10's version lock). Players can still ask a 10.10 game for another version with
`<code>?v=<version>`.

## What it does

- **Backend:** installs Core-Backend from its latest release (or its main branch until it has one) with a private Node.js, and runs it on port 5595. It restarts the backend if it exits, and stops it cleanly when you close the launcher. Accounts are kept in `Backend\data` across updates.
- **Game processes:** the client and every server are created suspended. Each DLL's `LoadLibraryW` is queued on the main thread, so the DLLs load at process start, before `WinMain`; then the process resumes. Every process sits in a job object, so nothing outlives the launcher.
- **Servers:** keeps the configured number running. They boot together when the PC has room: one booting server for every 4 processors (one fewer for each game client running), and 2 GB of free memory for each plus 2 GB for the rest. Otherwise the next one boots once the others are ready, and its card says why it waits. A server whose last start failed boots alone. A server that hasn't logged `Server ready` within the ready timeout (180 s; time spent booting beside others counts by its share) is restarted. On a slow or busy PC, a server whose log or processor time still moves gets up to 10 minutes, and its card says *Still starting, this PC is slow*; a timeout you set yourself is kept as it is. After `Server ready` it still logs in and registers its matchmaking session (usually 35–75 s later), so it shows as *Registering* and only counts as ready once Core-Backend lists that session (`/core/api/sessions`); a backend without that listing counts it ready at `Server ready`, and one that doesn't list it within 180 s counts it ready anyway (both are logged). A server that exits is restarted after 5 s, doubling up to 60 s while it keeps failing. When Core is loaded but its log doesn't appear, the launcher can't see `Server ready`: the server's card says so and what to try (restart the PC first), and the server counts as ready once Core-Backend lists its session. If that doesn't come either, it is stopped and tried again after 15 minutes, then every 30; Restart, or moving the build, starts it at once. From 13.00 on, the log of a Save the World server says so when the build's copy came without its missions (`pakchunk11-WindowsClient` in its Paks folder is missing or cut short); the server starts anyway. On 14.40 and 14.50, a set of those files (`pakchunk11-WindowsClient` or `pakchunk11_s1-WindowsClient`) that is blank at its start closes the game, so the launcher deletes it before a client or a Save the World server starts, and Home's recent activity says so. A set that is complete, cut short, in use or changed in the last 24 hours stays. Each ready server shows the UDP port it bound. With hosting on, the Servers page also lists the ports to forward for friends outside your network (and **Copy game ports** copies the game's UDP ports): your own backend's TCP port and each server's UDP ports.
- **Crashes:** when the game or a server goes down by itself, the launcher keeps the engine's own log of it (`FortniteGame.log`, which the next start would rename) as `Logs\Core\Game_log_<pid>.txt`, for the last 6 crashes. Home or the server's row says so, with what to try when the log names a known cause, and **Send logs** there packs that crash's logs first. A crashed server starts again as after a match; its row counts the crashes until you dismiss them or close the launcher.
- **Build check:** a build's exe, paks, containers and signatures are checked by name, size and their own footers for missing, empty or half-extracted files, when it is added or selected and again only once its files changed. Nothing is read in full.
- **Server assets:** PC builds from 1.10 on lack some assets only a server uses. Before a build's first server starts, the launcher reads [Core-ServerAssets](https://github.com/PongooDev/Core-ServerAssets)' `manifest.json` (15 s timeout; the last good copy is kept in `ServerAssets\manifest.json`). When it lists the build's changelist, the launcher downloads that pak to a temporary file, checks its size and SHA-256, and only then puts it in the build's `FortniteGame\Content\Paks` as `pakchunkCoreServerAssets-WindowsClient_P.pak` (the `_P` makes it mount above the game's paks). Builds that sign their paks (3.0, for one) refuse to start with a pak that has no `.sig` next to it, so when the manifest gives the pak a `sig`, the launcher installs it alongside as `pakchunkCoreServerAssets-WindowsClient_P.sig`: both files are downloaded and checked before either is moved into place, and they are replaced and removed together, so a pak is never left without its sig. Without a `sig` in the manifest, no sig is installed. From 14.40 the assets are in an IoStore container next to the pak, listed in the repository's `containers.json` (the manifest's format, with `utoc` and `ucas`; a file of its own, so that older launchers still read `manifest.json`): both are installed, replaced and removed together with the pak in the same way. A manifest with a `sig` is schema 2, which launchers before 1.0.15 don't read, so they install nothing rather than a pak without its sig. A pak (and sig) that is already installed and matches is left alone. Core's pak and sig are removed when the manifest no longer lists the build or **Download server assets for hosted servers** is turned off. The game's own paks are never touched. If GitHub can't be reached, the server log says so and the servers start anyway. Players don't need the pak.

## Updates

Each time it starts, and when you press **Check for updates** (Settings → About), the launcher checks for:

| Component | From | Checked against |
| --- | --- | --- |
| Core Launcher | [this repository's latest release](https://github.com/PongooDev/Core-Launcher/releases/latest) | release size and SHA-256 |
| Core DLLs | [Core V2's latest release](https://github.com/PongooDev/CoreV2/releases/latest) | release size and SHA-256 |
| Core-Backend | Core-Backend's latest release, or its main branch until it has one | an update downloads only the changed files, each checked by size and git hash |
| Server assets pak (and its sig) | [Core-ServerAssets](https://github.com/PongooDev/Core-ServerAssets)' manifest, before a build's first server starts | the manifest's size and SHA-256 |
| Node.js | the newest LTS on [nodejs.org](https://nodejs.org) (installed once) | nodejs.org's `SHASUMS256.txt` |

When something on the PC is in the way (no internet, a full drive, an antivirus, a build folder Windows doesn't let Core write to, a build copy that is damaged, incomplete or only in OneDrive), Home, Setup or the server's card says what and what to do. A Core-Backend whose own files got damaged is downloaded again with **Try again**; accounts and progress stay.

The launcher keeps itself on its newest release: at the start, before the backend, the servers and Play, it replaces `CoreLauncher.exe` and restarts it. While it is open it looks every 30 minutes for the launcher, the DLLs and the backend, and does the same once no game runs and nobody plays on the servers here, never during a match. If that fails (no internet, an antivirus, a folder Windows doesn't let it write to), the version you have goes on working, the menu on the left says so (and why, when you point at it), and the next start tries again. A new Core-Backend is used from the backend's next start, and new DLLs from each game process's next start.

## Settings

Settings are saved in `%LOCALAPPDATA%\Core-Launcher\settings.json`, with a copy beside it (`settings.json.bak`) that is used when Windows left the file unreadable, after a power cut for example.

What a player rarely needs sits under **Advanced** on its tab: arguments and DLL switches (Builds), the port, data folder and repository (Backend), and the ready timeout and logins (Servers).

| Setting | Default | Purpose |
| --- | --- | --- |
| Player name | | Client login (`-AUTH_LOGIN`) |
| Builds | | Folder, executable, client and server arguments, `-httpproxy`, and which DLLs the client and servers load |
| Your paks (per game version, Builds) | None | Your own `.pak` files for that version, each on or off ([Your own paks](#your-own-paks)) |
| Allow unsupported builds | Off | Gives builds Core doesn't support Core's defaults and lets them play and host (with a warning); builds whose Core options you set by hand are left alone. Supported and in-progress builds don't need it |
| DLLs | Latest `PongooDev/CoreV2` release | Or a local folder with `Core.dll`, `CoreClient.dll`, `CoreRedirect.dll` |
| Backend | Installed by the launcher | Or your own Core-Backend folder, or one that is already running |
| Play on | My own backend | Or a friend's backend: a name and an address (`host` or `host:port`, port 5595 by default, or `https://host` behind an https reverse proxy), with a saved list |
| Port | `5595` | `0` lets the backend pick a free port |
| Data folder | `Backend\data` | Your own folder uses its `data` folder, the one `npm start` uses |
| Trust the local backend's certificate (Backend, Buying V-Bucks) | Off | Needed to buy V-Bucks on 7.00 and later ([Buying V-Bucks on 7.00 and later](#buying-v-bucks-on-700-and-later)); your own backend only |
| Ask me at launch when Windows doesn't trust it (Backend, Buying V-Bucks) | On | One prompt after startup with **Enable local HTTPS** and **Don't ask again**; never for a friend's backend (Core-Launcher #22) |
| Host servers | On | Autohost on or off |
| Offer to open them when hosting for other PCs needs it (Servers, Windows Firewall) | On | When remote access is on or you host for a friend's backend and the rules are missing, one prompt saying which ports and why, with **Open these ports**, **Skip** and **Don't ask again** ([Windows Firewall](#play-with-friends)) |
| Servers to keep running | `1` | Save the World's on a build with Battle Royale |
| Battle Royale servers | `1` | On a build with Battle Royale (1.7.2 on), on top of the servers above; each match takes a server of its own; on a build with Creative (7.00 on) they also host Creative islands, as the backend gives each Creative party a free one |
| Extra servers (per build, Builds) | `0` | Servers for that build on top of the selected build's, whichever build is selected, so others can play it while you play another: Battle Royale on builds that have it, otherwise Save the World |
| Host The Combine server too | Off | On 10.40 to 14.50 (14.60 dropped its playlist), one more Battle Royale server that starts on The Combine's own map (Athena_Crucible) and hosts only The Combine. The other servers never take its matches, so without it a Combine queue waits |
| Host a Creative server too | On | On 12.00 and later, one more Battle Royale server that starts on Creative's own map (Creative_NoApollo_Terrain, without the Battle Royale island) and hosts only Creative. Creative parties go to it first; while it is busy or off, the Battle Royale servers take them, and there the hub loads on top of the island |
| Host a Party Royale server too | Off | On 12.50 and later, one more Battle Royale server that starts on the Party Royale island (Apollo_Papaya) and hosts only Party Royale. The other servers never take its matches, so without it a Party Royale queue waits |
| Host the Zero Crisis Finale too | On | On every 16.x, one more Battle Royale server that starts on the Finale's own map (Apollo_Terrain_Yogurt) and hosts only that mission, which a player's first launch plays before the lobby. Start the game once this server is ready: without it, players go straight to the lobby. Needs a Core-Backend from 31 December 2026 or later |
| Host the Battle Royale island too | Off | On 13.00 and later, one more Battle Royale server (`-CoreCreativeBattleRoyaleIsland`) that hosts only Creative, with the whole Battle Royale map as the island, one player's at a time. Players have that island only while **Unreleased Creative Islands** is on in the admin panel (Settings → Gameplay, STW & Cosmetics); turning this on from **Servers** offers to turn that on too. With the Creative server on too, a party goes to the server of the island its leader used last, and waits while that one is in a match; with one of the two on, it takes every Creative party. Needs a Core-Backend and Core DLLs from 31 December 2026 or later: before, a party could land on either |
| Switch idle servers to the builds players are on | Off | A server empty for 30 s restarts on the build of players who find no free server (one of your builds; needs a Core-Backend with `/core/api/demand`) |
| Ready timeout | `180` s | `0` waits forever. At `180`, a server that still moves gets up to 10 minutes; any other value is kept exactly |
| Download server assets for hosted servers | On | Installs the build's server assets pak before its servers start ([What it does](#what-it-does)); off removes it |
| Server login | `CoreServer{n}` | `{n}` is the server's number, so each server has its own account |
| Edit on Release (Builds) | Off | While editing a building piece, letting go of the select button confirms the edit |
| Reset on Release (Builds) | Off | Pressing the reset button while editing resets the piece, letting go confirms |
| Show what I'm doing on Discord (Builds) | On | Discord Rich Presence while Discord runs on this PC ([Discord](#discord)) |

Changing the server counts or The Combine, Creative, Party Royale, Zero Crisis Finale or Battle Royale island switch while servers run leaves every running server as it is, with its number, mode and card: only a server whose kind went down or off stops, and a new one starts under the lowest number no running server has.

The launcher adds `-AUTH_LOGIN`, `-AUTH_PASSWORD` and `-AUTH_TYPE=epic` itself. It adds `-httpproxy=127.0.0.1:<port>` when the build uses it, `-CoreBackend=http://127.0.0.1:<port>` for processes that load `CoreRedirect.dll` (both with the friend's address instead when you play on a friend's backend), `-McpRegion=` for servers (the region they host: the first of the backend's **Server Regions**, on its admin panel's Matchmaking page, or `NA` when none is ticked; a friend's backend gives its own, and a build whose server arguments name a region other than NA keeps it), and `-nullrhi -unattended` for servers (no renderer, and engine message boxes are logged instead of waiting for a click, as dedicated servers run). The shipping exe drops any switch missing from its command line whitelist, `-nullrhi` included, so before a build's first server starts the launcher patches its exe the way Reboot Launcher does: four client-only switches in the whitelist become `-log -nosplash -nosound -nullrhi`. Core's server makes the same change in memory, so an exe the launcher can't write to still works. Battle Royale servers also get `-CoreMode=BattleRoyale`: Core takes the map and playlist from the build itself and registers the server with Core-Backend's matchmaking. The Combine's server (10.40 and later) gets `-CoreMap=/Game/Athena/Maps/Crucible/Athena_Crucible?playlistId=997` too: Core starts it on that map and registers it for The Combine alone, and every other server excludes The Combine. The Creative server (12.00 and later) gets `-CoreMap=/Game/Creative/Maps/Creative_NoApollo_Terrain?playlist=Playlist_PlaygroundV2`: Core starts it on that map and registers it for Creative alone (CoreV2 #1109). The Party Royale server (12.50 and later) gets `-CoreMap=/Game/Athena/Apollo/Maps/Special/Papaya/Apollo_Papaya?playlist=Playlist_Papaya`: Core starts it on that island and registers it for Party Royale's playlists alone, and every other server excludes them. The Battle Royale island's server (13.00 and later) gets `-CoreCreativeBattleRoyaleIsland` instead of a map: Core keeps the build's Battle Royale map and registers it for Creative alone.

### Your own paks

Settings → Builds → **Your paks** adds your own `.pak` files (custom skins and so on) to the build picked on the left: **Add paks** copies them, the switch turns one on or off, **Remove** deletes the launcher's copy, and **Open the folder** shows the copies. A change counts from the game's next start. If two paks change the same thing, the lower one in the list wins.

- **Only add files you trust; other players don't see your paks unless they have them too.** The launcher downloads, uploads and shares none.
- The file has to be a pak this game version can read. The launcher says what is wrong when it isn't one, is cut off or damaged, is encrypted, or was made for a newer version.
- Copies are kept in `%LOCALAPPDATA%\Core-Launcher\UserPaks`, a folder per game version. The files you added them from aren't changed or moved.
- While your game runs, the paks that are on are in the build's `FortniteGame\Content\Paks\CoreUserPaks` (links to the copies, or copies when the build is on another drive). The launcher takes them away when the game closes, or at its next start after a crash, and touches no other file there.
- Game servers don't need them. On 8.40 and later a server leaves them out; before 8.40 the engine loads everything in that folder, so a server that starts while your game is open loads them too.
- With no pak turned on, the game starts exactly as without this feature.

### Buying V-Bucks on 7.00 and later

From 7.00 the game opens its V-Bucks purchase page (also the Founder's and starter packs) at `https://127.0.0.1:<port>`,
in a built-in browser that only accepts a certificate Windows trusts. Core-Backend serves https on its own port with a
certificate it makes for itself on its first start ([Core-Backend's README](https://github.com/PongooDev/Core-Backend#local-https-buying-v-bucks-on-700-and-later)):
its root can only vouch for `127.0.0.1` and `localhost` (a critical name constraint), and its private key was never kept.

Settings → Backend → **Trust the local backend's certificate (needed to buy V-Bucks on 7.00 and later)** gets that root
from your own running backend (`GET /core/api/tls/root.crt`), checks it is exactly such a root, and adds it to your
user's trusted roots (`CurrentUser\Root`). Windows asks you to confirm first; no admin rights are needed. **Remove**
takes every Core local root out again (Windows asks for each), and the section shows whether the current one is trusted.
It's off until you press the button, and it is only offered for your own backend, never a friend's. If the backend's data
folder is reset it makes a new root: the section then says the trusted one is outdated, and you trust it again. Builds
up to 6.31 don't need it. At startup the launcher asks once when the current root isn't trusted or is outdated, with
**Enable local HTTPS** and **Don't ask again**; that checkbox in Settings → Backend → Buying V-Bucks turns the question back on.

The game itself only says "PageLoadFail" when the page can't open, so with a 7.00 or later build on your own backend the
launcher checks first: the home page's status line says when Windows doesn't trust the backend's current root (**Trust
it** opens the section) or the backend has no https, and starting the game writes the reason into that client's log and
`Launcher.log`.

## Discord

While Discord runs on the same PC, your profile shows **Core** and what is going on: **In the launcher** with the selected build and its season, **Starting the game**, **In the lobby**, **In a match** (with the mode when your own backend makes it certain) and the time since the game started, or how many servers you host and how many play on them. It never shows your account name, an id or an address. Others also see **Join the Discord** and **Get Core** under it (Discord doesn't show you your own buttons).

The launcher talks to Discord over its local pipe (`\\.\pipe\discord-ipc-0` to `-9`) only when there is something new to show, at most five times in 20 seconds. If Discord isn't running it stays quiet and tries again at the next change or when you come back to the launcher. Lobby and match come from Core-Backend's `GET /core/api/presence`, one request held open while the game runs; an older backend shows **In the game** throughout. Turn it off in Settings → Builds → Discord.

It uses Core's application on the Discord Developer Portal, whose id is `DiscordPresence.ApplicationId` (`src/Core.Launcher.Hosting/Discord/DiscordPresence.cs`). With the id empty, nothing is shown and nothing touches Discord. Pictures uploaded there count once their keys are in `DiscordArt.Uploaded`.

## Logs

Everything is under `%LOCALAPPDATA%\Core-Launcher\Logs` (**Open logs folder** in the launcher):

| File | Contents |
| --- | --- |
| `Launcher.log` | What the launcher did: downloads, command lines, PIDs, DLLs loaded, ready times, exit codes, restarts |
| `Backend.log` | Core-Backend's output |
| `Core\<Name>_log_<pid>.txt` | Each Core DLL's own log, moved here from the game folder when its process exits; a DLL that cannot open it there writes it here |

A running game's Core logs stay next to its exe until it exits. Logs a game left there (the launcher was closed by Windows, killed or crashed while it ran) are moved here before the next game of that build starts. The newest 100 logs are always kept, and older ones for 7 days within 2 GB; a log whose process id was already used is kept with the time it was last written added to its name.

Under a server's log you can type commands for that server, as its host: Core's cheats, without `cheat` in front. End one with
`/Name/` for one player or `/all/` for everyone; without either it runs on the first player in the match. `players` lists who is in it
and `corecheats` the commands. The answer is in the log. This works on this PC only, never through the admin panel, and needs a CoreV2
that takes host commands.

The launcher also passes its servers' logs to your own Core-Backend, whose admin panel shows them under **Logs**. The backend keeps the
last 2,000 lines of each in memory. A helper on another device sees them without addresses, folders, ids and tokens. Servers you host for
a friend's backend aren't passed on.

**Copy** on the Logs page copies the complete log, though the page shows only the last 5,000 lines: for a server or client tab, the whole log of the process it follows (or followed last), for Launcher and Backend everything since the launcher started.

The previous run's `Launcher.log` and `Backend.log` are kept as `*.previous.log`. **Report a bug** packs them for you. **Settings → About → Copy diagnostics** copies the launcher version, OS and .NET, data folder, selected build, backend and server state, and this folder's path (never your password). A log with nothing in it (or hidden by the filter) says so instead of showing a blank pane.

**Wrap lines** breaks long lines instead of scrolling sideways, and the choice is kept for the next launch. When you scroll up from the end, **Jump to newest** appears at the bottom of the pane to go back to the newest lines.

**Report a bug** (in the menu, on the Logs page, and next to a start or install that failed) asks where it went wrong and what happened, then opens the right GitHub form with that and your versions filled in, and shows you the zip with your logs to drag into it. Without a GitHub account it copies the same text for the Discord. Nothing is sent until you press Create on GitHub.

**Send logs** (Settings → About) only makes that zip: the newest logs, in your Downloads folder, shown in Explorer. It uploads nothing. Addresses, Windows user and PC names, e-mails, passwords, tokens, keys and account ids are taken out first (`LogRedactor`), and of the client's and the redirect's logs only the known kinds of lines go in (`LogBundle`). Of the engine's own log of a crash, the command line, travel options and everything about accounts, chat, parties and the network stay out. Another player's name can stay in a line that doesn't mark it as one, so look through the zip if that matters to you.

## Corey, themes and music

- **Corey** is Core's mascot. He lives in the launcher: he walks over the pages, reacts to what happens, wears the season's outfit, and collects more outfits for days played in a row. **Ask Corey** in the menu, or the box on Home, answers questions about the launcher, Core and the admin panel; his answers are written into the launcher, and nothing you type goes to an outside service (admin actions you confirm go to your own backend). On your own backend he can also do things in the admin panel: "give Bob 500 V-Bucks", "double XP", "turn on Solid Gold". He says what changes from what to what and waits for your yes. Bans, passwords and deleting stay with you.
- **Settings → Look and sound** has the background pictures, eight themes and three of your own with a code to share, the music with its volume, your own mp3 files, and Corey's switches: off everywhere, or only off your builds. **Animations** off makes everything stand still.
- **When something breaks**, Corey says so: a server that failed to start three times in a row, a server or a game that crashed, a Core-Backend that stopped with an error of its own. First comes what you can put right yourself (too little memory, a foreign file in the build, a newer launcher). Only when that isn't it, he offers **Report it**: it packs your logs and opens the filled-in GitHub form. Nothing is sent until you press Create there. He mentions a problem once a day, not while you play, and never when he is switched off. Tell him about a bug in **Ask Corey** and he offers the same with your words.
- The music fades out when a game starts and back in when you return to the launcher, and one track fades into the next.
- These choices are in `look.json` beside `settings.json`.

## Invite a friend, your stats, what's new

**Invite a friend** shows a message with the launcher's download page, your backend's address and your build, ready to copy. Your address is in it: only send it to friends. The launcher asks your own backend for the addresses and never an outside service, so for friends outside your network the public address must be set in the admin panel, under Friends.

**Your stats** are your wins, eliminations and matches on the backend you play on, from the game's own stats route.

What's new shows once after an update: up to three lines from `src/Core.Launcher/Assets/News.txt`, under the release's version. A release without lines there shows nothing.

## For developers

- In setup, **Advanced** (or later, Settings) points the launcher at your own Core-Backend checkout and your own DLL folder, such as `CoreV2\x64\Release`. Local DLLs are copied (with their `.pdb`) before each start, so you can rebuild Core V2 while servers run, and restarts pick up the new build.
- `CoreLauncher.exe --data <folder>` keeps settings, downloads and logs in that folder instead of `%LOCALAPPDATA%\Core-Launcher`.
- **Dedicated CLI Server Hoster (`CoreServerHost.exe`)**: A lightweight, standalone console application for hosting dedicated game servers without the GUI. Features a clean, monochrome terminal dashboard (system and process RAM/CPU monitoring, direct clickable admin panel link, server slot status table). It connects to an existing backend (local or friend's) and configures via `settings.ini` in its folder:
  ```
  CoreServerHost.exe
  CoreServerHost.exe --servers 2 --br-servers 2 --backend http://127.0.0.1:5595 --login MyServer_{n}
  ```
  Configure `settings.ini` settings: `BuildPath`, `BackendUrl`, `Region`, `StandardServers`, `BattleRoyaleServers`, `ServerLogin` (defaults to `CoreServer{n}`), `PcName`, `ReadyTimeout`, `AllowUnsupportedBuilds`, and `AutoUpdates`.

  `AutoUpdates=on|off` (default `on`): before starting servers the hoster checks this repository's latest release and, when a newer one exists, downloads `CoreServerHost.exe` (size and SHA-256 checked), replaces itself and restarts with the same arguments. With `off` it only logs that an update is available. If GitHub can't be reached or the update fails, the servers start anyway.

  Interactive keyboard shortcuts while running:
  - `n`: Create a new server (pick Save The World or Battle Royale)
  - `d`: Remove a server (pick which active slot to stop and remove)
  - `c`: Open `settings.ini` in Notepad
  - `a`: Open Admin Panel dashboard in default browser
  - `l`: Open logs folder in File Explorer
  - `Ctrl+C`: Stop all servers and exit cleanly

### Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet build
dotnet test
dotnet publish src/Core.Launcher -c Release -o artifacts/publish
dotnet publish src/Core.Server.Cli -c Release -o artifacts/publish
```

`dotnet publish` makes self-contained `CoreLauncher.exe` and `CoreServerHost.exe`. `dotnet test` also runs the real Core-Backend when `CORE_BACKEND_DIR` points at a checkout, and the full download-and-install path when `CORE_LAUNCHER_NETWORK_TESTS=1`.

### Releasing

Push a version tag; the Release workflow tests, publishes and creates the GitHub release with `CoreLauncher.exe`:

```
git tag v0.2.0
git push origin v0.2.0
```

A tag with a suffix (`v0.2.0-beta`) becomes a pre-release, which the launcher's update check skips.

## Contributing

Contributions are welcome, whether it is code or an issue report.

### Issue reports

In the launcher, press **Report a bug**: it fills in the form for you. By hand, include all of the following in a report if possible:

1. Fortnite version and CL
2. What you did and what happened
3. `Launcher.log`, `Backend.log` and the `Core` logs for that run
4. Core-Launcher, Core V2 and Core-Backend versions or commits

### Code

1. Keep unrelated fixes in separate pull requests.
2. Keep your code clean and readable.
3. Test your code and include the builds you tested it on.

## ❤️ Support Core

Core is an open-source ecosystem consisting of multiple interconnected projects.

If you find Core useful or appreciate the work that goes into its development, consider supporting the project through GitHub Sponsors.

Your contributions help support the continued development and maintenance of the entire Core ecosystem, including:

- Core gameserver development.
- Backend infrastructure and services.
- Core Launcher development.
- Server assets and related infrastructure.
- Bug fixes, improvements and future development.

All contributions are voluntary. Sponsorship does not provide exclusive functionality, paid features or additional access.

**Support Core:** https://github.com/sponsors/PongooDev

Thank you for supporting Core! ❤️

## Credits

- **PongooDev**: project creator and primary maintainer
- [Core-Launcher contributors](https://github.com/PongooDev/Core-Launcher/graphs/contributors)

## License

Core-Launcher is licensed under the [GNU General Public License v3.0](LICENSE).
