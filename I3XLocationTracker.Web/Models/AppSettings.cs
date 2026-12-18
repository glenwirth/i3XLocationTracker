using System.Text.Json.Serialization;
using I3XLocationTracker.Services;

namespace I3XLocationTracker.Models;

/// <summary>The connection dialog's fields, persisted between app runs.</summary>
public sealed class AppSettings
{
    private string _baseUrl = "http://localhost:8885";

    /// <summary>The Intelligence Hub server's address. The login and i3X paths are added to it.</summary>
    [JsonPropertyName("baseUrl")]
    public string BaseUrl
    {
        get => _baseUrl;
        set => _baseUrl = ToServerAddress(value);
    }

    [JsonPropertyName("username")] public string Username { get; set; } = "";
    [JsonPropertyName("typeFilter")] public string TypeFilter { get; set; } = "type:Location";

    // Write Command panel
    [JsonPropertyName("writeElementId")] public string WriteElementId { get; set; } = "";
    [JsonPropertyName("writeCommand")] public string WriteCommand { get; set; } = "STOP";
    [JsonPropertyName("writeColor")] public string WriteColor { get; set; } = "NONE";

    /// <summary>DPAPI-protected (current user), Base64-encoded. Empty when no password is set. Never plain text.</summary>
    [JsonPropertyName("protectedPassword")] public string ProtectedPassword { get; set; } = "";

    // Earlier versions asked for the full i3X address, so accept one that still ends in the i3X path.
    private static string ToServerAddress(string? url)
    {
        var address = (url ?? "").Trim().TrimEnd('/');
        return address.EndsWith(I3xClient.ApiPath, StringComparison.OrdinalIgnoreCase)
            ? address[..^I3xClient.ApiPath.Length].TrimEnd('/')
            : address;
    }
}
