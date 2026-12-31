using System.Globalization;
using System.Text.Json;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime;
using RaidReplay.Core;
using UnityEngine;

namespace RaidReplay.Plugin;

/// <summary>Watches a raid twice a second and writes down what the replay needs. It only reads the game.</summary>
internal sealed class RaidRecorder(ConfigEntry<bool> on, ConfigEntry<int> keep, ManualLogSource log)
{
    private const float Every = 0.5f;

    /// <summary>Somebody who stands still is written this rarely.</summary>
    private const float Still = 4;

    /// <summary>A burst becomes a few lines.</summary>
    private const float SameBurst = 0.25f;
    private const float FarthestShot = 300;

    /// <summary>Fika puts all real players into this group.</summary>
    private const string RealPlayers = "Fika";
    private const string HeadlessMod = "com.fika.headless";
    private static readonly EquipmentSlot[] Slots =
    [
        EquipmentSlot.FirstPrimaryWeapon, EquipmentSlot.SecondPrimaryWeapon, EquipmentSlot.Holster, EquipmentSlot.ArmorVest, EquipmentSlot.TacticalVest,
        EquipmentSlot.Headwear, EquipmentSlot.Earpiece, EquipmentSlot.FaceCover, EquipmentSlot.Eyewear, EquipmentSlot.Backpack,
    ];

    private sealed class Seen(Player player, bool bot)
    {
        public readonly Player Player = player;
        public readonly bool Bot = bot;
        public Vector3 Place;
        public float Written = -100;
        public bool Fighting;
        public int Leader;
        public string Doing = "";
        public bool Led;
        public bool Healing;
        public bool Looting;
        public bool Described;
        public bool Here;
    }

    private readonly Dictionary<int, Seen> _seen = [];
    private readonly Dictionary<int, float> _shots = [];
    private readonly List<int> _gone = [];
    private RecordingFile? _file;
    private GlobalEventDispatcher? _sounds;
    private GlobalEventDispatcher.SoundDelegate? _listener;
    private readonly bool _headless = IL2CPPChainloader.Instance.Plugins.ContainsKey(HeadlessMod);
    private bool _inRaid;
    private bool _warned;
    private bool _profileFailed;
    private bool _markFailed;
    private OutriderLink? _outrider;
    private int _bots;
    private int _raids;
    private float _start;
    private float _next;

    public void EveryFrame()
    {
        float now = Time.unscaledTime;
        if (now < _next)
        {
            return;
        }

        _next = now + Every;
        try
        {
            GameWorld? world = Raid();
            if (world is null)
            {
                End();
                return;
            }

            if (!_inRaid)
            {
                Begin(world);
            }

            if (_file is not null)
            {
                Watch(world);
            }
        }
        catch (Exception error)
        {
            log.LogError($"The recording of this raid stopped: {error}");
            Close();
        }
    }

    /// <returns>The world while a raid runs, not in the hideout and not while loading.</returns>
    private GameWorld? Raid()
    {
        if (!Singleton<GameWorld>.Instantiated || !Singleton<AbstractGame>.Instantiated)
        {
            return null;
        }

        GameWorld world = Singleton<GameWorld>.Instance;
        AbstractGame game = Singleton<AbstractGame>.Instance;
        return world != null && game != null && game.Status == GameStatus.Started && (_headless || world.MainPlayer != null)
            && !string.Equals(world.LocationId, "hideout", StringComparison.OrdinalIgnoreCase)
            && game.TryCast<HideoutGame>() is null && game.TryCast<NarrateGame>() is null ? world : null;
    }

    private void Begin(GameWorld world)
    {
        _inRaid = true;
        _raids++;
        _seen.Clear();
        _shots.Clear();
        _bots = 0;
        _start = Time.time;
        if (!on.Value)
        {
            return;
        }

        if (OutriderRecords())
        {
            log.LogInfo("Outrider records this raid, so this mod does not.");
            return;
        }

        string map = string.Concat((world.LocationId ?? "unknown").Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_'));
        _file = RecordingFile.Create($"{DateTime.Now:yyyyMMdd-HHmmss}-raid{_raids}-{map}", keep.Value);
        _file.Add($$"""{"t":"raid","version":"{{ModInfo.Version}}","map":"{{map}}","started":"{{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}}"}""");
        _sounds = null;
        _outrider = new OutriderLink(log);
        Try("exits", () => WriteExits(world));
        Try("ways to other maps", WritePassages);
        Try("dangerous areas", WriteAreas);
        Try("hot zones", WriteHotZones);
        log.LogInfo(_outrider.Found ? "Recording this raid, with what Outrider knows about its bots." : "Recording this raid.");
    }

    /// <summary>Outrider keeps the file of the running raid open for itself, so nobody else can open it for writing.</summary>
    private static bool OutriderRecords()
    {
        string folder = Path.Combine(BepInEx.Paths.BepInExRootPath, "Outrider", "reports");
        if (!Directory.Exists(folder))
        {
            return false;
        }

        foreach (string file in Directory.GetFiles(folder, "*.jsonl"))
        {
            try
            {
                new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite).Dispose();
            }
            catch (IOException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A raid without them is still worth recording.</summary>
    private void Try(string what, Action write)
    {
        try
        {
            write();
        }
        catch (Exception error)
        {
            log.LogWarning($"The recording has no {what}: {error.Message}");
        }
    }

    /// <summary>The generic search of Unity may be missing from the compiled game, so this uses the plain one.</summary>
    private static IEnumerable<T> All<T>()
        where T : UnityEngine.Object
    {
        foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<T>(), FindObjectsSortMode.None))
        {
            if (found != null && found.TryCast<T>() is { } item)
            {
                yield return item;
            }
        }
    }

    private void WritePassages()
    {
        foreach (TransitPoint passage in All<TransitPoint>())
        {
            if (passage.parameters is { active: true } about)
            {
                string key = about.target + " Name";
                string name = LocalizationExtensions.Localized(key, (string)null!) is { Length: > 0 } known && known != key ? known : LocalizationExtensions.Localized(about.description ?? "", (string)null!) ?? "";
                WritePlace("passage", name.Length > 0 ? name : "Another map", passage.transform.position);
            }
        }
    }

    /// <summary>Minefields and places where snipers shoot at everybody, as the outline of their box from above.</summary>
    private void WriteAreas()
    {
        foreach (BorderZone zone in All<BorderZone>())
        {
            BoxCollider? box = zone.Collider != null ? zone.Collider : zone.GetComponent<BoxCollider>();
            if (box == null)
            {
                continue;
            }

            Transform place = box.transform;
            Vector3 centre = box.center, half = box.size / 2;
            var corners = new List<(float X, float Z)>();
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = place.TransformPoint(centre + new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z));
                corners.Add((MathF.Round(corner.x, 1), MathF.Round(corner.z, 1)));
            }

            if (Ground.Outline(corners) is { Count: > 2 } outline)
            {
                Write($$"""{"t":"area","kind":"{{(zone.TryCast<SniperFiringZone>() is not null ? "snipers" : "mines")}}","outline":[{{string.Join(',', outline.Select(corner => $"{Number(corner.X)},{Number(corner.Z)}"))}}]""");
            }
        }
    }

    private void WriteHotZones()
    {
        if (_outrider?.HotZones() is not { Length: > 0 } list)
        {
            return;
        }

        using JsonDocument zones = JsonDocument.Parse(list);
        foreach (JsonElement zone in zones.RootElement.EnumerateArray())
        {
            WritePlace("hot zone", zone.GetProperty("name").GetString() ?? "", new Vector3(zone.GetProperty("x").GetSingle(), zone.GetProperty("y").GetSingle(), zone.GetProperty("z").GetSingle()));
        }
    }

    private void WritePlace(string kind, string name, Vector3 at) =>
        Write($$"""{"t":"place","kind":"{{kind}}","name":{{JsonSerializer.Serialize(name)}},{{At(at)}}""");

    private void WriteExits(GameWorld world)
    {
        var exits = world.ExfiltrationController?.ExfiltrationPoints;
        for (int i = 0; i < (exits?.Length ?? 0); i++)
        {
            ExfiltrationPoint exit = exits![i];
            if (exit == null || exit.Settings?.Name is not { Length: > 0 } name)
            {
                continue;
            }

            string known = LocalizationExtensions.Localized(name, (string)null!) is { Length: > 0 } text ? text : name;
            WritePlace("exit", known, exit.transform.position);
        }
    }

    private void Watch(GameWorld world)
    {
        Listen();
        foreach (Seen seen in _seen.Values)
        {
            seen.Here = false;
        }

        float now = Now();
        var players = world.AllAlivePlayersList;
        for (int i = 0; i < players.Count; i++)
        {
            Player player = players[i];

            // A headless client can have a body of its own that nobody plays.
            if (player == null || (_headless && player.IsYourPlayer))
            {
                continue;
            }

            int id = player.Id;
            bool first = !_seen.TryGetValue(id, out Seen? seen);
            if (seen is null)
            {
                _seen[id] = seen = new Seen(player, IsBot(player));
                if (seen.Bot)
                {
                    _bots++;
                    Write($$"""{"t":"spawn","bot":{{id}},"body":{{id}},"type":"{{player.Profile?.Info?.Settings?.Role.ToString() ?? "unknown"}}","name":{{NameOf(player)}}""");
                    WriteProfile(player);
                }
            }

            seen.Here = true;
            Vector3 place = player.Position;
            BotOwner? owner = seen.Bot ? player.AIData?.BotOwner : null;
            bool fighting = owner != null && owner.Memory is { HaveEnemy: true };
            (string doing, bool led) = owner != null ? Doing(id, owner) : ("", false);
            if (owner != null)
            {
                WriteMarks(id, owner, seen, doing, led);
                if (!seen.Described && _outrider?.Character(id) is { Length: > 0 } character)
                {
                    seen.Described = true;
                    Write($$"""{"t":"character","bot":{{id}},{{character}}""");
                }
            }

            if ((place - seen.Place).sqrMagnitude > 0.16f || fighting != seen.Fighting || doing != seen.Doing || led != seen.Led || now - seen.Written > Still)
            {
                (seen.Place, seen.Fighting, seen.Doing, seen.Led, seen.Written) = (place, fighting, doing, led, now);
                Write(seen.Bot
                    ? $$"""{"t":"at","bot":{{id}},"enemy":{{(fighting ? "true" : "false")}}{{(led ? ",\"led\":true" : "")}},"doing":{{JsonSerializer.Serialize(doing)}},{{At(place)}}"""
                    : $$"""{"t":"player","player":{{id}},"you":{{(player.IsYourPlayer ? "true" : "false")}}{{(first ? $",\"name\":{NameOf(player)}" : "")}},{{At(place)}}""");
            }

            int leader = owner != null && owner.BotFollower is { HaveBoss: true } follower ? follower.BossToFollow?.Player()?.Id ?? 0 : 0;
            if (leader != seen.Leader)
            {
                seen.Leader = leader;
                Write($$"""{"t":"squad","bot":{{id}},"leader":{{leader}}""");
            }
        }

        foreach ((int id, Seen seen) in _seen)
        {
            if (!seen.Here)
            {
                _gone.Add(id);
            }
        }

        foreach (int id in _gone)
        {
            Seen seen = _seen[id];
            _seen.Remove(id);
            if (seen.Bot)
            {
                string? cause = CauseOfDeath(seen.Player);
                Write($$"""{"t":"gone","bot":{{id}},"reason":"{{(cause is null ? "removed" : "died")}}","cause":{{JsonSerializer.Serialize(cause ?? "")}}""");
            }
        }

        _gone.Clear();
        if (_file?.Error is { } error)
        {
            log.LogError($"The recording of this raid stopped: {error}");
            Close();
        }
    }

    /// <summary>For somebody who joined a raid of Fika the bots run on another computer, and the game does not call them bots.</summary>
    private static bool IsBot(Player player) => player.IsAI || !(player.IsYourPlayer || player.GroupId == RealPlayers);

    /// <returns>What a bot does, and whether Outrider makes it do that.</returns>
    private (string Text, bool Led) Doing(int id, BotOwner owner)
    {
        if (_outrider?.Doing(id) is { Length: > 0 } own)
        {
            return (own, true);
        }

        return owner.Brain is { } brain ? ($"{brain.BaseBrain?.CurLayer?.Name() ?? "no behaviour"} / {brain.Agent?.LastNode ?? "none"}", false) : ("", false);
    }

    /// <summary>One mark when a bot begins to heal or to search something.</summary>
    private void WriteMarks(int id, BotOwner owner, Seen seen, string doing, bool led)
    {
        try
        {
            bool surgery = owner.Medecine?.SurgicalKit is { Using: true };
            bool healing = surgery || owner.Medecine?.FirstAid is { Using: true };
            if (healing && !seen.Healing)
            {
                Write($$"""{"t":"mark","bot":{{id}},"kind":"heal","text":"{{(surgery ? "surgery" : "first aid")}}""" + "\"");
            }

            bool body = doing.EndsWith("/ deadBody", StringComparison.Ordinal) || (led && doing.StartsWith("Magpie", StringComparison.Ordinal));
            bool looting = body || doing.EndsWith("/ goToLootPointNode", StringComparison.Ordinal);
            if (looting && !seen.Looting)
            {
                Write($$"""{"t":"mark","bot":{{id}},"kind":"loot","text":"{{(body ? "goes to loot a body" : "goes to a loot point")}}""" + "\"");
            }

            (seen.Healing, seen.Looting) = (healing, looting);
        }
        catch (Exception error)
        {
            if (!_markFailed)
            {
                _markFailed = true;
                log.LogWarning($"Not every treatment is recorded: {error.Message}");
            }
        }
    }

    /// <summary>Level, gear and character skills of a bot, in the same form as Outrider writes them.</summary>
    private void WriteProfile(Player player)
    {
        try
        {
            if (player.Profile is not { } profile)
            {
                return;
            }

            var gear = new List<string>();
            foreach (EquipmentSlot slot in Slots)
            {
                if (profile.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem is { } item)
                {
                    string known = LocalizationExtensions.Localized(item.Name, (string)null!) is { Length: > 0 } text ? text : item.Name;
                    gear.Add($$"""{"slot":"{{slot}}","name":{{JsonSerializer.Serialize(known)}}}""");
                }
            }

            var skills = new List<(string Name, int Level)>();
            var all = profile.Skills?.Skills;
            for (int i = 0; i < (all?.Length ?? 0); i++)
            {
                if (all![i] is { Level: > 0 and var level } skill)
                {
                    skills.Add((skill.Id.ToString(), level));
                }
            }

            IEnumerable<string> best = skills.OrderByDescending(skill => skill.Level).Take(12).Select(skill => $$"""{"name":"{{skill.Name}}","level":{{skill.Level}}}""");
            Write($$"""{"t":"profile","bot":{{player.Id}},"level":{{profile.Info?.Level ?? 0}},"difficulty":"{{profile.Info?.Settings?.BotDifficulty}}","gear":[{{string.Join(',', gear)}}],"skills":[{{string.Join(',', best)}}]""");
        }
        catch (Exception error)
        {
            if (!_profileFailed)
            {
                _profileFailed = true;
                log.LogWarning($"Not every profile is recorded: {error.Message}");
            }
        }
    }

    /// <summary>As text for JSON. Scavs and bosses have Russian names, which the game itself can write in Latin letters.</summary>
    private static string NameOf(Player player)
    {
        try
        {
            string name = player.Profile?.CorrectedNickname ?? "";
            return JsonSerializer.Serialize(name.Any(letter => letter is >= '\u0400' and <= '\u04ff') ? Transliteration.Transliterate(name) : name);
        }
        catch (Exception)
        {
            // A raid without a name is still worth recording.
            return "\"\"";
        }
    }

    /// <returns>Null for somebody who left alive.</returns>
    private static string? CauseOfDeath(Player body)
    {
        try
        {
            if (body == null || body.HealthController is { IsAlive: true })
            {
                return null;
            }

            string killer = body.LastAggressor is { } other ? $"{((other.TryCast<Player>() is { } person ? IsBot(person) : other.IsAI) ? other.Profile?.Info?.Settings?.Role.ToString() : "Player")} (player {other.Id})" : "nobody known";
            return $"{body.LastDamageType} by {killer}, {body.LastDamagedBodyPart}";
        }
        catch (Exception)
        {
            // The body can already be gone.
            return null;
        }
    }

    /// <summary>Shots are heard the way bots hear them. The game makes a new source of sounds for each raid.</summary>
    private void Listen()
    {
        if (!Singleton<GlobalEventDispatcher>.Instantiated || _sounds?.Pointer == Singleton<GlobalEventDispatcher>.Instance.Pointer)
        {
            return;
        }

        _listener ??= DelegateSupport.ConvertDelegate<GlobalEventDispatcher.SoundDelegate>(new Action<IPlayer, Vector3, float, AISoundType>(OnSound));
        _sounds = Singleton<GlobalEventDispatcher>.Instance;
        _sounds.add_OnSoundPlayed(_listener);
    }

    /// <summary>Called by the game, so no exception may leave it.</summary>
    private void OnSound(IPlayer source, Vector3 place, float power, AISoundType type)
    {
        if (_file is null || type == AISoundType.step)
        {
            return;
        }

        try
        {
            if (source?.TryCast<Player>() is not { } shooter || shooter == null)
            {
                return;
            }

            int id = shooter.Id;
            float now = Now();
            if (_shots.TryGetValue(id, out float last) && now - last < SameBurst)
            {
                return;
            }

            _shots[id] = now;
            Vector3 gun = shooter.PlayerBones is { } bones && bones.WeaponRoot is { } root ? root.position : place + Vector3.up * 1.3f;
            Vector3 way = shooter.LookDirection.normalized;
            float reach = Physics.Raycast(gun + way * 0.5f, way, out RaycastHit wall, FarthestShot, LayersMaskController.HighPolyWithTerrainMask.value) ? wall.distance + 0.5f : FarthestShot;
            float flat = new Vector2(way.x, way.z).magnitude;
            Write($$"""{"t":"shot","body":{{id}},"yaw":{{Number(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg)}},"reach":{{Number(reach * flat)}},{{At(gun)}}""");
        }
        catch (Exception error)
        {
            if (!_warned)
            {
                _warned = true;
                log.LogWarning($"Not every shot is recorded: {error.Message}");
            }
        }
    }

    private void End()
    {
        if (!_inRaid)
        {
            return;
        }

        _inRaid = false;
        Close();
    }

    private void Close()
    {
        RecordingFile? file = _file;
        _file = null;
        if (_listener is not null && _sounds is not null && Singleton<GlobalEventDispatcher>.Instantiated && Singleton<GlobalEventDispatcher>.Instance.Pointer == _sounds.Pointer)
        {
            _sounds.remove_OnSoundPlayed(_listener);
        }

        _listener = null;
        _sounds = null;
        _seen.Clear();
        if (file is not null)
        {
            file.Close(FormattableString.Invariant($"length: {Now():F0} s\nBots spawned: {_bots}\n"));
            log.LogInfo("The recording is complete.");
        }
    }

    private float Now() => Time.time - _start;

    /// <summary>Adds the time and closes the object.</summary>
    private void Write(string open) => _file?.Add($$"""{{open}},"time":{{Number(Now())}}}""");

    private static string At(Vector3 at) => $$"""
        "position":{"x":{{Number(at.x)}},"y":{{Number(at.y)}},"z":{{Number(at.z)}}}
        """;

    private static string Number(float value) => float.IsFinite(value) ? value.ToString("0.##", CultureInfo.InvariantCulture) : "0";
}
