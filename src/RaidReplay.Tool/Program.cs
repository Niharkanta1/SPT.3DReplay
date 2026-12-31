using System.IO.Compression;
using System.Text.Json;
using RaidReplay.Core;

// RaidReplay.Tool pack-map <folder of a map>: stores its heights in a tenth of the space.
if (args is ["pack-map", var folder])
{
    Relief.PackMap(folder);
    return 0;
}

// RaidReplay.Tool <recording> <maps folder> <page.html>: a page in one file that works without the server.
if (args is not [var recording, var maps, var page])
{
    Console.WriteLine("RaidReplay.Tool <recording.jsonl.gz> <maps folder> <page.html>");
    return 1;
}

Replay replay = ReplayReader.Load(recording);
replay.Name = Path.GetFileName(recording).Split('.')[0];
var library = new Library([], maps);
string? model = library.ModelOf(replay.Map);
var files = new Dictionary<string, string> { ["replay"] = Pack(JsonSerializer.SerializeToUtf8Bytes(replay, ReplayJson.Options)) };
foreach (string file in model is null ? [] : Directory.GetFiles(Path.Combine(maps, model)))
{
    files[Path.GetFileName(file)] = Convert.ToBase64String(File.ReadAllBytes(file));
}

File.WriteAllText(page, Pages.Replay("replay", model, null, files));
Console.WriteLine($"{replay.Actors.Count} actors, {replay.Kills.Count} kills, {replay.Shots.Count / Replay.ShotSize} shots, {replay.End:F0} s, model: {model ?? "none"}, {new FileInfo(page).Length / 1_000_000} MB");
return 0;

static string Pack(byte[] bytes)
{
    using var all = new MemoryStream();
    using (var packed = new GZipStream(all, CompressionLevel.Optimal))
    {
        packed.Write(bytes);
    }

    return Convert.ToBase64String(all.ToArray());
}
