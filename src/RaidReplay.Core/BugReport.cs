using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace RaidReplay.Core;

/// <summary>One file with everything that helps to find an error in a raid: the recording, Outrider's report, logs, settings and versions.</summary>
/// <param name="games">Folders of the game and of headless clients.</param>
/// <param name="mods">The folder of the server's mods.</param>
/// <param name="serverLogs">The folder of the server's logs.</param>
public sealed partial class BugReport(IReadOnlyList<string> games, string mods, string serverLogs)
{
    /// <summary>GitHub takes files up to 25 MB, and logs become a tenth in the archive.</summary>
    private const int LogStart = 2_000_000;
    private const int LogEnd = 6_000_000;

    /// <summary>A headless client starts its raid before the players, and its report has its own time.</summary>
    private static readonly TimeSpan SameRaid = TimeSpan.FromMinutes(5);
    private static readonly string[] Settings = ["com.deadwolf.outrider.cfg", "com.deadwolf.outrider3dreplay.cfg", "com.deadwolf.papermaps.cfg", "Outrider.hotzones.json"];

    /// <param name="recording">Its file.</param>
    /// <param name="moment">Second of the raid that the user was looking at, or null.</param>
    public byte[] Make(RaidEntry raid, string recording, float? moment)
    {
        var missing = new List<string>();
        Cleaner cleaner = new([Environment.UserName, Environment.MachineName], Lines(recording).Select(Cleaner.PlayerIn).OfType<string>().Distinct());
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true, Encoding.UTF8))
        {
            Try("the recording", missing, () =>
            {
                using var packed = new GZipStream(archive.CreateEntry($"{raid.Name}.jsonl.gz", CompressionLevel.NoCompression).Open(), CompressionLevel.Optimal);
                using var writer = new StreamWriter(packed);
                foreach (string line in Lines(recording))
                {
                    writer.Write(cleaner.Line(line));
                    writer.Write('\n');
                }
            });

            bool anyReport = false;
            foreach (string game in games)
            {
                string name = games.Count == 1 ? "" : $"{FolderName(game)}/", inside = Path.Combine(game, "BepInEx");
                foreach (string file in Reports(Path.Combine(inside, "Outrider", "reports"), raid))
                {
                    anyReport = true;
                    Add(archive, name + Path.GetFileName(file), file, cleaner, missing);
                }

                if (LogOf(game, raid.Started) is { } log)
                {
                    Add(archive, name + "LogOutput.log", log, cleaner, missing);
                }
                else
                {
                    missing.Add($"the log of {FolderName(game)}: the game was started again since that raid, or was not used for it");
                }

                foreach (string file in Settings.Select(setting => Path.Combine(inside, "config", setting)).Where(File.Exists))
                {
                    Add(archive, $"{name}config/{Path.GetFileName(file)}", file, cleaner, missing);
                }
            }

            if (!anyReport)
            {
                missing.Add("Outrider's report: not installed, or the raid did not end normally");
            }

            if (Path.Combine(mods, "Outrider", "config.json") is var server && File.Exists(server))
            {
                Add(archive, "server/Outrider-config.json", server, cleaner, missing);
            }

            if (Path.Combine(serverLogs, FormattableString.Invariant($"spt{raid.Started:yyyyMMdd}.log")) is var today && File.Exists(today))
            {
                Try("the server log", missing, () => Write(archive, "server/problems.log", cleaner.Text(string.Join('\n', Problems(today)))));
            }

            // Not cleaned: it has no addresses, but versions that look like them.
            Write(archive, "info.txt", Info(raid, moment, missing));
        }

        return memory.ToArray();
    }

    /// <summary>The log that was being written during the raid. The game keeps only the last ones, so an older raid has none.</summary>
    private static string? LogOf(string game, DateTime raid)
    {
        DateTime[] launches = [.. Folders(Path.Combine(game, "Logs")).Select(LaunchOf).OfType<DateTime>().Order()];
        if (launches.Length > 0 && launches[0] > raid)
        {
            return null;
        }

        DateTime? next = launches.Where(launch => launch > raid).Select(launch => (DateTime?)launch).FirstOrDefault();
        return new[] { "LogOutput.log", "LogOutput_prev.log" }.Select(name => new FileInfo(Path.Combine(game, "BepInEx", name)))
            .Where(file => file.Exists && file.LastWriteTime >= raid && (next is null || file.LastWriteTime <= next.Value.AddMinutes(1)))
            .OrderBy(file => file.LastWriteTime).FirstOrDefault()?.FullName;
    }

    private static DateTime? LaunchOf(string folder) =>
        Launch().Match(Path.GetFileName(folder)) is { Success: true } found && DateTime.TryParseExact(found.Groups[1].Value, "yyyy.MM.dd_H-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time) ? time : null;

    /// <summary>Outrider's report of the same raid and what it wrote about a freeze. Memory dumps stay out: nobody can clean them.</summary>
    private static IEnumerable<string> Reports(string folder, RaidEntry raid)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var near = Directory.EnumerateFiles(folder).Select(file => (File: file, Name: Report().Match(Path.GetFileName(file))))
            .Where(entry => entry.Name.Success && entry.Name.Groups[3].Value.Equals(raid.Map, StringComparison.OrdinalIgnoreCase))
            .Select(entry => (entry.File, Raid: entry.Name.Groups[1].Value, Apart: (DateTime.ParseExact(entry.Name.Groups[2].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) - raid.Started).Duration()))
            .Where(entry => entry.Apart <= SameRaid).ToArray();
        string? nearest = near.OrderBy(entry => entry.Apart).Select(entry => entry.Raid).FirstOrDefault();
        return near.Where(entry => entry.Raid == nearest).Select(entry => entry.File);
    }

    private static IEnumerable<string> Problems(string log) => Shared(log).Where(line => Problem().IsMatch(line)).TakeLast(3000);

    private string Info(RaidEntry raid, float? moment, List<string> missing)
    {
        var text = new StringBuilder();
        text.AppendLine("Bug report of Outrider 3D Replay " + ModInfo.Version).AppendLine();
        text.AppendLine("Raid: " + raid.Name).AppendLine("Map: " + raid.Map);
        text.AppendLine(FormattableString.Invariant($"Length: {raid.Seconds:F0} s"));
        if (moment is { } second)
        {
            text.AppendLine(FormattableString.Invariant($"Moment shown when this was made: {(int)second / 60}:{(int)second % 60:00} ({second:F0} s)"));
        }

        text.AppendLine($"System: {Environment.OSVersion}, {Environment.ProcessorCount} logical processors, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1_000_000_000} GB of memory");
        text.AppendLine().AppendLine("Missing:");
        missing.DefaultIfEmpty("nothing").ToList().ForEach(line => text.AppendLine("- " + line));
        foreach (string game in games)
        {
            text.AppendLine().AppendLine($"Plugins in {FolderName(game)}:");
            string plugins = Path.Combine(game, "BepInEx", "plugins");
            foreach (string file in (Directory.Exists(plugins) ? Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories) : []).Order(StringComparer.OrdinalIgnoreCase))
            {
                text.AppendLine($"- {Path.GetRelativePath(plugins, file)} {FileVersionInfo.GetVersionInfo(file).FileVersion}");
            }
        }

        text.AppendLine().AppendLine("Server mods:");
        Folders(mods).Select(Path.GetFileName).ToList().ForEach(name => text.AppendLine("- " + name));
        return text.ToString();
    }

    private static void Add(ZipArchive archive, string name, string file, Cleaner cleaner, List<string> missing) =>
        Try(name, missing, () => Write(archive, name, cleaner.Text(Read(file))));

    private static void Try(string what, List<string> missing, Action work)
    {
        try
        {
            work();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            missing.Add($"{what}: {error.GetType().Name}, perhaps in use");
        }
    }

    private static void Write(ZipArchive archive, string name, string text)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name, CompressionLevel.Optimal).Open());
        writer.Write(text);
    }

    /// <summary>A long file without its middle. The game may still be writing it.</summary>
    private static string Read(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length <= LogStart + LogEnd)
        {
            return new StreamReader(stream).ReadToEnd();
        }

        byte[] first = new byte[LogStart], last = new byte[LogEnd];
        stream.ReadExactly(first);
        stream.Seek(-LogEnd, SeekOrigin.End);
        stream.ReadExactly(last);

        // Whole lines only, so that no half address slips past the cleaner.
        string start = Encoding.UTF8.GetString(first), end = Encoding.UTF8.GetString(last);
        return start[..(start.LastIndexOf('\n') + 1)] + "\n[... the middle is left out ...]\n" + end[(end.IndexOf('\n') + 1)..];
    }

    private static IEnumerable<string> Lines(string recording)
    {
        using var stream = new FileStream(recording, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Stream plain = recording.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(stream, CompressionMode.Decompress) : stream;
        using var reader = new StreamReader(plain);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    private static IEnumerable<string> Shared(string file)
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    private static string[] Folders(string folder) => Directory.Exists(folder) ? [.. Directory.GetDirectories(folder).Order(StringComparer.OrdinalIgnoreCase)] : [];

    private static string FolderName(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));

    [GeneratedRegex(@"^log_(\d{4}\.\d{2}\.\d{2}_\d{1,2}-\d{2}-\d{2})")]
    private static partial Regex Launch();

    [GeneratedRegex(@"^((\d{8}-\d{6})-raid\d+-([A-Za-z0-9_]+?))(-freeze\.txt|\.md)$")]
    private static partial Regex Report();

    [GeneratedRegex(@"\[(Warning|Error|Critical|Fatal)\]|Outrider|PaperMaps|^\s+at |Exception")]
    private static partial Regex Problem();
}
