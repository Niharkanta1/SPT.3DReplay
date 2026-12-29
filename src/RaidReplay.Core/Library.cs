using System.Globalization;
using System.Text.RegularExpressions;

namespace RaidReplay.Core;

/// <param name="Bytes">Size of all its files together.</param>
/// <param name="Shared">Outrider made it, so it also stands in the list of that mod.</param>
/// <param name="Seconds">Length, or 0 when no report tells it.</param>
public sealed record RaidEntry(string Name, DateTime Started, string Map, long Bytes, bool Model, bool Shared, float Seconds, int Bots);

/// <param name="Failed">Raids that still have files, for example because one is being recorded.</param>
public sealed record RaidRemoval(int Deleted, long Bytes, IReadOnlyList<string> Failed);

/// <param name="Shared">The folder belongs to Outrider.</param>
public sealed record RaidFolder(string Path, bool Shared);

/// <summary>Finds recordings and map models, and deletes raids. It only touches files whose names have the known form, directly in its folders.</summary>
public sealed partial class Library(IReadOnlyList<RaidFolder> recordings, string maps)
{
    [GeneratedRegex(@"^((\d{8}-\d{6})-raid\d+-([A-Za-z0-9_]+))\.jsonl(\.gz)?$")]
    private static partial Regex Recording();

    [GeneratedRegex(@"^(model\.json|(outside|floor-?\d+)\.(jpg|heights\.gz|kinds\.gz|plan\.gz))$")]
    private static partial Regex ModelFile();

    [GeneratedRegex("^[a-z0-9_]+$")]
    private static partial Regex MapName();

    /// <summary>Newest first.</summary>
    public IReadOnlyList<RaidEntry> List() =>
        [.. Files().Select(found => new RaidEntry(found.Name, found.Started, found.Map, FilesOf(found.Name).Sum(Size), ModelOf(found.Map) is not null, found.Shared, 0, 0)).DistinctBy(raid => raid.Name).OrderByDescending(raid => raid.Started).Select(AddFacts)];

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
    public string? ModelOf(string map)
    {
        string name = Variant().Replace(map.ToLowerInvariant(), "");
        return MapName().IsMatch(name) && File.Exists(Path.Combine(maps, name, "model.json")) ? name : null;
    }

    /// <returns>A file of a model, or null.</returns>
    public string? ModelFile(string map, string file) =>
        MapName().IsMatch(map) && ModelFile().IsMatch(file) && Path.Combine(maps, map, file) is var path && File.Exists(path) ? path : null;

    [GeneratedRegex("_(high|start|day|night)$")]
    private static partial Regex Variant();

    [GeneratedRegex(@"^\d{8}-\d{6}-raid\d+-[A-Za-z0-9_]+$")]
    private static partial Regex WholeName();

    [GeneratedRegex(@"length: (\d+) s|Bots spawned: (\d+)")]
    private static partial Regex Facts();

    /// <summary>The recording and what else belongs to the raid, such as Outrider's report.</summary>
    private FileInfo[] FilesOf(string raid) =>
        !WholeName().IsMatch(raid) ? [] :
        [.. recordings.Where(folder => Directory.Exists(folder.Path)).SelectMany(folder => new DirectoryInfo(folder.Path).EnumerateFiles(raid + "*")).Where(file => file.Name[raid.Length..] is ['.' or '-', ..])];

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

    /// <summary>Outrider's report tells the length and the bots in its first lines.</summary>
    private RaidEntry AddFacts(RaidEntry raid)
    {
        try
        {
            foreach (Match fact in FilesOf(raid.Name).Where(file => file.Extension == ".md").Take(1).SelectMany(file => File.ReadLines(file.FullName).Take(6)).SelectMany(line => Facts().Matches(line)))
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

    private IEnumerable<(string Name, DateTime Started, string Map, FileInfo File, bool Shared)> Files()
    {
        foreach (RaidFolder folder in recordings.Where(folder => Directory.Exists(folder.Path)))
        {
            foreach (FileInfo file in new DirectoryInfo(folder.Path).EnumerateFiles("*.jsonl*"))
            {
                Match match = Recording().Match(file.Name);
                if (match.Success && DateTime.TryParseExact(match.Groups[2].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime started))
                {
                    yield return (match.Groups[1].Value, started, match.Groups[3].Value, file, folder.Shared);
                }
            }
        }
    }
}
