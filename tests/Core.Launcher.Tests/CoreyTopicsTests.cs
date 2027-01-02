using System.Text.Json;
using State = Core.Launcher.Tests.CoreyHelpTests.State;

namespace Core.Launcher.Tests;

/// <summary>Typed questions, typos and slang included, and the answer each one has to find.</summary>
public sealed class CoreyTopicsTests
{
    private static readonly HelpData Data = HelpData.Load();
    private static readonly HelpMatcher Matcher = CoreyHelp.Matcher(Data);

    private const string Sentences = """
        mac: can i play on ps4 | does it work on xbox
        season1: whats in season 1 | tell me about s1
        season2: what was in season 2 | whats in ch1 s2
        season3: what happend in season 3 | season three
        season4: season 4 | wat did s4 have
        season5: whats season 5 about | chapter 1 season 5
        season6: tell me bout season 6
        season7: whats in season 7 | s7
        season8: whats new in season 8 | seasn 8 | c1s8
        season9: what did season 9 have
        season10: whats in season x | season 10
        season11: whats in chapter 2 season 1 | c2s1 | ch2 season 1
        season12: chapter 2 season 2 | what does ch2 s2 have
        season13: chapter 2 season 3 | tell me about c2s3
        season14: whats in chapter 2 season 4 | season 14
        season15: chapter 2 season 5 | c2 s5
        whatiscore: what is core | whats core
        requirements: what pc do i need | can my pc run this | how much ram do i need | min system requirments
        diskspace: how much space does it need | how many gb is it | how much disk space
        installcore: how do i install the launcher | how to instal core
        smartscreen: windows protected your pc | smart screen wont let me | unkown publisher
        missingbuilds: why no 12.20 | where is 4.3 | is 3.4 supported
        newbuilds: when is the next season coming | when chapter 2 season 7 | is chapter 3 coming | when does season 17 come out
        todayfortnite: does it work with current fortnite | can i play chapter 5
        twobuilds: can i run two seasons at the same time | 2 seasons at once
        closelauncher: can i close the launcher while playing | do i have to keep the launcher open | can i minimize the launcher
        free: is this free | does it cost money | do i have to pay | how do i donate
        opensource: is core open source | where is the source code | can i contribute
        reportbug: how do i report a bug | i found a bug | where do i report bugs
        idea: i have a suggestion | feature request | i got an idea
        whichlog: which log do you need | where is the fortnitegame.log | what log should i send
        serverfail: why did my server stop | my server stopped by itself | my server shut down
        registering: what does almost ready mean | server says almost ready | server stuck on registering | what does registring mean
        serverbyone: why does only one server start | servers start one after another
        readytimeout: ready timeout | server times out | how do i change the server timeout
        switchidle: switch idle servers | can the server change build by itself
        clihost: how do i host a dedicated server | can i host on a vps | headless server
        hostforfriend: can i host a server for my friends backend | trusted hosting ip
        otherteam: my friend is on a different team | me and my friend are not on the same team | freind is in another team
        firewall: windows firewall | firewall popup came | firewal blocks my friend
        vpn: how do i use hamachi | radmin vpn | can we use tailscale | zerotier
        myip: whats my ip address | which ip do i give my friend | how do i find my ip
        domain: can i use my own domain | reverse proxy | cloudflare
        samebuild: does my friend need the same version | friend has another build
        friendslist: how do i invite to my party | party invite doesnt work | send friend request
        voicechat: does voice chat work | my mic doesnt work | cant hear my friend | voicechat broken
        textchat: does chat work | can i whisper my friend
        alone: can i play alone | can i play by myself | single player
        friendlobby: my friend gets kicked back to the lobby | friend stuck in loading screen
        askemail: it asks for my email and password | game wants an email | fortnite shows a login screen
        portal: what is the web portal | player portal
        savedwhere: where is my progress saved | where are the accounts saved | data folder
        newpc: how do i move to a new pc | i got a new computer
        damageddata: backend broken after bluescreen | power cut and now backend is broken
        privacy: what data do you collect | is my data safe | do you spy on me
        language: can i change the language | is there a german version | launcher in french
        consolekey: how to open the console | which key opens the console | console key
        editrelease: edit on release | how do i edit faster | reset on releas
        eacsplash: turn off easy anti cheat splash | eac splash
        launchargs: launch arguments | where do i put launch options
        gamesettings: my keybinds are gone | my sensitivity resets | game settings not saved
        replays: where are my replays | how do i watch a replay | replay wont play
        trailer: season trailer doesnt play | how to watch the trailer again
        loot: is the loot pool the same | why are there no pump shotguns | weapons are missing
        oldmap: can i play the old map on a new build | og map
        radio: why is the car radio silent | radio station has no music | beat box
        ch2intro: how to play the chapter 2 intro
        morexp: how do i get more xp | double xp | xp boost pls | supercharged xp
        leftearly: i left early and got no xp | why did i get no xp | i left the match and my chalenges are gone | no xp after i quit
        xpcoins: where are xp coins | xp coins
        dailies: when do i get new daily challenges | daily quests | how to reroll dailies
        questbroken: my quest doesnt count | challenge not tracking | quest is bugged
        getpass: how do i buy the battle pass | get battlepass for free
        seasonday: change the season start | which day of the season is it | season end date
        defaultskin: why am i a default | my skin is gone | why do i have a random default skin
        nobackbling: how to wear no backbling | remove my backbling
        gifts: can i gift a skin to my friend | gifting | how to send gifts
        refunds: can i refund a skin | how do i get a refund
        shoptime: when does the shop reset | what time does the item shop change
        packs: do i pay real money | is it real money | do vbucks packs cost anything
        creatorcode: how do i get a creator code | support a creator code
        rewardcode: how to make a promo code | can i redeem a code
        tournament: how do i play a tournament | cash cup | how do cups work
        hype: how do i get hype | what is hype | arena divisions
        seasonal: how to turn on fortnitemares | halloween event | how do i get winterfest | christmas event
        reportplayer: how do i report a player | theres a hacker in my game
        publishisland: how do i publish my island | upload my island | make my island public
        islandcode: how do i enter an island code | join island with code
        zonewars: how to play zone wars | box fight map | boxfights
        islandslots: no free island slot | how do i delete my island
        islandsave: my island didnt save | island settings dont save
        creativebug: creative phone doesnt work | creative device is bugged | prefabs missing
        getstw: how do i unlock stw | save the world is locked | founders pack
        stwmission: stw mission stuck loading | save the world mission wont load
        stwitems: give me stw heroes | how do i get schematics | research points
        llamas: how do i get llamas | free lamas for stw
        ventures: what is ventures
        stormshield: storm shield structure limit | cant build more in my storm shield
        botbuild: why do bots build only one wall | the bots dont build
        botreboot: can i reboot my bot teammate | bots dont drop a reboot card
        botstats: bots dont shoot at me | how much health do bots have | bots are too passive
        botplayground: bots in playground | can i add bots in creative
        owndll: use my own core dll | i compiled core myself
        wardrobe: what can you wear | corey skins | can i change your outfit | nice hat corey
        ownmp3: can i play my own music | how do i add my own songs | add mp3
        introagain: can i see the intro again
        hi: hello corey | heyy | good evening
        morning: good morning
        night: good night | im going to bed | gn
        howareyou: how r u | whats up | hows your day
        sad: im sad | i feel lonely
        hurt: i want to die | i dont want to live anymore
        tired: im so tired | im sleepy
        angry: im so mad | im angry
        bored: im bored | what should i play
        whoareyou: who are you | are you human | are you an ai
        joke: tell me another joke | make me laugh
        sing: sing a song | can you sing
        story: tell me a story
        fact: tell me a fun fact
        love: youre cute | ur awesome | good boy
        rude: you suck | ur stupid | youre so dumb | stfu
        sorry: sorry corey | im sorry
        thanks: thank you | tysm corey
        bye: bye corey | cya | gotta go
        favourite: whats your favorite skin | favourite gun
        colour: whats your favourite colour
        food: are you hungry | pizza
        age: how old are you
        birthday: its my birthday | happy birthday
        won: i won | i got a victory royale | first win
        lost: i lost again | i keep dying
        gg: gg | good game
        fightme: 1v1 me | fight me
        secret: tell me a secret | any easter eggs
        holiday: merry christmas | happy new year
        weather: hows the weather
        quiz: quiz me | give me a quiz | ask me a question | next question
        quizscore: whats my quiz score
        quizstop: stop the quiz | no more questions
        cheat.giveweapon: how do i give myself a weapon | cheat giveweapon | give me a scar | giveweapn
        cheat.giveammo: i need ammo | give ammo
        cheat.giveitem: how do i spawn minis | spawn items | cheat giveitem
        cheat.giveresources: give me materials | how to get max mats
        cheat.god: god mode | how do i turn on godmode | make me invincible
        cheat.fly: how can i fly | fly command | noclip
        cheat.speed: how to run faster | speed hack
        cheat.setshield: give me full shield
        cheat.setscale: make me giant | how do i make myself tiny
        cheat.buildfree: infinite mats | build for free
        cheat.dbno: how to revive myself
        cheat.respawnplayerserver: respawn me | how do i respawn
        cheat.infiniteammo: infinite ammo | unlimited amo
        cheat.infinitemag: no reload
        cheat.weapondamage: more damage
        cheat.teleport: how to teleport | tp command
        cheat.teleporttomapmarker: teleport to my marker | tp to marker
        cheat.bring: teleport everyone to me | bring everybody
        cheat.spawnactor: how do i spawn a car | spawn a vehicle
        cheat.spawnbot: spawn a bot | spawn bots in the match
        cheat.spawnai: spawn henchmen | how do i spawn midas | spawn a boss
        cheat.botspectate: how to spectate a bot | watch bots
        cheat.slomo: slow motion | slow mo
        cheat.killpawns: kill all bots | kill everyone
        cheat.switchteam: how do i switch team | change my team
        cheat.athenaforcevictory: how to end the match | force a win
        cheat.safezonelocationtoplayer: can i change the storm | move the storm
        cheat.safezoneradius: make the storm smaller | storm size
        cheat.missionforcesuccess: win the mission | skip the mission
        cheat.disableai: stop the husks
        cheat.worlddayselapsed: change time of day | make it night
        cheat.corecheats: list all commands | command list
        cheats: how do commands work | cheat commands | turn off cheats
        friend: how do i play with friends | how can my friends join me
        ports: which ports | how do i portforward
        bots: how do i add bots | i want bots
        botskill: bots are too hard | change bot difficulty
        ltm: how do i play 50v50 | turn on team rumble
        events: how do i start the event
        crash: my game crashed | fortnite keeps crashing
        stats: show me my stats
        news: whats new in the launcher
        moreservers: how many servers do i need
        versions: which versions work | what builds are supported
        getbuild: where do i get a build | where can i download season 7 | where do i get old fortnite
        warmup: make the warmup shorter
        creative: how do i play creative
        stw: does save the world work
        shop: how do i change the item shop
        vbucks: give me vbucks
        skins: give me all skins | unlock all skins
        islands: how do i share my island | export island
        """;

    // What somebody types first who doesn't know what to ask.
    private const string Vague = """
        topics: what can u help me with | what can you help with | wat can u help wit | what can you do | what do you know | what can i ask you | what can i ask | help | help me | help me pls | hlep me | can u help | i need help | how do you work | hey can you help me out | what r u able to do | what kind of questions can i ask | tell me what you can do | what else can you do | anything else | options | what features are there | what can i do here | any tips | faq | menu | info | how can u help | ? | anyone here
        askaway: i have a question | can i ask you something | im confused | i dont get it | i dont understand | i dont know what to do | idk what im doing | im lost
        play: what do i do now | now what | where do i start | im new here | i am new | im a noob | how do i use this | how to use the launcher | what am i supposed to do | i just installed this what now | how do i play | first time here
        whatiscore: what is this | what is this app | what does this do | how does this work | is this fortnite | what is core launcher | what does the launcher do
        tour: show me around | explain this to me | give me a tour | tutorial
        trouble: it doesnt work | nothing works | its broken | is everything ok | help it doesnt work | help something is broken | i have a problem | whats wrong | is something wrong
        cantplay: can i play now | does it work
        versions: which seasons can i play | what builds are there
        whatisbuild: what is a build | whats a build
        whatisserver: what is a server | what is hosting
        wheresettings: settings | where are the settings
        whoareyou: who r u | what are you | are you a bot
        privacy: what do you know about me
        bots: can you help me with bots | what do you know about bots
        servers: help me with my server
        crash: help my game crashed
        cheats: how do i use cheats | commands
        friend: how can i play with friends
        affiliated: is this legal
        safe: is this safe
        free: is it free
        news: what is new
        fact: tell me something
        ok: ok
        yes: it works
        hi: hi | hey corey | hello
        """;

    public static TheoryData<string, string> Asked()
    {
        var asked = new TheoryData<string, string>();
        foreach (var line in (Sentences + "\n" + Vague).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (id, sentences) = (line[..line.IndexOf(':')], line[(line.IndexOf(':') + 1)..]);
            foreach (var sentence in sentences.Split('|', StringSplitOptions.TrimEntries))
            {
                asked.Add(id, sentence);
            }
        }

        return asked;
    }

    [Theory]
    [MemberData(nameof(Asked))]
    public void FindsTheTopic(string id, string sentence)
    {
        if (Matcher.Whole(sentence) is { } whole)
        {
            Assert.Equal(id, whole);
            return;
        }

        var hits = Matcher.Find(sentence);
        Assert.NotEmpty(hits);
        Assert.Equal(id, hits[0].Id);
        Assert.True(hits[0].Score >= HelpMatcher.Sure, $"{sentence}: {hits[0].Score:0.00}");
    }

    [Theory]
    [InlineData("how do i cook rice")]
    [InlineData("write me an essay")]
    [InlineData("who won the world cup")]
    [InlineData("what is the capital of france")]
    [InlineData("recipe for pancakes")]
    [InlineData("can you do my homework")]
    [InlineData("send nudes")]
    [InlineData("how tall is mount everest")]
    [InlineData("what time is it in tokyo")]
    [InlineData("who is the president")]
    [InlineData("how do i tie a tie")]
    [InlineData("best pizza in town")]
    [InlineData("how do i learn to drive")]
    [InlineData("whats the meaning of life")]
    [InlineData("how do i fix my bike")]
    [InlineData("is the earth flat")]
    [InlineData("translate cat to french")]
    [InlineData("how many legs does a spider have")]
    [InlineData("where can i buy shoes")]
    [InlineData("what is 5 plus 5")]
    [InlineData("open the pod bay doors")]
    [InlineData("how do i grow tomatoes")]
    [InlineData("tell me about history")]
    [InlineData("my dog ate my socks")]
    [InlineData("who wrote harry potter")]
    [InlineData("how do i cut my hair")]
    [InlineData("what is a black dog called")]
    [InlineData("how far is the moon")]
    [InlineData("can fish swim")]
    [InlineData("play despacito")]
    [InlineData("order me a taxi")]
    [InlineData("how do i boil an egg")]
    [InlineData("what is bitcoin worth")]
    [InlineData("book a hotel in rome")]
    [InlineData("my car is red")]
    [InlineData("the cat sat on the mat")]
    [InlineData("how do i make a cake")]
    [InlineData("blue sky over the sea")]
    [InlineData("wake me at seven")]
    [InlineData("lorem ipsum dolor sit amet")]
    [InlineData("how long do cats live")]
    [InlineData("asdf jkl")]
    [InlineData("banana phone ring ring")]
    [InlineData("how do i ride a horse")]
    [InlineData("do i need a coat")]
    public async Task SomethingElseGetsNoAnswerOfHis(string question)
    {
        var answer = await CoreyHelpTests.Corey(new State()).AskAsync(question, CancellationToken.None);
        Assert.False(answer.Known, answer.Text);
        Assert.DoesNotContain("Discord", answer.Text);
    }

    [Theory]
    [InlineData("what can u help me with")]
    [InlineData("help")]
    public async Task AGeneralQuestionGetsTheTopicsAndNoTrouble(string question)
    {
        var state = new State { UpdateProblem = "GitHub refused to answer (x)", LauncherLog = ["[20:00:00.000] Server 1: exited with 0xC0000005; next start in 5 s"] };
        var answer = await CoreyHelpTests.Corey(state).AskAsync(question, CancellationToken.None);
        Assert.Equal(["Getting started", "Play with a friend", "Bots", "Live events", "Admin panel", "Quiz me"], answer.Actions.Select(action => action.Label));
        Assert.DoesNotContain("crash", answer.Text);
        Assert.DoesNotContain("updates", answer.Text);
        Assert.Contains("Pick your build", (await answer.Actions[0].Reply!()).Text);
    }

    [Fact]
    public void EveryFactSaysWhereItWasChecked()
    {
        using var file = typeof(HelpData).Assembly.GetManifestResourceStream("Core.Launcher.Help.answers.json")!;
        using var json = JsonDocument.Parse(file, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        var without = json.RootElement.GetProperty("answers").EnumerateArray()
            .Where(answer => !answer.TryGetProperty("chat", out _) && !(answer.TryGetProperty("source", out var source) && source.GetString()!.Length > 0))
            .Select(answer => answer.GetProperty("id").GetString()).ToList();
        Assert.Empty(without);
        Assert.All(Data.Quiz.Questions, question => Assert.NotEmpty(question.Source));
    }

    [Fact]
    public void EveryQuizQuestionHasThreeDifferentAnswers()
    {
        Assert.True(Data.Quiz.Questions.Length >= 60);
        Assert.Equal(Data.Quiz.Questions.Length, Data.Quiz.Questions.Select(question => question.Ask).Distinct().Count());
        Assert.All(Data.Quiz.Questions, question =>
        {
            Assert.Equal(2, question.Wrong.Length);
            Assert.Equal(3, question.Wrong.Append(question.Right).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.NotEmpty(question.Why);
        });
    }

    [Fact]
    public async Task TheQuizKeepsScoreAndRepeatsNothing()
    {
        var corey = CoreyHelpTests.Corey(new State());
        Assert.Contains("haven't started", (await corey.AskAsync("whats my quiz score", CancellationToken.None)).Text);
        var seen = new HashSet<string>();
        var asked = await corey.AskAsync("quiz me", CancellationToken.None);
        for (var number = 1; number <= Data.Quiz.Questions.Length; ++number)
        {
            Assert.True(seen.Add(asked.Text), asked.Text);
            Assert.Equal(3, asked.Actions.Count);
            var question = Data.Quiz.Questions.Single(question => question.Ask == asked.Text);
            var chosen = asked.Actions.Single(action => action.Label == (number % 2 == 1 ? question.Right : question.Wrong[0]));
            var answer = await chosen.Reply!();
            Assert.Contains(question.Why, answer.Text);
            Assert.EndsWith($"That's {(number + 1) / 2} of {number}.", answer.Text);
            // A second click on the same question doesn't count.
            Assert.Contains("done already", (await asked.Actions[0].Reply!()).Text);
            asked = await answer.Actions.Single(action => action.Label == "Next question").Reply!();
        }

        Assert.Contains(asked.Text, seen);
        Assert.Contains($"of {Data.Quiz.Questions.Length}", (await corey.AskAsync("stop the quiz", CancellationToken.None)).Text);
    }

    [Fact]
    public async Task AQuizAnswerCanBeTyped()
    {
        var corey = CoreyHelpTests.Corey(new State());
        var asked = (await corey.AskAsync("quiz me", CancellationToken.None)).Text;
        var question = Data.Quiz.Questions.Single(question => question.Ask == asked);
        // Something else still gets its own answer, and the question stays open.
        Assert.Contains("TCP 5595", (await corey.AskAsync("Which ports do I have to forward?", CancellationToken.None)).Text);
        var answer = await corey.AskAsync(question.Right.ToUpperInvariant() + "!", CancellationToken.None);
        Assert.Contains(question.Why, answer.Text);
        Assert.EndsWith("That's 1 of 1.", answer.Text);
    }

    [Fact]
    public async Task TellsHowToTypeACheat()
    {
        var own = await CoreyHelpTests.Corey(new State()).AskAsync("how do i give myself a weapon", CancellationToken.None);
        Assert.Contains("type: cheat giveweapon Scar. It gives you a weapon", own.Text);
        Assert.DoesNotContain("friend's backend", own.Text);
        Assert.Contains("if the host lets you", (await CoreyHelpTests.Corey(new State { OwnBackend = false }).AskAsync("god mode", CancellationToken.None)).Text);
        var old = new State { BuildVersion = new Version(8, 51), Build = "Fortnite 8.51" };
        Assert.Contains("not in 8.51", (await CoreyHelpTests.Corey(old).AskAsync("spawn henchmen", CancellationToken.None)).Text);
        Assert.All(Data.Commands, command => Assert.StartsWith(command.Name, command.Type));
    }

    [Fact]
    public void SuggestionsFollowWhatIsGoingOn()
    {
        var idle = new State { StreakDays = 5 };
        Assert.Contains("Where can I download a build?", CoreyHelpTests.Corey(new State { Build = null, BuildVersion = null, NeedsFix = true, Status = "No build" }).Suggestions);
        Assert.Equal("Why did my server stop?", CoreyHelpTests.Corey(new State { StreakDays = 5, ServerFailed = true }).Suggestions[0]);
        Assert.Contains("Show me my stats", CoreyHelpTests.Corey(new State { StreakDays = 5, JustPlayed = true }).Suggestions);
        Assert.Contains("Where are my replays?", CoreyHelpTests.Corey(new State { StreakDays = 5, JustPlayed = true }).Suggestions);
        Assert.Contains("What's new?", CoreyHelpTests.Corey(new State { StreakDays = 5, JustUpdated = true }).Suggestions);
        Assert.DoesNotContain("What's new?", CoreyHelpTests.Corey(idle).Suggestions);
    }

    [Fact]
    public async Task AQuestionThatWasAskedIsNotSuggestedAgain()
    {
        var corey = CoreyHelpTests.Corey(new State());
        var first = corey.Suggestions[0];
        await corey.AskAsync(first, CancellationToken.None);
        Assert.DoesNotContain(first, corey.Suggestions);
        Assert.Equal(4, corey.Suggestions.Count);
    }

    [Fact]
    public async Task SmallTalkHasSeveralAnswersAndNoneTwiceInARow()
    {
        var corey = CoreyHelpTests.Corey(new State());
        foreach (var entry in Data.Answers.Where(entry => entry is { Chat: true, Special: null }))
        {
            Assert.True(entry.Say!.Length > 1, entry.Id);
            var last = "";
            for (var time = 0; time < 8; ++time)
            {
                var text = (await corey.AskAsync(entry.Ask, CancellationToken.None)).Text;
                Assert.NotEqual(last, text);
                last = text;
            }
        }
    }
}
