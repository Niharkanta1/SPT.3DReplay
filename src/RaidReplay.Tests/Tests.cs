using RaidReplay.Core;
using Xunit;

namespace RaidReplay.Tests;

public class ReaderTests
{
    private static Replay Read(params string[] lines) => ReplayReader.Read(new StringReader(string.Join('\n', lines)));

    [Fact]
    public void A_raid_is_read()
    {
        Replay replay = Read(
            """{"t":"raid","version":"0.31.2","map":"Sandbox_high","started":"2026-12-29T12:13:36Z"}""",
            """{"t":"player","player":1,"you":true,"position":{"x":1,"y":2,"z":3},"time":1}""",
            """{"t":"spawn","bot":7,"type":"pmcUSEC","body":9,"time":2}""",
            """{"t":"bot","in":{"time":3,"botId":7,"position":{"x":10,"y":20,"z":30},"hasEnemy":true,"nativeLayer":"PmcUsec","nativeDecision":"shoot"},"time":3}""",
            """{"t":"bot","in":{"time":4,"botId":7,"position":{"x":12,"y":20,"z":30}},"owner":"Magpie","reason":"loot","time":4}""",
            """{"t":"shot","body":1,"position":{"x":1,"y":2,"z":3},"yaw":90,"reach":12,"time":5}""",
            """{"t":"shot","body":55,"time":5}""",
            """{"t":"gone","bot":7,"reason":"died","cause":"Bullet by Player (player 1), Head","time":6}""",
            """{"t":"something new","time":8}""",
            """{"t":"bot","in":{"ti""");
        Assert.Equal("Sandbox_high", replay.Map);
        Assert.Equal(8, replay.End);
        Actor you = replay.Actors[0], bot = replay.Actors[1];
        Assert.True(you.You);
        Assert.Equal(-1, you.Id);
        Assert.Equal("USEC 7", bot.Name);
        Assert.Equal([3, 10, 20, 30, 1, 0, 4, 12, 20, 30, 2, 1], bot.Points);
        Assert.Equal(["PmcUsec / shoot", "Magpie: loot"], bot.Texts);
        Assert.Equal(new Kill(6, 7, -1, "Bullet by Player, Head"), Assert.Single(replay.Kills));
        Assert.Equal([5, -1, 1, 2, 3, 90, 12], replay.Shots);
    }

    [Fact]
    public void Recordings_of_this_mod_are_read()
    {
        Replay replay = Read(
            """{"t":"raid","version":"0.2.0","map":"Interchange","started":"2026-12-29T12:13:36Z"}""",
            """{"t":"place","kind":"exit","name":"Emercom","position":{"x":1,"y":2,"z":3},"time":0}""",
            """{"t":"player","player":1,"you":true,"position":{"x":1,"y":2,"z":3},"time":0.5}""",
            """{"t":"spawn","bot":9,"body":9,"type":"assault","name":"Vasya","time":1}""",
            """{"t":"at","bot":9,"enemy":true,"position":{"x":4,"y":5,"z":6},"time":1}""",
            """{"t":"gone","bot":9,"reason":"died","cause":"Bullet by Player (player 1), Head","time":3}""");
        Actor bot = replay.Actors[1];
        Assert.Equal([1, 4, 5, 6, 1, 0], bot.Points);
        Assert.Equal(("Scav 9", "Vasya", "died", 3f), (bot.Name, bot.Nick, bot.Fate, bot.End));
        Assert.Equal(-1, Assert.Single(replay.Kills).By);
        Assert.Equal("Emercom", Assert.Single(replay.Places).Name);
    }

    [Fact]
    public void Standing_still_needs_few_points()
    {
        Replay replay = Read([.. Enumerable.Range(1, 60).Select(second => $$"""{"t":"player","player":1,"position":{"x":1,"y":2,"z":3},"time":{{second}}}""")]);
        Assert.Equal(12, replay.Actors[0].Points.Count / Replay.PointSize);
        Assert.Equal(60, replay.Actors[0].End);
    }

    [Theory]
    [InlineData(1, -1)]
    [InlineData(2, 0)]
    public void A_kill_by_a_human_belongs_to_the_only_one(int people, int killer)
    {
        Replay replay = Read([
            .. Enumerable.Range(1, people).Select(person => $$"""{"t":"player","player":{{person}},"time":1}"""),
            """{"t":"spawn","bot":7,"type":"assault","time":2}""",
            """{"t":"gone","bot":7,"reason":"died","cause":"Bullet by a human, Head","time":6}"""]);
        Assert.Equal(killer, Assert.Single(replay.Kills).By);
    }

    [Theory]
    [InlineData("pmcBEAR", "BEAR", "BEAR")]
    [InlineData("bossKilla", "Boss", "Killa")]
    [InlineData("followerBully", "Guard", "Guard")]
    [InlineData("marksman", "Scav", "Sniper scav")]
    public void Types_have_names(string type, string kind, string name)
    {
        Assert.Equal(kind, Kinds.Of(type));
        Assert.Equal(name, Kinds.NameOf(kind, type));
    }
}

public class ProfileTests
{
    [Fact]
    public void A_bot_keeps_its_skills_and_gear()
    {
        const string Lines = """
            {"t":"spawn","bot":3,"type":"pmcBEAR","time":1}
            {"t":"character","bot":3,"profile":"Cautious","skill":{"reaction":96.5},"time":1}
            {"t":"profile","bot":3,"level":14,"gear":[{"slot":"Backpack","name":"</script>"}],"time":1}
            {"t":"at","bot":3,"position":{"x":1,"y":2,"z":3},"time":2}
            """;
        Actor bot = ReplayReader.Read(new StringReader(Lines)).Actors.Single();
        Assert.Equal("Cautious", bot.Character!.Value.GetProperty("profile").GetString());
        Assert.Equal(14, bot.Profile!.Value.GetProperty("level").GetInt32());
    }
}

public sealed class LibraryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Only_known_files_are_found()
    {
        string maps = Path.Combine(_folder, "maps");
        Directory.CreateDirectory(Path.Combine(maps, "sandbox"));
        File.WriteAllText(Path.Combine(maps, "sandbox", "model.json"), "{}");
        File.WriteAllText(Path.Combine(maps, "secret.txt"), "");
        File.WriteAllText(Path.Combine(_folder, "20261229-174335-raid1-Sandbox_high.jsonl.gz"), "");
        File.WriteAllText(Path.Combine(_folder, "20261229-184335-raid2-Interchange.jsonl"), "");
        File.WriteAllText(Path.Combine(_folder, "other.jsonl"), "");
        var library = new Library([new(_folder, true), new(Path.Combine(_folder, "missing"), false)], maps);
        Assert.Equal(["Interchange", "Sandbox_high"], library.List().Select(raid => raid.Map));
        Assert.Equal([false, true], library.List().Select(raid => raid.Model));
        Assert.NotNull(library.Find("20261229-174335-raid1-Sandbox_high"));
        Assert.Null(library.Find("other"));
        Assert.Null(library.Find("../20261229-174335-raid1-Sandbox_high"));
        Assert.NotNull(library.ModelFile("sandbox", "model.json"));
        Assert.Null(library.ModelFile("sandbox", "../secret.txt"));
        Assert.Null(library.ModelFile("..", "model.json"));
    }

    [Fact]
    public void Deleting_takes_only_the_files_of_that_raid()
    {
        const string Raid = "20261229-174335-raid1-Sandbox";
        string[] stay = [Raid + "_high.jsonl.gz", "20261229-174335-raid11-Sandbox.jsonl", "other.jsonl"];
        foreach (string file in (string[])[Raid + ".jsonl.gz", Raid + ".md", Raid + "-freeze.txt", .. stay])
        {
            File.WriteAllText(Path.Combine(_folder, file), "# Outrider 0.1: x\nlength: 90 s\nBots spawned: 7");
        }

        var library = new Library([new(_folder, true)], _folder);
        RaidEntry entry = library.List().Single(raid => raid.Name == Raid);
        Assert.Equal((true, 90f, 7), (entry.Shared, entry.Seconds, entry.Bots));
        Assert.Equal(0, library.Delete(["*", "../" + Raid, "other", "20261229"]).Deleted);
        RaidRemoval result = library.Delete([Raid, Raid]);
        Assert.Equal((1, entry.Bytes, 0), (result.Deleted, result.Bytes, result.Failed.Count));
        Assert.Equal(stay.Order(StringComparer.Ordinal), Directory.GetFiles(_folder).Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_raid_that_is_being_recorded_stays_whole()
    {
        const string Raid = "20261229-174335-raid1-Sandbox";
        File.WriteAllText(Path.Combine(_folder, Raid + ".md"), "");
        using FileStream recording = File.Create(Path.Combine(_folder, Raid + ".jsonl"));
        var library = new Library([new(_folder, false)], _folder);
        Assert.Equal([Raid], library.Delete([Raid]).Failed);
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }
}

public class PageTests
{
    [Fact]
    public void Recorded_text_cannot_end_the_script()
    {
        string page = Pages.Replay("/data/</script><b>", "/maps/sandbox", "/home");
        Assert.DoesNotContain("</script><b>", page);
        Assert.DoesNotContain("__DATA__", page);
        Assert.DoesNotContain("/*SCRIPT*/", page);
        Assert.DoesNotContain("__DATA__", Pages.List([], true, _ => null, "/maps/", null));
    }
}
