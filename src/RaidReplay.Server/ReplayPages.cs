using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using RaidReplay.Core;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Servers.Http;

namespace RaidReplay.Server;

/// <summary>
/// Shows the pages in the browser, makes bug reports and deletes raids. Reports, which hold logs, are only for the computer of the server. Deleting works only from the computer of the server, unless the settings
/// say otherwise, and never from a page of another site.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class ReplayPages(HttpConfig http, ISptLogger<ReplayPages> logger) : IHttpListener
{
    public const string Root = "/outrider3dreplay";
    private const string Raids = Root + "/raids/";
    private const string FlatRaids = Root + "/2d/";

    /// <summary>Browsers let only pages of this server send this header.</summary>
    private const string OwnHeader = "X-Outrider3dReplay";
    private const int MostBytes = 1 << 20;
    private const string Data = Root + "/data/";
    private const string Export = Root + "/export/";
    private const string Models = Root + "/maps/";
    private const string Paper = Root + "/paper/";
    private static readonly JsonSerializerOptions Lenient = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private Library _library = new([], "");
    private BugReport _reports = new([], "", "");
    private bool _anybodyMayDelete;

    private static string OwnFolder => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;

    public void Start()
    {
        // This file lies in SPT_Runtime/user/mods/Outrider3dReplay of the game.
        string game = Path.GetFullPath(Path.Combine(OwnFolder, "..", "..", "..", ".."));
        Settings own = Read(Path.Combine(OwnFolder, "config.json"));
        _anybodyMayDelete = own.DeleteRaidsFromOtherComputers;
        string[] folders = [game, .. own.MoreGameFolders ?? [], .. Read(Path.Combine(OwnFolder, "..", "Outrider", "config.json")).MoreGameFolders ?? []];
        string[] games = [.. folders.Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))).Distinct(StringComparer.OrdinalIgnoreCase)];
        _reports = new BugReport(games, Path.GetFullPath(Path.Combine(OwnFolder, "..")), Path.GetFullPath(Path.Combine(OwnFolder, "..", "..", "logs", "spt")));
        _library = new Library([.. games.Select(folder => Path.Combine(folder, "BepInEx"))
            .SelectMany(folder => new[] { Path.Combine(folder, "Outrider", "reports"), Path.Combine(folder, "Outrider3dReplay", "recordings") })], Path.Combine(OwnFolder, "maps"), Path.Combine(OwnFolder, "maps-paper"));
        logger.Info($"[{ModInfo.Name}] Watch your raids at https://{(http.Ip is "0.0.0.0" or "::" ? "127.0.0.1" : http.Ip)}:{http.Port}{Root}");
    }

    public bool CanHandle(HttpContext context) => context.Request.Path.StartsWithSegments(Root, StringComparison.OrdinalIgnoreCase);

    public async Task HandleAsync(MongoId sessionId, HttpContext context, CancellationToken cancellationToken = default)
    {
        string path = context.Request.Path.Value!.TrimEnd('/');
        try
        {
            await (context.Request.Method != "GET" ? context.Request.Method == "POST" && path == Raids + "delete" ? Delete(context, cancellationToken) : Refuse(context, 405, "This page can only be read.", cancellationToken) : path switch
            {
                Root => Send(context, "text/html; charset=utf-8", Pages.List(_library.List(), MayDelete(context), _library.ModelOf, Models, IsHere(context) ? Export : null), cancellationToken),
                _ when path.StartsWith(Raids, StringComparison.Ordinal) => ShowRaid(context, path[Raids.Length..], cancellationToken),
                _ when path.StartsWith(FlatRaids, StringComparison.Ordinal) => ShowFlat(context, path[FlatRaids.Length..], cancellationToken),
                _ when path.StartsWith(Export, StringComparison.Ordinal) => SendReport(context, path[Export.Length..], cancellationToken),
                _ when path.StartsWith(Data, StringComparison.Ordinal) => SendRaid(context, path[Data.Length..], cancellationToken),
                _ when path.StartsWith(Models, StringComparison.Ordinal) => SendPart(context, path[Models.Length..], _library.ModelFile, cancellationToken),
                _ when path.StartsWith(Paper, StringComparison.Ordinal) => SendPart(context, path[Paper.Length..], _library.PaperSheet, cancellationToken),
                _ => Refuse(context, 404, "There is no such page.", cancellationToken),
            });
        }
        catch (Exception error) when (error is not OperationCanceledException && !context.Response.HasStarted)
        {
            logger.Error($"[{ModInfo.Name}] The page {path} failed: {error}");
            await Refuse(context, 500, "This page could not be made. The server log says why.", cancellationToken);
        }
    }

    private Task ShowRaid(HttpContext context, string raid, CancellationToken cancellationToken) =>
        _library.List().FirstOrDefault(entry => entry.Name == raid) is { } found
            ? Send(context, "text/html; charset=utf-8", Pages.Replay(Data + found.Name, _library.ModelOf(found.Map) is { } model ? Models + model : null, Root, other: FlatRaids + found.Name, export: ExportOf(context, found.Name)), cancellationToken)
            : Refuse(context, 404, "This raid does not exist any more.", cancellationToken);

    private Task ShowFlat(HttpContext context, string raid, CancellationToken cancellationToken) =>
        _library.List().FirstOrDefault(entry => entry.Name == raid) is { } found
            ? Send(context, "text/html; charset=utf-8", Pages.Flat(Data + found.Name, _library.PicturesOf(found.Map) is { } pictures ? Models + pictures : null, _library.PaperOf(found.Map) is { } paper ? Paper + paper : null, Root, Raids + found.Name, ExportOf(context, found.Name)), cancellationToken)
            : Refuse(context, 404, "This raid does not exist any more.", cancellationToken);

    private static string? ExportOf(HttpContext context, string raid) => IsHere(context) ? Export + raid : null;

    private async Task SendReport(HttpContext context, string raid, CancellationToken cancellationToken)
    {
        if (!IsHere(context))
        {
            await Refuse(context, 403, "Bug reports hold logs, so they can be made only on the computer of the server.", cancellationToken);
            return;
        }

        if (_library.List().FirstOrDefault(entry => entry.Name == raid) is not { } found || _library.Find(raid) is not { } file)
        {
            await Refuse(context, 404, "This raid does not exist any more.", cancellationToken);
            return;
        }

        float? moment = float.TryParse(context.Request.Query["t"], NumberStyles.Float, CultureInfo.InvariantCulture, out float second) && second is >= 0 and < 100_000 ? second : null;
        byte[] report = await Task.Run(() => _reports.Make(found, file, moment), cancellationToken);
        context.Response.ContentType = "application/zip";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.ContentDisposition = $"attachment; filename=\"bug-report-{raid}.zip\"";
        context.Response.ContentLength = report.Length;
        await context.Response.Body.WriteAsync(report, cancellationToken);
    }

    private bool MayDelete(HttpContext context) => _anybodyMayDelete || IsHere(context);

    /// <summary>A browser on this computer may also use its address in the network.</summary>
    private static bool IsHere(HttpContext context) =>
        (context.Connection.RemoteIpAddress is { } from && (IPAddress.IsLoopback(from) || from.Equals(context.Connection.LocalIpAddress)));

    private async Task Delete(HttpContext context, CancellationToken cancellationToken)
    {
        if (!MayDelete(context) || !context.Request.Headers.ContainsKey(OwnHeader))
        {
            await Refuse(context, 403, "Raids can be deleted only on the computer of the server", cancellationToken);
            return;
        }

        string[]? raids = null;
        try
        {
            raids = context.Request.ContentLength is > 0 and < MostBytes ? await JsonSerializer.DeserializeAsync<string[]>(context.Request.Body, cancellationToken: cancellationToken) : null;
        }
        catch (JsonException)
        {
            // Answered below.
        }

        if (raids is null)
        {
            await Refuse(context, 400, "The list of raids is not valid", cancellationToken);
            return;
        }

        RaidRemoval result = _library.Delete(raids.OfType<string>());
        logger.Info($"[{ModInfo.Name}] {result.Deleted} raids deleted in the browser, {result.Bytes / 1_000_000} MB.");
        await Send(context, "application/json", JsonSerializer.Serialize(result, ReplayJson.Options), cancellationToken);
    }

    private Task SendRaid(HttpContext context, string raid, CancellationToken cancellationToken)
    {
        if (_library.Find(raid) is not { } file)
        {
            return Refuse(context, 404, "This raid does not exist any more.", cancellationToken);
        }

        Replay replay = ReplayReader.Load(file);
        replay.Name = raid;
        return Send(context, "application/json", JsonSerializer.Serialize(replay, ReplayJson.Options), cancellationToken);
    }

    private Task SendPart(HttpContext context, string name, Func<string, string, string?> find, CancellationToken cancellationToken)
    {
        if (name.Split('/') is not [var map, var file] || find(map, file) is not { } path)
        {
            return Refuse(context, 404, "There is no such file.", cancellationToken);
        }

        context.Response.ContentType = Path.GetExtension(file) switch { ".jpg" => "image/jpeg", ".json" => "application/json", _ => "application/octet-stream" };
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.ContentLength = new FileInfo(path).Length;
        return context.Response.SendFileAsync(path, cancellationToken);
    }

    private Settings Read(string config)
    {
        try
        {
            return File.Exists(config) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(config), Lenient) ?? new Settings() : new Settings();
        }
        catch (Exception error) when (error is JsonException or IOException)
        {
            logger.Warning($"[{ModInfo.Name}] {config} could not be read: {error.Message}");
            return new Settings();
        }
    }

    private static Task Refuse(HttpContext context, int code, string text, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = code;
        return Send(context, "text/plain; charset=utf-8", text, cancellationToken);
    }

    private static Task Send(HttpContext context, string type, string text, CancellationToken cancellationToken)
    {
        context.Response.ContentType = type;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XFrameOptions = "DENY";
        return context.Response.WriteAsync(text, cancellationToken);
    }

    private sealed record Settings(List<string>? MoreGameFolders = null, bool DeleteRaidsFromOtherComputers = false);
}

/// <summary>Starts late, so that the address stands near the end of the server's window.</summary>
[Injectable(TypePriority = int.MaxValue)]
public sealed class ServerMod(ReplayPages pages) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        pages.Start();
        return Task.CompletedTask;
    }
}
