using System.Text.Json;
using I3XLocationTracker.Models;
using I3XLocationTracker.Services;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    // A service starts in System32, so it must look for wwwroot next to its own exe.
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : default,
});
builder.Host.UseWindowsService(options => options.ServiceName = "I3XLocationTrackerWeb");

// Test program: open to every computer on the network over plain HTTP, with no login.
// Anyone who can reach this port can change the connection settings and command the robots.
// Port 5085 unless overridden, e.g. `--urls http://*:5099` to run a second copy beside the service.
if (string.IsNullOrEmpty(builder.Configuration["urls"])) builder.WebHost.UseUrls("http://*:5085");

var app = builder.Build();
app.UseDefaultFiles();
// Browsers must check for a newer copy each time, or after an update they can mix an old script with a new page.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache",
});

var streamRetryDelay = TimeSpan.FromSeconds(3);
var sseJson = new JsonSerializerOptions(JsonSerializerDefaults.Web);

// ----- Settings (the password is never sent back to the page) -----

app.MapGet("/api/settings", () => ToDto(SettingsService.Load()));

app.MapPut("/api/settings", (SettingsUpdate u) =>
{
    // This page always sends a password, even if blank. Without one, it's an old copy from the browser's cache.
    if (u.Password is null)
        return Results.BadRequest(new { error = "Your browser is showing an old copy of this page. Press Ctrl+F5 to reload it." });

    var (saved, savedPassword) = SettingsService.Load();
    var settings = new AppSettings
    {
        BaseUrl = u.BaseUrl,
        Username = u.Username,
        TypeFilter = u.TypeFilter,
        WriteElementId = u.WriteElementId,
        WriteCommand = u.WriteCommand,
        WriteColor = u.WriteColor,
    };
    // Never send a saved password to a different server: changing the address means entering it again.
    var keptPassword = SameServer(saved.BaseUrl, settings.BaseUrl) ? savedPassword : "";
    SettingsService.Save(settings, u.Password.Length == 0 ? keptPassword : u.Password);
    return Results.Ok(ToDto(SettingsService.Load()));
});

// ----- i3X calls, made server-side with the saved connection settings -----

app.MapPost("/api/connect", (CancellationToken ct) => CallI3x(async client =>
{
    // Log in afresh, so a changed username or password is always checked.
    await HubLogin.ForgetTokenAsync(ct);
    var info = await client.GetInfoAsync(ct);
    // Servers answer /info without a login, so after a refused blank password check that the objects can be read.
    if (string.IsNullOrEmpty(SettingsService.Load().Password)) await client.GetObjectsAsync(null, ct);
    return Results.Ok(new { info.ServerName, info.SpecVersion });
}));

app.MapGet("/api/objects", (string? type, CancellationToken ct) => CallI3x(async client =>
    Results.Ok(await client.GetObjectsAsync(type, ct))));

app.MapPost("/api/write", (WriteRequest request, CancellationToken ct) => CallI3x(async client =>
{
    await client.WriteCurrentValueAsync(request.ElementId, request.Value, ct);
    return Results.Ok(new { success = true });
}));

// Bridges one i3X subscription to the browser as Server-Sent Events for as long as the page stays connected.
app.MapGet("/api/stream", async (string[] id, HttpContext context) =>
{
    var ct = context.RequestAborted;
    context.Response.ContentType = "text/event-stream";
    context.Response.Headers.CacheControl = "no-cache";

    async Task Send(string eventName, object payload)
    {
        await context.Response.WriteAsync($"event: {eventName}\ndata: {JsonSerializer.Serialize(payload, sseJson)}\n\n", ct);
        await context.Response.Body.FlushAsync(ct);
    }

    using var client = CreateClient();
    var clientId = $"i3x-locations-tracker-web-{Guid.NewGuid():N}";
    string subscriptionId;
    try
    {
        subscriptionId = await client.CreateSubscriptionAsync(clientId, "I3X Location Tracker (Web)", ct);
        await client.RegisterElementsAsync(clientId, subscriptionId, id, maxDepth: 1, ct);
    }
    catch (Exception ex) when (!ct.IsCancellationRequested)
    {
        await Send("fatal", $"Failed to start streaming: {ex.Message}");
        return;
    }

    try
    {
        await Send("status", "Streaming live…");
        var reconnecting = false;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await foreach (var updates in client.StreamUpdatesAsync(clientId, subscriptionId, ct))
                {
                    if (reconnecting)
                    {
                        reconnecting = false;
                        await Send("status", "Streaming live…");
                    }
                    await Send("update", updates.SelectMany(ToStreamUpdates));
                }
                await Send("status", "Stream closed by server; reconnecting…");
            }
            catch (LoginRejectedException ex)
            {
                await Send("fatal", $"Streaming stopped: {ex.Message}");
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && !ct.IsCancellationRequested)
            {
                await Send("status", $"Stream error: {ex.Message} — reconnecting…");
            }
            reconnecting = true;
            await Task.Delay(streamRetryDelay, ct);
        }
    }
    catch (Exception) when (ct.IsCancellationRequested)
    {
        // The browser closed the page or pressed Stop Tracking.
    }
    finally
    {
        await client.DeleteSubscriptionAsync(clientId, subscriptionId, CancellationToken.None);
    }
});

app.Run();

static I3xClient CreateClient()
{
    var (settings, password) = SettingsService.Load();
    return new I3xClient(settings.BaseUrl, settings.Username, password);
}

static bool SameServer(string a, string b) =>
    Uri.TryCreate(a, UriKind.Absolute, out var x) && Uri.TryCreate(b, UriKind.Absolute, out var y)
    && Uri.Compare(x, y, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

static async Task<IResult> CallI3x(Func<I3xClient, Task<IResult>> call)
{
    try
    {
        using var client = CreateClient();
        return await call(client);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
    }
}

static IEnumerable<StreamUpdate> ToStreamUpdates(SubscriptionUpdate update)
{
    var readings = LocationReading.ParseFrom(update.Value);
    if (readings.Count == 0)
        return new[] { new StreamUpdate(update.ElementId, Error: "no X/Y data") };

    return readings.Select(r => new StreamUpdate(
        update.ElementId, r.X, r.Y, r.Battery, r.IsMoving, r.Product,
        new DateTimeOffset(r.TimestampUtc).ToUnixTimeMilliseconds()));
}

static SettingsDto ToDto((AppSettings Settings, string Password) saved) => new(
    saved.Settings.BaseUrl, saved.Settings.Username, saved.Settings.TypeFilter,
    saved.Settings.WriteElementId, saved.Settings.WriteCommand, saved.Settings.WriteColor,
    HasPassword: !string.IsNullOrEmpty(saved.Password));

record SettingsDto(string BaseUrl, string Username, string TypeFilter,
    string WriteElementId, string WriteCommand, string WriteColor, bool HasPassword);

record SettingsUpdate(string BaseUrl, string Username, string TypeFilter,
    string WriteElementId, string WriteCommand, string WriteColor, string? Password);

record WriteRequest(string ElementId, JsonElement Value);

record StreamUpdate(string ElementId, double? X = null, double? Y = null, double? Battery = null,
    bool? IsMoving = null, string? Product = null, long? Timestamp = null, string? Error = null);
