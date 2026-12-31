using System.IO.Compression;
using RaidReplay.Core;
using Xunit;

public sealed class BugReportTests : IDisposable
{
    private const string Raid = "20261231-130321-raid1-RezervBase";
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("IPs: 203.0.113.39; 2001:db8:8fd2:4162:2b2d:31a8:aa8b:a622; 192.168.1.2:25565", "IPs: <address>; <address>; <address>:25565")]
    [InlineData("[fe80::1] and ::1", "[<address>] and ::1")]
    [InlineData("5.62.10.7", "<address>")]
    [InlineData("https://127.0.0.1:6969 0.0.0.0", "https://127.0.0.1:6969 0.0.0.0")]
    [InlineData("Fika 3.0.0.0, prepatch 5.0.0.0, build 1.3.5.1-48982, Major: 1.3.5.1.48982", "Fika 3.0.0.0, prepatch 5.0.0.0, build 1.3.5.1-48982, Major: 1.3.5.1.48982")]
    [InlineData("12:31:16 GenericMethod::GetMethod Class::Add", "12:31:16 GenericMethod::GetMethod Class::Add")]
    [InlineData(@"C:\Users\Jane Doe\AppData, C:/Users/jane/x", @"C:\Users\<user>\AppData, C:/Users/<user>/x")]
    [InlineData("JANEPC says hi to Bob, Bobby and ab", "<user> says hi to Player 1, Bobby and ab")]
    public void Private_things_are_taken_out(string text, string expected) => Assert.Equal(expected, new Cleaner(["janepc", "x"], ["Bob", "ab"]).Text(text));

    [Fact]
    public void A_report_has_all_that_belongs_to_the_raid_and_no_names()
    {
        string game = Game("SPT", "log_2026.12.31_12-56-55_1.3"), headless = Game("Headless", "log_2026.12.31_12-56-27_1.3"), mods = Path.Combine(_folder, "mods"), logs = Path.Combine(_folder, "serverlogs");
        string recording = Path.Combine(_folder, Raid + ".jsonl.gz");
        using (var writer = new StreamWriter(new GZipStream(File.Create(recording), CompressionLevel.Fastest)))
        {
            writer.Write("{\"t\":\"player\",\"you\":true,\"name\":\"Secret\\u00e9\",\"time\":0}\n{\"t\":\"spawn\",\"name\":\"Ivan\"}\n");
        }

        Put(Path.Combine(headless, "BepInEx", "Outrider", "reports", "20261231-130256-raid1-RezervBase.md"), "report");
        Put(Path.Combine(headless, "BepInEx", "Outrider", "reports", "20261231-120256-raid1-RezervBase.md"), "older");
        Put(Path.Combine(headless, "BepInEx", "Outrider", "reports", "20261231-130256-raid1-RezervBase-freeze.dmp"), "memory");
        Log(game, "LogOutput.log", "Secreté joined from 8.8.8.8", new DateTime(2026, 12, 31, 13, 23, 0));
        Directory.CreateDirectory(Path.Combine(headless, "Logs", "log_2026.12.31_13-23-20_1.3"));
        Log(headless, "LogOutput.log", "a later start", new DateTime(2026, 12, 31, 14, 0, 0));
        Log(headless, "LogOutput_prev.log", "the right one", new DateTime(2026, 12, 31, 13, 23, 10));
        Put(Path.Combine(mods, "Outrider", "config.json"), "{}");
        Put(Path.Combine(logs, "spt20261231.log"), "[Information] fine\n[Error] bad");

        var raid = new RaidEntry(Raid, new DateTime(2026, 12, 31, 13, 3, 21), "RezervBase", 1, true, 1158, 0);
        using var archive = new ZipArchive(new MemoryStream(new BugReport([game, headless], mods, logs).Make(raid, recording, 125)));
        string Text(string name)
        {
            using var reader = new StreamReader(archive.GetEntry(name)!.Open());
            return reader.ReadToEnd();
        }

        Assert.Equal([Raid + ".jsonl.gz", "Headless/20261231-130256-raid1-RezervBase.md", "Headless/LogOutput.log", "SPT/LogOutput.log", "info.txt", "server/Outrider-config.json", "server/problems.log"],
            archive.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));
        Assert.Equal("Player 1 joined from <address>", Text("SPT/LogOutput.log"));
        Assert.Equal("the right one", Text("Headless/LogOutput.log"));
        Assert.Equal("[Error] bad", Text("server/problems.log"));
        Assert.Contains("2:05", Text("info.txt"));
        Assert.Contains("- nothing", Text("info.txt"));
        using var lines = new StreamReader(new GZipStream(archive.GetEntry(Raid + ".jsonl.gz")!.Open(), CompressionMode.Decompress));
        Assert.Equal("{\"t\":\"player\",\"you\":true,\"name\":\"Player 1\",\"time\":0}\n{\"t\":\"spawn\",\"name\":\"Ivan\"}\n", lines.ReadToEnd());
    }

    private string Game(string name, string launch)
    {
        string game = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.Combine(game, "Logs", launch));
        return game;
    }

    private static void Log(string game, string name, string text, DateTime written)
    {
        string file = Path.Combine(game, "BepInEx", name);
        Put(file, text);
        File.SetLastWriteTime(file, written);
    }

    private static void Put(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
