using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace RaidReplay.Core;

/// <param name="Bytes">Size of all its files together.</param>
/// <param name="Seconds">Length, or 0 when no report tells it.</param>
public sealed record RaidEntry(string Name, DateTime Started, string Map, long Bytes, bool Model, float Seconds, int Bots)
{
    /// <summary>Whose raid it was. The recording of a headless client has everybody who played.</summary>
    public IReadOnlyList<string> Players { get; init; } = [];
}

/// <param name="Failed">Raids that still have files, for example because one is being recorded.</param>
public sealed record RaidRemoval(int Deleted, long Bytes, IReadOnlyList<string> Failed);

/// <summary>Finds recordings and map models, and deletes raids. It only touches files whose names have the known form, directly in its folders.</summary>
public sealed partial class Library(IReadOnlyList<string> recordings, string maps, string paper = "")
{
    [GeneratedRegex(@"^((\d{8}-\d{6})-raid\d+-([A-Za-z0-9_]+))\.jsonl(\.gz)?$")]
    private static partial Regex Recording();

    [GeneratedRegex(@"^(model\.json|map\.json|labels\.json|(outside|floor-?\d+)\.(jpg|heights\.gz|kinds\.gz|plan\.gz))$")]
    private static partial Regex ModelFile();

    [GeneratedRegex(@"^(map\.json|(outside|floor-?\d+)\.jpg)$")]
    private static partial Regex PaperFile();

    [GeneratedRegex(@"""time""\s*:\s*(\d+)")]
    private static partial Regex Time();

    /// <summary>Everybody is in the raid by then. Reading on would take too long for a list.</summary>
    private const int NamesWithin = 60;

    /// <summary>A finished recording does not change, so its names are read once.</summary>
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _players = [];

    [GeneratedRegex("^[a-z0-9_]+$")]
    private static partial Regex MapName();

    /// <summary>Newest first.</summary>
    public IReadOnlyList<RaidEntry> List() =>
        [.. Files().Select(found => new RaidEntry(found.Name, found.Started, found.Map, FilesOf(found.Name).Sum(Size), ModelOf(found.Map) is not null, 0, 0)).DistinctBy(raid => raid.Name).OrderByDescending(raid => raid.Started).Select(AddFacts).Select(raid => raid with { Players = PlayersOf(raid.Name) })];

    /// <returns>The file of a raid, or null.</returns>
    public string? Find(string raid) => Files().Where(found => found.Name == raid).Select(found => found.File.FullName).FirstOrDefault();

    /// <summary>Deletes all files of these raids for good.</summary>
    public RaidRemoval Delete(IEnumerable<string> raids)
    {
        (int deleted, long bytes) = (0, 0);
        var failed = new List<string>();
        foreach (string raid in raids.Distinct())
        {
            // The recording goes first: when it is in use, the raid is not over and everything stays.
            FileInfo[] files = [.. FilesOf(raid).OrderByDescending(file => Recording().IsMatch(file.Name))];
            try
            {
                foreach (FileInfo file in files)
                {
                    long size = file.Length;
                    file.Delete();
                    bytes += size;
                }

                deleted += files.Length > 0 ? 1 : 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failed.Add(raid);
            }
        }

        return new RaidRemoval(deleted, bytes, failed);
    }

    /// <summary>The folder name of the model for a map of the game, or null when there is none. Variants of a map share one.</summary>
    public string? ModelOf(string map) => Named(map, maps, "model.json");

    /// <summary>The same for the realistic pictures from above.</summary>
    public string? PicturesOf(string map) => Named(map, maps, "map.json");

    /// <summary>The same for the maps drawn on paper.</summary>
    public string? PaperOf(string map) => Named(map, paper, "map.json");

    private static string? Named(string map, string folder, string file)
    {
        string name = Variant().Replace(map.ToLowerInvariant(), "");
        return MapName().IsMatch(name) && File.Exists(Path.Combine(folder, name, file)) ? name : null;
    }

    /// <returns>A file of a model, or null.</returns>
    public string? ModelFile(string map, string file) =>
        MapName().IsMatch(map) && ModelFile().IsMatch(file) && Path.Combine(maps, map, file) is var path && File.Exists(path) ? path : null;

    /// <returns>A file of a paper map, or null.</returns>
    public string? PaperSheet(string map, string file) =>
        MapName().IsMatch(map) && PaperFile().IsMatch(file) && Path.Combine(paper, map, file) is var path && File.Exists(path) ? path : null;

    [GeneratedRegex("_(high|start|day|night)$")]
    private static partial Regex Variant();

    [GeneratedRegex(@"^\d{8}-\d{6}-raid\d+-[A-Za-z0-9_]+$")]
    private static partial Regex WholeName();

    [GeneratedRegex(@"length: (\d+) s|Bots spawned: (\d+)")]
    private static partial Regex Facts();

    /// <summary>The recording and what else belongs to the raid, such as Outrider's report.</summary>
    private FileInfo[] FilesOf(string raid) =>
        !WholeName().IsMatch(raid) ? [] :
        [.. recordings.Where(Directory.Exists).SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles(raid + "*")).Where(file => file.Name[raid.Length..] is ['.' or '-', ..])];

    private static long Size(FileInfo file)
    {
        try
        {
            return file.Length;
        }
        catch (IOException)
        {
            return 0; // Deleted at this moment.
        }
    }

    /// <summary>Outrider's report, or the small file that the recorder of this mod adds, tells the length and the bots in its first lines.</summary>
    private RaidEntry AddFacts(RaidEntry raid)
    {
        try
        {
            foreach (Match fact in FilesOf(raid.Name).Where(file => file.Name == raid.Name + ".md" || file.Name == raid.Name + ".txt").Take(1).SelectMany(file => File.ReadLines(file.FullName).Take(6)).SelectMany(line => Facts().Matches(line)))
            {
                raid = fact.Groups[1].Success ? raid with { Seconds = float.Parse(fact.Groups[1].Value, CultureInfo.InvariantCulture) } : raid with { Bots = int.Parse(fact.Groups[2].Value, CultureInfo.InvariantCulture) };
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The list then shows less about it.
        }

        return raid;
    }

    private IReadOnlyList<string> PlayersOf(string raid)
    {
        if (_players.TryGetValue(raid, out IReadOnlyList<string>? known))
        {
            return known;
        }

        try
        {
            if (Find(raid) is not { } file)
            {
                return [];
            }

            IReadOnlyList<string> names = ReadPlayers(file);
            if (file.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                _players[raid] = names;
            }

            return names;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return []; // It is being recorded, or broken.
        }
    }

    private static IReadOnlyList<string> ReadPlayers(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Stream plain = file.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(stream, CompressionMode.Decompress) : stream;
        using var reader = new StreamReader(plain);
        var names = new List<string>();
        while (reader.ReadLine() is { } line && !(Time().Match(line) is { Success: true } time && int.TryParse(time.Groups[1].Value, out int second) && second > NamesWithin))
        {
            if (Cleaner.PlayerIn(line) is not { Length: > 0 } name)
            {
                continue;
            }

            // Recordings of 0.7.0 call bots players when somebody joined a raid, so the own name decides.
            if (line.Contains("\"you\":true", StringComparison.Ordinal))
            {
                return [name];
            }

            names.Add(name);
        }

        return [.. names.Distinct()];
    }

    private IEnumerable<(string Name, DateTime Started, string Map, FileInfo File)> Files()
    {
        foreach (string folder in recordings.Where(Directory.Exists))
        {
            foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles("*.jsonl*"))
            {
                Match match = Recording().Match(file.Name);
                if (match.Success && DateTime.TryParseExact(match.Groups[2].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime started))
                {
                    yield return (match.Groups[1].Value, started, match.Groups[3].Value, file);
                }
            }
        }
    }
}
