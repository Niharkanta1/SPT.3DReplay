using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RaidReplay.Core;

/// <summary>Reads a recording of Outrider or of this mod: one JSON object per line, "t" says what it is. Unknown lines and fields are skipped.</summary>
public static partial class ReplayReader
{
    /// <summary>What a bot was doing, for the colour of its track.</summary>
    private const int Calm = 0, Fighting = 1, Led = 2;

    /// <summary>Recordings name no person, so a kill has a killer only when there is just one.</summary>
    private const string Human = "by a human";
    private const float LeastMove = 0.4f;
    private const float LongestGap = 5;

    [GeneratedRegex(@"\s*\(player (\d+)\)")]
    private static partial Regex KillerBody();

    public static Replay Load(string file)
    {
        // Another program may still be writing it.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using Stream plain = file.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(stream, CompressionMode.Decompress) : stream;
        using var reader = new StreamReader(plain);
        return Read(reader);
    }

    public static Replay Read(TextReader reader)
    {
        var replay = new Replay();
        var bots = new Dictionary<int, Actor>();
        var people = new Dictionary<int, Actor>();
        var bodies = new Dictionary<int, int>();
        var shots = new List<(float Time, int Body, Spot At, float Yaw, float Reach)>();
        var deaths = new List<(float Time, int Bot, string Cause)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                // The last line of a recording that ended with a crash is cut off.
                continue;
            }

            using (document)
            {
                JsonElement record = document.RootElement;
                float time = Number(record, "time");
                replay.End = Math.Max(replay.End, time);
                switch (Text(record, "t"))
                {
                    case "raid":
                        replay.Map = Text(record, "map");
                        replay.Version = Text(record, "version");
                        replay.Started = record.TryGetProperty("started", out JsonElement started) && started.TryGetDateTime(out DateTime when) ? when : default;
                        break;
                    case "spawn":
                        int id = Whole(record, "bot");
                        string type = Text(record, "type"), kind = Kinds.Of(type);
                        bots[id] = new Actor { Id = id, Kind = kind, Type = type, Name = $"{Kinds.NameOf(kind, type)} {id}", Nick = Text(record, "name"), Start = time };
                        if (Whole(record, "body") is not 0 and var body)
                        {
                            bodies[body] = id;
                        }

                        break;
                    case "bot" when record.TryGetProperty("in", out JsonElement seen) && bots.TryGetValue(Whole(seen, "botId"), out Actor? bot):
                        bool led = Text(record, "owner") is not "" && Text(record, "change") != "Release";
                        string text = led ? $"{Text(record, "owner")}: {Text(record, "reason")}" : $"{Text(seen, "nativeLayer")} / {Text(seen, "nativeDecision")}";
                        Add(bot, Number(seen, "time"), At(seen), led ? Led : Flag(seen, "hasEnemy") ? Fighting : Calm, text);
                        break;
                    case "character" when bots.TryGetValue(Whole(record, "bot"), out Actor? described):
                        described.Character = record.Clone();
                        break;
                    case "profile" when bots.TryGetValue(Whole(record, "bot"), out Actor? equipped):
                        equipped.Profile = record.Clone();
                        break;
                    case "at" when bots.TryGetValue(Whole(record, "bot"), out Actor? plain):
                        // A line of this mod's own recorder.
                        Add(plain, time, At(record), Flag(record, "led") ? Led : Flag(record, "enemy") ? Fighting : Calm, Text(record, "doing"));
                        break;
                    case "lease" when bots.TryGetValue(Whole(record, "bot"), out Actor? free) && free.Points.Count > 0:
                        Add(free, time, Last(free), Calm, $"{Text(record, "owner")} finished: {Text(record, "reason")}");
                        break;
                    case "player":
                        int number = Whole(record, "player");
                        if (!people.TryGetValue(number, out Actor? person))
                        {
                            bool you = Flag(record, "you");
                            people[number] = person = new Actor { Id = -1 - people.Count, Kind = "Player", You = you, Name = you ? "You" : $"Player {people.Count + 1}", Nick = Text(record, "name"), Start = time };
                        }

                        Add(person, time, At(record), Calm, "");
                        person.End = time;
                        break;
                    case "gone" when bots.TryGetValue(Whole(record, "bot"), out Actor? gone):
                        gone.End = time;
                        gone.Fate = Text(record, "reason");
                        if (gone.Fate == "died")
                        {
                            deaths.Add((time, gone.Id, Text(record, "cause")));
                        }

                        break;
                    case "shot":
                        shots.Add((time, Whole(record, "body"), At(record), Number(record, "yaw"), Number(record, "reach")));
                        break;
                    case "squad":
                        replay.Squads.AddRange([time, Whole(record, "bot"), Whole(record, "leader")]);
                        break;
                    case "place":
                        Spot place = At(record);
                        replay.Places.Add(new Place(time, Text(record, "kind"), Text(record, "name"), place.X, place.Y, place.Z));
                        break;
                    case "area" when record.TryGetProperty("outline", out JsonElement outline) && outline.ValueKind == JsonValueKind.Array:
                        replay.Areas.Add(new Area(Text(record, "kind"), [.. outline.EnumerateArray().Select(corner => corner.ValueKind == JsonValueKind.Number ? corner.GetSingle() : 0)]));
                        break;
                    case "mark":
                        replay.Marks.Add(new Mark(time, Whole(record, "bot"), Text(record, "kind"), Text(record, "text")));
                        break;
                    case "firstShot":
                        replay.Marks.Add(new Mark(time, Whole(record, "bot"), "shot", "first shot at a new enemy"));
                        break;
                    case "treatment":
                        replay.Marks.Add(new Mark(time, Whole(record, "bot"), "heal", $"{Text(record, "kind")}, {Text(record, "part")}{(Helped(record) ? "" : ", without effect")}"));
                        break;
                    case "loot" when Number(record, "itemsAfter") > Number(record, "items") || Flag(record, "newWeapon") || Number(record, "valueAfter") > Number(record, "value") + 1:
                        replay.Marks.Add(new Mark(time, Whole(record, "bot"), "loot", $"took loot from a {Text(record, "kind")}"));
                        break;
                }
            }
        }

        foreach (Actor bot in bots.Values.Where(bot => bot.Fate == ""))
        {
            bot.End = replay.End;
            bot.Fate = "alive at the end";
        }

        int Who(int body) => people.TryGetValue(body, out Actor? person) ? person.Id : bodies.GetValueOrDefault(body);
        foreach ((float time, int bot, string cause) in deaths)
        {
            Match killer = KillerBody().Match(cause);
            replay.Kills.Add(new Kill(time, bot, killer.Success ? Who(int.Parse(killer.Groups[1].Value)) : cause.Contains(Human, StringComparison.Ordinal) && people.Count == 1 ? -1 : 0, KillerBody().Replace(cause, "")));
        }

        foreach ((float time, int body, Spot at, float yaw, float reach) in shots)
        {
            if (Who(body) is not 0 and var shooter)
            {
                replay.Shots.AddRange([time, shooter, at.X, at.Y, at.Z, yaw, reach]);
            }
        }

        replay.Actors.AddRange(people.Values.Concat(bots.Values).Where(actor => actor.Points.Count > 0));
        return replay;
    }

    /// <summary>The same rule as in Outrider: health, the stop of a bleeding, or a used part of the item.</summary>
    private static bool Helped(JsonElement treatment) =>
        Number(treatment, "healthAfter") > Number(treatment, "health") + 0.005f || Number(treatment, "partHealthAfter") > Number(treatment, "partHealth") + 0.01f
        || (Flag(treatment, "bleeding") && !Flag(treatment, "bleedingAfter")) || Number(treatment, "resourceAfter") < Number(treatment, "resource");

    private static Spot Last(Actor actor) => new(actor.Points[^5], actor.Points[^4], actor.Points[^3]);

    private static void Add(Actor actor, float time, Spot at, int state, string text)
    {
        List<float> points = actor.Points;
        int word = actor.Texts.IndexOf(text);
        if (word < 0)
        {
            word = actor.Texts.Count;
            actor.Texts.Add(text);
        }

        if (points.Count > 0)
        {
            int last = points.Count - Replay.PointSize;
            if (time <= points[last])
            {
                return;
            }

            bool still = Math.Abs(points[last + 1] - at.X) + Math.Abs(points[last + 2] - at.Y) + Math.Abs(points[last + 3] - at.Z) < LeastMove;
            if (still && points[last + 4] == state && points[last + 5] == word && time - points[last] < LongestGap)
            {
                return;
            }
        }

        points.AddRange([time, at.X, at.Y, at.Z, state, word]);
    }

    private readonly record struct Spot(float X, float Y, float Z);

    private static Spot At(JsonElement from) =>
        from.TryGetProperty("position", out JsonElement at) ? new Spot(Number(at, "x"), Number(at, "y"), Number(at, "z")) : default;

    private static string Text(JsonElement from, string name) =>
        from.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static float Number(JsonElement from, string name) =>
        from.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : 0;

    private static int Whole(JsonElement from, string name) =>
        from.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : 0;

    private static bool Flag(JsonElement from, string name) => from.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.True;
}

/// <summary>Groups of bots as people know them.</summary>
public static class Kinds
{
    /// <param name="type">The game's own name of the type, such as followerBully.</param>
    public static string Of(string type) => type switch
    {
        "pmcUSEC" => "USEC",
        "pmcBEAR" => "BEAR",
        "followerBigPipe" or "followerBirdEye" or "peacefullZryachiyEvent" or "ravangeZryachiyEvent" => "Boss",
        "bossBoarSniper" or "tagillaHelperAgro" => "Guard",
        "assault" or "assaultGroup" or "cursedAssault" or "crazyAssaultEvent" or "assaultTutorial" or "marksman" => "Scav",
        _ when type.StartsWith("boss", StringComparison.Ordinal) => "Boss",
        _ when type.StartsWith("follower", StringComparison.Ordinal) => "Guard",
        _ when type.StartsWith("sect", StringComparison.Ordinal) => "Cultist",
        _ when type.StartsWith("pmcBot", StringComparison.Ordinal) || type.StartsWith("exUsec", StringComparison.Ordinal)
            || type.StartsWith("vsRF", StringComparison.Ordinal) || type == "blackDivision" => "Raider",
        _ => "Special",
    };

    /// <summary>Bosses are called by their own name.</summary>
    public static string NameOf(string kind, string type) => (kind, type) switch
    {
        ("Boss", _) when type.StartsWith("boss", StringComparison.Ordinal) && type.Length > 4 => type[4..],
        (_, "marksman") => "Sniper scav",
        _ => kind,
    };
}
