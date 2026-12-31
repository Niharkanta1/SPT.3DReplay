using System.Text.Json;

namespace RaidReplay.Core;

/// <summary>Fills the web pages, which lie in the folder "web".</summary>
public static class Pages
{
    private const string Data = "__DATA__";

    /// <param name="mayDelete">False hides everything that deletes.</param>
    /// <param name="models">Link to the folder of all models.</param>
    /// <param name="export">Beginning of the links to bug reports, or null when this browser may not have them.</param>
    public static string List(IReadOnlyList<RaidEntry> raids, bool mayDelete, Func<string, string?> modelOf, string models, string? export = null) =>
        Text("raids.html").Replace(Data, Json(new { raids, mayDelete, export, pictures = raids.Where(raid => raid.Model).Select(raid => raid.Map).Distinct().ToDictionary(map => map, map => $"{models}{modelOf(map)}/outside.jpg") }));

    /// <param name="replay">Link to the recording as JSON.</param>
    /// <param name="model">Link to the folder of the model, or null when this map has none.</param>
    /// <param name="other">Link to the same raid on the flat map, or null.</param>
    /// <param name="files">For a page in a single file: the content of the files instead of links, packed as base64.</param>
    public static string Replay(string replay, string? model, string? home, IReadOnlyDictionary<string, string>? files = null, string? other = null, string? export = null) =>
        Text("replay.html").Replace("/*SCRIPT*/", Text("scene.js") + Text("names.js") + Text("replay.js")).Replace(Data, Json(new { replay, model, home, files, other, export }));

    /// <summary>The raid on a flat map, seen from above.</summary>
    /// <param name="pictures">Link to the folder of the realistic pictures, or null when this map has none.</param>
    /// <param name="paper">The same for the map drawn on paper.</param>
    /// <param name="other">Link to the same raid in 3D.</param>
    public static string Flat(string replay, string? pictures, string? paper, string? home, string? other, string? export = null) =>
        Text("flat.html").Replace("/*NAMES*/", Text("names.js")).Replace(Data, Json(new { replay, pictures, paper, home, other, export }));

    // The serializer escapes angle brackets, so no text can end the script block.
    private static string Json(object data) => JsonSerializer.Serialize(data, ReplayJson.Options);

    private static string Text(string name)
    {
        using Stream stream = typeof(Pages).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
