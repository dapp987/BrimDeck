using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrimDeck.Core;

// A release notice, never an installation manifest. No GitHub-supplied URL is opened.
public sealed class EnhancedFeed
{
    private const string Repository = "https://github.com/dapp987/BrimDeck";
    internal const string Endpoint = "https://api.github.com/repos/dapp987/BrimDeck/releases?per_page=100";
    private const string Prefix = "Enhanced ";
    private const string Tag = "enhanced-v";
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024
    };

    private readonly HttpClient _client;
    private readonly Version _current;
    private EnhancedFeed(HttpClient client, Version current) { _client = client; _current = current; }

    public static EnhancedFeed? Open(string directory) => Open(directory, Client);
    internal static EnhancedFeed? Open(string directory, HttpClient client)
    {
        if (!PortableUpdate.IsPortable(directory)) return null;
        try
        {
            var path = Path.Combine(directory, "BrimDeck.enhanced");
            if (!File.Exists(path) || new FileInfo(path).Length > 64) return null;
            return Parse(File.ReadAllText(path).Trim()) is { } current ? new(client, current) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static Version? Parse(string text) =>
        Version.TryParse(text, out var version) && version.Build >= 0 && version.Revision < 0 && version.ToString() == text
            ? version : null;

    internal bool IsNewer(string label) => label.StartsWith(Prefix, StringComparison.Ordinal) &&
        Parse(label[Prefix.Length..]) is { } version && version > _current;

    public static string? ReleasePage(string? label) => label?.StartsWith(Prefix, StringComparison.Ordinal) == true &&
        Parse(label[Prefix.Length..]) is { } version ? $"{Repository}/releases/tag/{Tag}{version}" : null;

    private sealed record Release([property: JsonPropertyName("tag_name")] string? TagName,
        bool? Draft, bool? Prerelease, Asset?[]? Assets);
    private sealed record Asset(string? Name, long Size, string? State, string? Digest,
        [property: JsonPropertyName("browser_download_url")] string? Url);

    internal async Task<AppRelease?> CheckAsync(CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        request.Headers.UserAgent.ParseAdd("BrimDeck-Enhanced/" + _current);
        using var response = await _client.SendAsync(request, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
        var releases = JsonSerializer.Deserialize<Release?[]>(json, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Missing Enhanced release list.");
        Version latest = _current;
        AppRelease? result = null;
        foreach (var release in releases)
        {
            if (release is not { Draft: false, Prerelease: false, TagName: { } tag, Assets: { } assets } ||
                !tag.StartsWith(Tag, StringComparison.Ordinal) || Parse(tag[Tag.Length..]) is not { } version ||
                version <= latest) continue;
            var name = $"BrimDeck-Enhanced-{version}.zip";
            var matches = assets.Where(asset => asset?.Name == name).ToArray();
            if (matches is not [{ State: "uploaded", Size: > 0 and <= 1073741824, Digest: { Length: 71 } digest } file] ||
                file.Url != $"{Repository}/releases/download/{tag}/{name}" ||
                !digest.StartsWith("sha256:", StringComparison.Ordinal) || !digest[7..].All(char.IsAsciiHexDigit)) continue;
            latest = version;
            result = new(Prefix + version, $"{name}\nSHA-256 {digest[7..]}", file.Size);
        }
        return result;
    }
}
