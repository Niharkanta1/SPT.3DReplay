using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace RaidReplay.Plugin;

/// <summary>
/// Asks Outrider about bots, if that mod is installed. The two mods share no code: the functions are found by name, and without
/// them the recording only says less.
/// </summary>
internal sealed class OutriderLink
{
    private const string Mod = "com.deadwolf.outrider";
    private const string Class = "Outrider.Plugin.OutriderInfo";
    private readonly ManualLogSource _log;
    private Func<int, string?>? _doing;
    private Func<int, string?>? _character;
    private Func<string?>? _hotZones;

    /// <summary>Call it in a raid, when all mods are loaded.</summary>
    public OutriderLink(ManualLogSource log)
    {
        _log = log;
        try
        {
            if (IL2CPPChainloader.Instance.Plugins.TryGetValue(Mod, out var plugin) && plugin.Instance?.GetType().Assembly.GetType(Class) is { } found)
            {
                _doing = found.GetMethod("Doing")?.CreateDelegate<Func<int, string?>>();
                _character = found.GetMethod("Character")?.CreateDelegate<Func<int, string?>>();
                _hotZones = found.GetMethod("HotZones")?.CreateDelegate<Func<string?>>();
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    public bool Found => _doing is not null || _character is not null || _hotZones is not null;

    /// <param name="body">The game's number of the bot's body.</param>
    /// <returns>What Outrider makes this bot do, or null while the game controls it.</returns>
    public string? Doing(int body) => Ask(() => _doing?.Invoke(body));

    /// <returns>Personality and skill as the inside of a JSON object, or null as long as Outrider has not chosen them.</returns>
    public string? Character(int body) => Ask(() => _character?.Invoke(body));

    /// <returns>A JSON list of places with name, x, y and z.</returns>
    public string? HotZones() => Ask(() => _hotZones?.Invoke());

    private string? Ask(Func<string?> question)
    {
        try
        {
            return question();
        }
        catch (Exception error)
        {
            Fail(error);
            return null;
        }
    }

    private void Fail(Exception error)
    {
        (_doing, _character, _hotZones) = (null, null, null);
        _log.LogWarning($"Outrider does not answer, so the recording says less about bots: {error.Message}");
    }
}
