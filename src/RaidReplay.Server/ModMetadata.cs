using RaidReplay.Core;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;

namespace RaidReplay.Server;

public sealed record ModMetadata : IModMetadata, IModBlazorMetadata
{
    public string ModGuid { get; init; } = ModInfo.Guid;

    public string Name { get; init; } = ModInfo.Name;

    public string Author { get; init; } = "DeadW0Lf";

    public List<string>? Contributors { get; init; }

    public SemanticVersioning.Version Version { get; init; } = new(ModInfo.Version);

    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");

    public List<string>? Incompatibilities { get; init; }

    /// <summary>Nothing is needed. With Outrider the recordings also say what each bot was doing.</summary>
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }

    public string? Url { get; init; } = "https://github.com/Niharkanta1/SPT.3DReplay";

    public string License { get; init; } = "MIT";

    public bool HasPrepatcher { get; init; }

    public string? WWWRootUrl { get; init; }

    public string? HomePage { get; init; } = ReplayPages.Root;

    public string? HomePageDescription { get; init; } = "Watch your raids again on a map or in 3D, and delete old ones.";
}
