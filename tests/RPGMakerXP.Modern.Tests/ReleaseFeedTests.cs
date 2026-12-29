using System.Net;
using System.Security.Cryptography;
using System.Text;
using RPGMakerXP.Modern.Core.Services;
using Xunit;

namespace RPGMakerXP.Modern.Tests;

public sealed class ReleaseFeedTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "rmxp-maj-" + Guid.NewGuid().ToString("N"));
    private static readonly byte[] Setup = Encoding.ASCII.GetBytes("installateur");
    private static string Json(string tag, string url = ReleaseFeed.Repository + "/releases/download/v9.0.0/RMXP-Plus-Setup-9.0.0.exe", string? digest = null, string extra = "") =>
        $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":false,{{extra}}"assets":[{"name":"notes.txt","browser_download_url":"x"},{"name":"RMXP-Plus-Setup-9.0.0.exe","size":12,"browser_download_url":"{{url}}","digest":"{{digest ?? "sha256:" + Convert.ToHexString(SHA256.HashData(Setup))}}"}]}""";

    private sealed class Fake(HttpStatusCode status, byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel) => Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(body) });
    }
    private static HttpClient Client(HttpStatusCode status, byte[] body) => new(new Fake(status, body));

    [Fact]
    public async Task ReadsTheLatestReleaseAndItsSetup()
    {
        var release = await ReleaseFeed.LatestAsync(Client(HttpStatusCode.OK, Encoding.UTF8.GetBytes(Json("v9.0.0"))));
        Assert.Equal((new Version(9, 0, 0), "RMXP-Plus-Setup-9.0.0.exe", 12L), (release!.Version, release.Setup!.FileName, release.Setup.Size));
        Assert.Null(await ReleaseFeed.LatestAsync(Client(HttpStatusCode.NotFound, [])));
    }

    [Fact]
    public void RefusesForeignOrUnverifiableSetups()
    {
        Assert.Null(ReleaseFeed.Parse(Json("v9.0.0", url: "https://exemple.com/RMXP-Plus-Setup-9.0.0.exe"))!.Setup);
        Assert.Null(ReleaseFeed.Parse(Json("v9.0.0", url: "https://github.com/autre/RMXP-Plus/releases/download/v9.0.0/RMXP-Plus-Setup-9.0.0.exe"))!.Setup);
        Assert.Null(ReleaseFeed.Parse(Json("v9.0.0", digest: ""))!.Setup);
        Assert.Null(ReleaseFeed.Parse(Json("version-finale")));
        Assert.Null(ReleaseFeed.Parse("""{"tag_name":"v9.0.0","prerelease":true}"""));
    }

    [Fact]
    public async Task KeepsOnlyADownloadThatMatchesThePublishedFile()
    {
        var setup = ReleaseFeed.Parse(Json("v9.0.0"))!.Setup!;
        var path = await ReleaseFeed.DownloadAsync(Client(HttpStatusCode.OK, Setup), setup, _folder);
        Assert.Equal(Setup, File.ReadAllBytes(path));
        File.Delete(path);
        await Assert.ThrowsAsync<InvalidDataException>(() => ReleaseFeed.DownloadAsync(Client(HttpStatusCode.OK, Encoding.ASCII.GetBytes("autre chose!")), setup, _folder));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }
}
