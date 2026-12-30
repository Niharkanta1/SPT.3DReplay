using System.Text.Json;
using System.Text.Json.Serialization;

namespace RaidReplay.Core;

/// <summary>Everything the page needs to know about one raid. Lists of numbers instead of objects, because there are many.</summary>
public sealed class Replay
{
    /// <summary>Numbers for each point of a track: time, X, Y (height), Z, state, index of the text.</summary>
    public const int PointSize = 6;

    /// <summary>Numbers for each shot: time, actor, X, Y, Z, direction in degrees clockwise from +Z, metres to the wall.</summary>
    public const int ShotSize = 7;

    public string Name { get; set; } = "";
    public string Map { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime Started { get; set; }
    public float End { get; set; }

    /// <summary>People have the numbers -1, -2 and so on, bots the numbers of the recording.</summary>
    public List<Actor> Actors { get; } = [];
    public List<float> Shots { get; } = [];
    public List<Kill> Kills { get; } = [];
    public List<Mark> Marks { get; } = [];
    public List<Place> Places { get; } = [];
    public List<Area> Areas { get; } = [];

    /// <summary>Time, bot, leader (0 for none).</summary>
    public List<float> Squads { get; } = [];
}

public sealed class Actor
{
    public int Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>What the game calls it; empty in older recordings.</summary>
    public string Nick { get; set; } = "";
    public string Kind { get; set; } = "";

    /// <summary>The game's own name of what it is, such as followerBully; empty for people.</summary>
    public string Type { get; set; } = "";
    public bool You { get; set; }

    /// <summary>Personality and skill of a bot as Outrider recorded them; the page reads what it knows.</summary>
    public JsonElement? Character { get; set; }

    /// <summary>Level, gear and skills in the game; missing in older recordings.</summary>
    public JsonElement? Profile { get; set; }
    public float Start { get; set; }
    public float End { get; set; }

    /// <summary>What became of it: died, left, or alive when the recording ended.</summary>
    public string Fate { get; set; } = "";
    public List<float> Points { get; } = [];
    public List<string> Texts { get; } = [];
}

/// <param name="By">Who did it, or 0 when that is not known.</param>
public sealed record Kill(float Time, int Victim, int By, string Cause);

public sealed record Mark(float Time, int Actor, string Kind, string Text);

public sealed record Place(float Time, string Kind, string Name, float X, float Y, float Z);

/// <summary>Dangerous ground: "mines" or "snipers".</summary>
/// <param name="Outline">X and Z of its corners, one after another.</param>
public sealed record Area(string Kind, float[] Outline);

public static class ReplayJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new Short() },
    };

    /// <summary>Centimetres are enough.</summary>
    private sealed class Short : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetSingle();

        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options) =>
            writer.WriteNumberValue(float.IsFinite(value) ? Math.Round((decimal)Math.Clamp(value, -1e7f, 1e7f), 2) : 0);
    }
}
