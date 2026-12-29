using System.Text.Json;

namespace RaidReplay.Core;

/// <summary>Fills the web pages, which lie in the folder "web".</summary>
public static class Pages
{
    private const string Data = "__DATA__";

    /// <param name="mayDelete">False hides everything that deletes.</param>
    /// <param name="models">Link to the folder of all models.</param>
    /// <param name="other">Link to the raids of Outrider, or null when that mod is missing.</param>
    public static string List(IReadOnlyList<RaidEntry> raids, bool mayDelete, Func<string, string?> modelOf, string models, string? other) =>
        Text("raids.html").Replace(Data, Json(new { raids, mayDelete, other, pictures = raids.Where(raid => raid.Model).Select(raid => raid.Map).Distinct().ToDictionary(map => map, map => $"{models}{modelOf(map)}/outside.jpg") }));

    /// <param name="replay">Link to the recording as JSON.</param>
    /// <param name="model">Link to the folder of the model, or null when this map has none.</param>
    /// <param name="other">Link to the same raid on Outrider's page, or null.</param>
    /// <param name="files">For a page in a single file: the content of the files instead of links, packed as base64.</param>
    public static string Replay(string replay, string? model, string? home, IReadOnlyDictionary<string, string>? files = null, string? other = null) =>
        Text("replay.html").Replace("/*SCRIPT*/", Text("scene.js") + Text("replay.js")).Replace(Data, Json(new { replay, model, home, files, other }));

    // The serializer escapes angle brackets, so no text can end the script block.
    private static string Json(object data) => JsonSerializer.Serialize(data, ReplayJson.Options);

    private static string Text(string name)
    {
        using Stream stream = typeof(Pages).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
