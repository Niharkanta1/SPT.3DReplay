using System.Text.RegularExpressions;

namespace RaidReplay.Core;

/// <summary>
/// Takes out of a bug report what nobody else needs to know: addresses, the user of the computer and the names of real players.
/// Fika writes the public address of the player into the log.
/// </summary>
public sealed partial class Cleaner
{
    private const int ShortestName = 3;
    private readonly List<(Regex Name, string Instead)> _names = [];

    /// <param name="own">Names of the computer and its user.</param>
    /// <param name="players">Names of real players.</param>
    public Cleaner(IEnumerable<string> own, IEnumerable<string> players)
    {
        foreach (string name in own.Where(name => name.Length >= ShortestName).Distinct())
        {
            _names.Add((Whole(name), "<user>"));
        }

        int number = 0;
        foreach (string name in players.Where(name => name.Length > 0).Distinct())
        {
            // A shorter one would also hit ordinary words. In the recording it goes anyway.
            string instead = $"Player {++number}";
            Players.Add(name, instead);
            if (name.Length >= ShortestName)
            {
                _names.Add((Whole(name), instead));
            }
        }
    }

    public Dictionary<string, string> Players { get; } = [];

    /// <summary>For logs, reports and settings.</summary>
    public string Text(string text)
    {
        text = HomeFolder().Replace(text, "$1<user>");
        text = Six().Replace(text, "<address>");
        text = Four().Replace(text, found => IsHarmless(found.Value) ? found.Value : "<address>");
        return _names.Aggregate(text, (now, name) => name.Name.Replace(now, name.Instead));
    }

    /// <summary>For one line of a recording, where names stand in quotes.</summary>
    public string Line(string line)
    {
        // Most lines have no name, and there are tens of thousands.
        return Players.Count == 0 || !line.Contains("\"name\"", StringComparison.Ordinal) ? line
            : NameField().Replace(line, found => Players.TryGetValue(Regex.Unescape(found.Groups[2].Value), out string? instead) ? $"{found.Groups[1].Value}\"{instead}\"" : found.Value);
    }

    /// <summary>The name of a real player in a line of a recording, or null.</summary>
    public static string? PlayerIn(string line) =>
        PlayerLine().IsMatch(line) && NameField().Match(line) is { Success: true } found ? Regex.Unescape(found.Groups[2].Value) : null;

    /// <summary>The own computer, and versions of programs such as 5.0.0.0, which look like addresses.</summary>
    private static bool IsHarmless(string address) => address.StartsWith("127.", StringComparison.Ordinal) || address is "0.0.0.0" || VersionLike().IsMatch(address);

    private static Regex Whole(string name) => new($@"(?<!\w){Regex.Escape(name)}(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"([A-Za-z]:[\\/]+Users[\\/]+)[^\\/:""\r\n]+", RegexOptions.IgnoreCase)]
    private static partial Regex HomeFolder();

    [GeneratedRegex(@"(?<![\w.])\d{1,3}(?:\.\d{1,3}){3}(?![\w]|\.\d|-\d)")]
    private static partial Regex Four();

    [GeneratedRegex(@"(?<![\w:])(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4}){3,7}|[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*::(?:[0-9a-f]{1,4}(?::[0-9a-f]{1,4})*)?)(?![\w:])", RegexOptions.IgnoreCase)]
    private static partial Regex Six();

    [GeneratedRegex(@"^\d\.\d{1,3}\.\d{1,3}\.0$")]
    private static partial Regex VersionLike();

    [GeneratedRegex(@"""t""\s*:\s*""player""")]
    private static partial Regex PlayerLine();

    [GeneratedRegex(@"(""name""\s*:\s*)""((?:[^""\\]|\\.)*)""")]
    private static partial Regex NameField();
}
