using System.Text.Json.Serialization;
using I3XLocationTracker.Services;

namespace I3XLocationTracker.Models;

/// <summary>The connection dialog's fields, persisted between app runs.</summary>
public sealed class AppSettings
{
    // The Docker image sets I3X_BASE_URL, because localhost inside a container is the container itself.
    private static readonly string DefaultBaseUrl =
        Environment.GetEnvironmentVariable("I3X_BASE_URL") is { Length: > 0 } url ? url : "http://localhost:8885";
    private const string DefaultUsername = "administrator";

    private string _baseUrl = DefaultBaseUrl;
    private string _username = DefaultUsername;

    /// <summary>The Intelligence Hub server's address. The login and i3X paths are added to it.</summary>
    [JsonPropertyName("baseUrl")]
    public string BaseUrl
    {
        get => _baseUrl;
        set => _baseUrl = ToServerAddress(value);
    }

    [JsonPropertyName("username")]
    public string Username
    {
        get => _username;
        set => _username = string.IsNullOrWhiteSpace(value) ? DefaultUsername : value.Trim();
    }

    [JsonPropertyName("typeFilter")] public string TypeFilter { get; set; } = "type:Location";

    // Write Command panel
    [JsonPropertyName("writeElementId")] public string WriteElementId { get; set; } = "";
    [JsonPropertyName("writeCommand")] public string WriteCommand { get; set; } = "STOP";
    [JsonPropertyName("writeColor")] public string WriteColor { get; set; } = "NONE";

    /// <summary>DPAPI-protected (current user), Base64-encoded. Empty when no password is set. Never plain text.</summary>
    [JsonPropertyName("protectedPassword")] public string ProtectedPassword { get; set; } = "";

    // Blank means the default, and http:// is assumed when left off. Earlier versions asked for the full
    // i3X address, so one that still ends in the i3X path is accepted too.
    private static string ToServerAddress(string? url)
    {
        var address = (url ?? "").Trim().TrimEnd('/');
        if (address.Length == 0) address = DefaultBaseUrl.TrimEnd('/');
        if (!address.Contains("://")) address = "http://" + address;
        return address.EndsWith(I3xClient.ApiPath, StringComparison.OrdinalIgnoreCase)
            ? address[..^I3xClient.ApiPath.Length].TrimEnd('/')
            : address;
    }
}
