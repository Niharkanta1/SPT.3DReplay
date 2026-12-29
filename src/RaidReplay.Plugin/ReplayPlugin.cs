using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using RaidReplay.Core;
using UnityEngine;

namespace RaidReplay.Plugin;

/// <summary>
/// Records raids for the replay when Outrider does not. It patches nothing and changes nothing in the game.
/// </summary>
[BepInPlugin(ModInfo.Guid, ModInfo.PluginName, ModInfo.Version)]
public sealed class ReplayPlugin : BasePlugin
{
    internal static RaidRecorder? Recorder { get; private set; }

    public override void Load()
    {
        ConfigEntry<bool> on = Config.Bind("Recording", "Record raids", true, "Records where everybody is, who shoots and who dies. Stays off by itself in raids that Outrider's Blackbox records.");
        ConfigEntry<int> keep = Config.Bind("Recording", "Recordings to keep", 30, new ConfigDescription("The oldest ones are deleted when a new raid starts.", new AcceptableValueRange<int>(1, 500)));
        Recorder = new RaidRecorder(on, keep, Log);
        ClassInjector.RegisterTypeInIl2Cpp<ReplayDriver>();
        AddComponent<ReplayDriver>();
        Log.LogInfo($"{ModInfo.Name} {ModInfo.Version} loaded.");
    }
}

/// <summary>Gives the recorder a call in every frame.</summary>
public sealed class ReplayDriver(IntPtr pointer) : MonoBehaviour(pointer)
{
    public void Update() => ReplayPlugin.Recorder?.EveryFrame();
}
