using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RPGMakerXP.Modern.Core.Services;

/// <summary>Installateur joint à une version, avec l'empreinte publiée par GitHub.</summary>
public sealed record ReleaseSetup(string FileName, Uri Url, long Size, string Sha256);

/// <summary>Version publiée. <c>Setup</c> est absent si aucun installateur vérifiable n'y est joint.</summary>
public sealed record ReleaseInfo(Version Version, Uri Page, ReleaseSetup? Setup);

/// <summary>Lit la dernière version publiée sur GitHub et télécharge son installateur.</summary>
public static partial class ReleaseFeed
{
    public const string Repository = "https://github.com/Yusiki0/RMXP-Plus";
    private const string Latest = "https://api.github.com/repos/Yusiki0/RMXP-Plus/releases/latest";

    /// <summary>Null si rien n'est encore publié. Les brouillons et préversions ne sont jamais renvoyés par cette adresse.</summary>
    public static async Task<ReleaseInfo?> LatestAsync(HttpClient client, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Latest);
        request.Headers.TryAddWithoutValidation("User-Agent", "RMXP-Plus");
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        using var response = await client.SendAsync(request, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancel));
    }

    public static ReleaseInfo? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (Flag(root, "draft") || Flag(root, "prerelease") || !VersionTag().IsMatch(Text(root, "tag_name"))) return null;
        var version = Version.Parse(Text(root, "tag_name").TrimStart('v', 'V'));
        ReleaseSetup? setup = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            foreach (var asset in assets.EnumerateArray())
            {
                string name = Text(asset, "name"), url = Text(asset, "browser_download_url"), digest = Text(asset, "digest");
                // Seulement un installateur de ce dépôt, et seulement s'il peut être vérifié après téléchargement.
                if (!SetupName().IsMatch(name) || !url.StartsWith(Repository + "/releases/download/", StringComparison.Ordinal) || !Digest().IsMatch(digest)) continue;
                setup = new ReleaseSetup(name, new Uri(url), asset.TryGetProperty("size", out var size) ? size.GetInt64() : 0, digest["sha256:".Length..].ToLowerInvariant());
            }
        return new ReleaseInfo(version, new Uri($"{Repository}/releases/tag/{Text(root, "tag_name")}"), setup);
    }

    /// <summary>Télécharge l'installateur et contrôle son empreinte. Un fichier incomplet ou modifié est supprimé et lève une erreur.</summary>
    public static async Task<string> DownloadAsync(HttpClient client, ReleaseSetup setup, string folder, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, setup.FileName);
        var partial = target + ".partiel";
        try
        {
            using (var response = await client.GetAsync(setup.Url, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var source = await response.Content.ReadAsStreamAsync(cancel))
                await using (var file = File.Create(partial))
                {
                    var buffer = new byte[81920];
                    long done = 0;
                    for (int read; (read = await source.ReadAsync(buffer, cancel)) > 0;)
                    {
                        hash.AppendData(buffer, 0, read);
                        await file.WriteAsync(buffer.AsMemory(0, read), cancel);
                        done += read;
                        if (setup.Size > 0) progress?.Report(Math.Min(1, (double)done / setup.Size));
                    }
                }
                if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(setup.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(L.T("Le fichier téléchargé ne correspond pas à celui publié. Il a été supprimé."));
            }
            File.Move(partial, target, true);
            return target;
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    private static bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
    private static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    [GeneratedRegex(@"^[vV]?\d+\.\d+\.\d+$")] private static partial Regex VersionTag();
    [GeneratedRegex(@"^RMXP-Plus-Setup-[\w.\-]+\.exe$")] private static partial Regex SetupName();
    [GeneratedRegex("^sha256:[0-9a-fA-F]{64}$")] private static partial Regex Digest();
}
