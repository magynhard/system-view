using System.Net;
using System.Text;
using SystemView.Core.Discovery;
using SystemView.Core.Updater;
using Xunit;

namespace SystemView.Tests;

public sealed class UpdaterTests
{
    private static string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"system-view-updater-spec-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    [Fact]
    public void ComparesSemanticVersionsAccurately()
    {
        Assert.True(Updater.IsVersionNewer("0.4.6", "0.4.5"));
        Assert.True(Updater.IsVersionNewer("v0.5.0", "0.4.9"));
        Assert.True(Updater.IsVersionNewer("0.10.0", "0.9.9"));
        Assert.True(Updater.IsVersionNewer("1.0.0", "0.9.9"));
        Assert.False(Updater.IsVersionNewer("0.4.5", "0.4.5"));
        Assert.False(Updater.IsVersionNewer("0.4.4", "0.4.5"));
        Assert.False(Updater.IsVersionNewer("0.4.5-rc1", "0.4.5"));
        Assert.True(Updater.IsVersionNewer("0.4.5", "0.4.5-rc1"));
    }

    [Fact]
    public void Enforces24HourDailyUpdateCheckCooldown()
    {
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        Assert.True(Updater.IsCheckDue(null, now));
        Assert.True(Updater.IsCheckDue("", now));
        Assert.True(Updater.IsCheckDue("invalid-ts", now));
        Assert.False(Updater.IsCheckDue((now - TimeSpan.FromHours(23)).ToString("O"), now));
        Assert.True(Updater.IsCheckDue((now - TimeSpan.FromHours(24)).ToString("O"), now));
        Assert.True(Updater.IsCheckDue((now - TimeSpan.FromHours(25)).ToString("O"), now));
    }

    [Fact]
    public void ValidatesGitHubHttpsDownloadUrlsStrictly()
    {
        Assert.True(Updater.IsAllowedDownloadUrl("https://github.com/magynhard/system-view/releases/download/0.5.0/System_View-0.5.0-x86_64.AppImage"));
        Assert.True(Updater.IsAllowedDownloadUrl("https://objects.githubusercontent.com/github-production-release-asset/foo"));
        Assert.False(Updater.IsAllowedDownloadUrl("http://github.com/magynhard/system-view/releases/download/0.5.0/a.AppImage"));
        Assert.False(Updater.IsAllowedDownloadUrl("https://evil.example.com/a.AppImage"));
    }

    [Fact]
    public void ParsesGitHubReleaseJsonSkipsDraftsPrereleasesAndMatchesAppImageAssets()
    {
        const string json = """
            {
              "tag_name": "0.5.1",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/magynhard/system-view/releases/tag/0.5.1",
              "body": "- Added C# updater\n- Flatpak shortcut",
              "assets": [
                {
                  "name": "System_View-0.5.1-x86_64.AppImage",
                  "size": 36000000,
                  "browser_download_url": "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.AppImage"
                },
                {
                  "name": "System_View-0.5.1-x86_64.AppImage.sha256",
                  "size": 100,
                  "browser_download_url": "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.AppImage.sha256"
                },
                {
                  "name": "System_View-0.5.1-x86_64.flatpak",
                  "size": 1800000,
                  "browser_download_url": "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.flatpak"
                }
              ]
            }
            """;

        var rel = Updater.ParseGitHubRelease(json, arch: "x86_64");
        Assert.NotNull(rel);
        Assert.Equal("0.5.1", rel!.Version);
        Assert.Equal("0.5.1", rel.TagName);
        Assert.Equal("System_View-0.5.1-x86_64.AppImage", rel.AssetName);
        Assert.True(rel.CanSelfUpdate);
        Assert.Equal(36_000_000UL, rel.AssetSize);
        Assert.Contains("Added C# updater", rel.Notes);

        var armRel = Updater.ParseGitHubRelease(json, arch: "aarch64");
        Assert.NotNull(armRel);
        Assert.False(armRel!.CanSelfUpdate);

        Assert.Null(Updater.ParseGitHubRelease(json.Replace("\"prerelease\": false", "\"prerelease\": true"), arch: "x86_64"));
    }

    [Fact]
    public void DetectsRuntimeKindAndHostSoftwareCenterInFlatpakMode()
    {
        var dir = CreateTempDir();
        try
        {
            var fakeAppImage = Path.Combine(dir, "System_View-0.5.0-x86_64.AppImage");
            File.WriteAllText(fakeAppImage, "appimage-v1");

            Assert.Equal(RuntimeKind.AppImage, Updater.DetectRuntime(appImageEnv: fakeAppImage, sandboxed: false));
            Assert.Equal(RuntimeKind.Native, Updater.DetectRuntime(appImageEnv: string.Empty, sandboxed: false));
            Assert.Equal(RuntimeKind.Flatpak, Updater.DetectRuntime(appImageEnv: fakeAppImage, sandboxed: true));

            var fakeHost = Path.Combine(dir, "host-root");
            var binDir = Path.Combine(fakeHost, "usr", "bin");
            Directory.CreateDirectory(binDir);
            var gs = Path.Combine(binDir, "gnome-software");
            File.WriteAllText(gs, "#!/bin/sh\n");
            if (OperatingSystem.IsLinux())
            {
                File.SetUnixFileMode(gs, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var sc = Updater.DetectSoftwareCenter(sandboxed: true, hostSpawn: true, hostRootPrefix: fakeHost);
            Assert.NotNull(sc);
            Assert.Equal("GNOME Software", sc!.Name);
            Assert.Equal(["flatpak-spawn", "--host", "gnome-software", "--details=de.magynhard.SystemView"], sc.Command);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void VerifiesSha256AndAtomicallyReplacesAppImageViaHttpClient()
    {
        var dir = CreateTempDir();
        try
        {
            var target = Path.Combine(dir, "System_View-0.5.0-x86_64.AppImage");
            File.WriteAllText(target, "old-appimage-binary");
            if (OperatingSystem.IsLinux())
            {
                File.SetUnixFileMode(target, (UnixFileMode)0x1ED);
            }

            const string newBytes = "new-appimage-binary-0.5.1";
            var srcTmp = Path.Combine(dir, "release-src.AppImage");
            File.WriteAllText(srcTmp, newBytes);
            var goodSha = Updater.ComputeSha256(srcTmp);

            var rel = new UpdateReleaseInfo(
                Version: "0.5.1",
                TagName: "0.5.1",
                ReleaseUrl: "https://github.com/magynhard/system-view/releases/tag/0.5.1",
                Notes: "New release",
                AssetName: "System_View-0.5.1-x86_64.AppImage",
                AssetUrl: "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.AppImage",
                Sha256Url: "https://github.com/magynhard/system-view/releases/download/0.5.1/System_View-0.5.1-x86_64.AppImage.sha256",
                AssetSize: (ulong)Encoding.UTF8.GetByteCount(newBytes));

            using var badHandler = new StubHttpMessageHandler(req =>
                req.RequestUri!.AbsoluteUri.EndsWith(".sha256", StringComparison.Ordinal)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{goodSha}  System_View-0.5.1-x86_64.AppImage\n") }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("corrupted-bytes") });
            using var badClient = Updater.CreateHttpClient(badHandler);

            var ex = Assert.Throws<UpdateException>(() => Updater.InstallAppImageUpdate(rel, target, httpClient: badClient));
            Assert.Contains("SHA-256", ex.Message);
            Assert.Equal("old-appimage-binary", File.ReadAllText(target));

            using var goodHandler = new StubHttpMessageHandler(req =>
                req.RequestUri!.AbsoluteUri.EndsWith(".sha256", StringComparison.Ordinal)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"{goodSha}  System_View-0.5.1-x86_64.AppImage\n") }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(newBytes)) });
            using var goodClient = Updater.CreateHttpClient(goodHandler);

            var stages = new List<string>();
            var updated = Updater.InstallAppImageUpdate(rel, target, p => stages.Add(p.Stage), httpClient: goodClient);
            Assert.Equal(Path.GetFullPath(target), updated);
            Assert.Equal(newBytes, File.ReadAllText(target));
            Assert.True(SubprocessRunner.IsExecutableFile(target));
            Assert.Contains("downloading", stages);
            Assert.Contains("verifying", stages);
            Assert.Contains("installing", stages);
            Assert.Contains("done", stages);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void PersistsLastUpdateCheckAtInUpdateState()
    {
        var dir = CreateTempDir();
        try
        {
            var statePath = Path.Combine(dir, "update-check.json");
            var state = new UpdateState(statePath);
            Assert.Null(state.LastUpdateCheckAt());

            var now = new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
            state.RecordUpdateCheck(now);
            Assert.Equal("2026-12-02T09:00:00Z", state.LastUpdateCheckAt());

            var reloaded = new UpdateState(statePath);
            Assert.Equal("2026-12-02T09:00:00Z", reloaded.LastUpdateCheckAt());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
