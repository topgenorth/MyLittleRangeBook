using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyLittleRangeBook.GUI;
using NSubstitute;
using Serilog;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    public class GitHubGuiReleaseUpdaterTests
    {
        [Theory]
        [InlineData("v1.2.4", "1.2.3-local+abcdef.local", true)]
        [InlineData("v1.2.3", "1.2.3+abcdef.run.1", false)]
        [InlineData("v1.2.2", "1.2.3", false)]
        public void IsNewerVersion_ComparesReleaseAndRunningVersions(string releaseTag, string currentVersion,
                                                                      bool expected)
        {
            GitHubGuiReleaseUpdater.IsNewerVersion(releaseTag, currentVersion).ShouldBe(expected);
        }

        [Fact]
        public void FindGuiArchiveAssetName_SelectsWindowsArchive()
        {
            string archive = "MyLittleRangeBook-GUI-1.2.4+abc.run.1.attempt.1-win-x64.zip";

            GitHubGuiReleaseUpdater.FindGuiArchiveAssetName("v1.2.4", OSPlatform.Windows, [archive])
                                   .ShouldBe(archive);
        }

        [Fact]
        public void FindGuiArchiveAssetName_SelectsLinuxArchive()
        {
            string archive = "MyLittleRangeBook-GUI-1.2.4+abc.run.1.attempt.1-linux-x64.tar.gz";

            GitHubGuiReleaseUpdater.FindGuiArchiveAssetName("v1.2.4", OSPlatform.Linux, [archive])
                                   .ShouldBe(archive);
        }

        [Fact]
        public void FindGuiArchiveAssetName_SelectsMacOsArchive()
        {
            string archive = "MyLittleRangeBook-GUI-1.2.4+abc.run.1.attempt.1-osx-x64.tar.gz";

            GitHubGuiReleaseUpdater.FindGuiArchiveAssetName("v1.2.4", OSPlatform.OSX, [archive])
                                   .ShouldBe(archive);
        }

        [Fact]
        public void FindGuiArchiveAssetName_RejectsPrereleaseTag()
        {
            Should.Throw<InvalidDataException>(() =>
                GitHubGuiReleaseUpdater.FindGuiArchiveAssetName("v1.2.4-rc.1", OSPlatform.Windows, []));
        }

        [Fact]
        public async Task InstallUpdateAsync_VerifiesArchiveAndStartsUpdate()
        {
            using Fixture fixture = new();
            GitHubGuiReleaseUpdater updater = new(fixture.HttpClient, fixture.Launcher, fixture.Logger);

            GuiReleaseCheckResult check = await updater.CheckForUpdateAsync("1.2.3+current.run.1",
                TestContext.Current.CancellationToken);

            GuiReleaseUpdate update = check.Update.ShouldNotBeNull();
            update.Version.ShouldBe(new Version(1, 2, 4));
            fixture.Handler.RequestedUris.Count.ShouldBe(1);
            fixture.Launcher.StagedExecutablePath.ShouldBeNull();

            await updater.InstallUpdateAsync(update, TestContext.Current.CancellationToken);

            fixture.Launcher.StagedContent.ShouldBe(fixture.ExecutableContent);
            fixture.Launcher.StagedExecutablePath.ShouldNotBeNull();
            fixture.Handler.RequestedUris.ShouldContain(fixture.ArchiveUrl);
            fixture.Handler.RequestedUris.ShouldContain(fixture.ChecksumUrl);
            fixture.Logger.Received(1).Information("Verified SHA-256 checksum for GUI release archive {ArchiveName}",
                                                  fixture.ArchiveName);
            fixture.Logger.Received(1).Information("Started GUI update to version {ReleaseVersion}", new Version(1, 2, 4));
        }

        [Fact]
        public async Task InstallUpdateAsync_RejectsChecksumMismatchWithoutStartingUpdate()
        {
            using Fixture fixture = new(checksumOverride: new string('0', 64));
            GitHubGuiReleaseUpdater updater = new(fixture.HttpClient, fixture.Launcher, fixture.Logger);

            GuiReleaseCheckResult check = await updater.CheckForUpdateAsync("1.2.3",
                TestContext.Current.CancellationToken);

            await Should.ThrowAsync<InvalidDataException>(() => updater.InstallUpdateAsync(check.Update!,
                TestContext.Current.CancellationToken));

            fixture.Launcher.StagedExecutablePath.ShouldBeNull();
        }

        [Fact]
        public async Task CheckForUpdateAsync_DoesNotDownloadWhenAlreadyCurrent()
        {
            using Fixture fixture = new();
            GitHubGuiReleaseUpdater updater = new(fixture.HttpClient, fixture.Launcher, fixture.Logger);

            GuiReleaseCheckResult result = await updater.CheckForUpdateAsync("1.2.4+current.run.1",
                TestContext.Current.CancellationToken);

            result.Update.ShouldBeNull();
            result.LatestVersion.ShouldBe(new Version(1, 2, 4));
            fixture.Launcher.StagedExecutablePath.ShouldBeNull();
            fixture.Handler.RequestedUris.Count.ShouldBe(1);
        }

        [Fact]
        public async Task CheckForUpdateAsync_ReportsMissingChecksumAsset()
        {
            using Fixture fixture = new(includeChecksumAsset: false);
            GitHubGuiReleaseUpdater updater = new(fixture.HttpClient, fixture.Launcher, fixture.Logger);

            await Should.ThrowAsync<InvalidDataException>(() => updater.CheckForUpdateAsync("1.2.3",
                TestContext.Current.CancellationToken));

            fixture.Launcher.StagedExecutablePath.ShouldBeNull();
            fixture.Handler.RequestedUris.Count.ShouldBe(1);
        }

        sealed class Fixture : IDisposable
        {
            const string LatestReleaseApiUrl = "https://api.github.com/repos/topgenorth/MyLittleRangeBook/releases/latest";
            const string ArchiveDownloadUrl = "https://github.com/download/gui-archive";
            const string ChecksumDownloadUrl = "https://github.com/download/checksums";
            readonly FakeHttpMessageHandler _handler;

            public readonly FakeGuiUpdateLauncher Launcher = new();
            public readonly ILogger Logger = Substitute.For<ILogger>();
            public readonly byte[] ExecutableContent = Encoding.UTF8.GetBytes("verified GUI executable");
            public string ArchiveName { get; }
            public string ArchiveUrl => ArchiveDownloadUrl;
            public string ChecksumUrl => ChecksumDownloadUrl;
            public HttpClient HttpClient { get; }
            public FakeHttpMessageHandler Handler => _handler;

            public Fixture(bool includeChecksumAsset = true, string? checksumOverride = null)
            {
                (OSPlatform platform, string runtimeIdentifier, string archiveExtension, string executableName) = GetCurrentPlatform();
                string archiveName = $"MyLittleRangeBook-GUI-1.2.4+abc.run.1.attempt.1-{runtimeIdentifier}{archiveExtension}";
                ArchiveName = archiveName;
                byte[] archiveContent = CreateArchive(platform, executableName, ExecutableContent);
                string actualHash = Convert.ToHexString(SHA256.HashData(archiveContent)).ToLowerInvariant();
                string checksumContent = $"{checksumOverride ?? actualHash}  {archiveName}{Environment.NewLine}";
                object[] assets = includeChecksumAsset
                    ?
                    [
                        new { name = archiveName, browser_download_url = ArchiveDownloadUrl },
                        new { name = "SHA256SUMS.txt", browser_download_url = ChecksumDownloadUrl }
                    ]
                    :
                    [new { name = archiveName, browser_download_url = ArchiveDownloadUrl }];
                string releaseJson = JsonSerializer.Serialize(new
                {
                    tag_name = "v1.2.4",
                    draft = false,
                    prerelease = false,
                    assets
                });

                _handler = new FakeHttpMessageHandler(request =>
                {
                    if (request.RequestUri?.AbsoluteUri == LatestReleaseApiUrl)
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent(releaseJson, Encoding.UTF8, "application/json")
                        };
                    }

                    if (request.RequestUri?.AbsoluteUri == ArchiveDownloadUrl)
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new ByteArrayContent(archiveContent)
                        };
                    }

                    if (request.RequestUri?.AbsoluteUri == ChecksumDownloadUrl)
                    {
                        return new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = new StringContent(checksumContent, Encoding.UTF8)
                        };
                    }

                    return new HttpResponseMessage(HttpStatusCode.NotFound);
                });
                HttpClient = new HttpClient(_handler);
            }

            public void Dispose()
            {
                HttpClient.Dispose();
                Launcher.Dispose();
            }

            static (OSPlatform Platform, string RuntimeIdentifier, string ArchiveExtension, string ExecutableName)
                GetCurrentPlatform()
            {
                if (OperatingSystem.IsWindows())
                {
                    return (OSPlatform.Windows, "win-x64", ".zip", "mlrb-gui.exe");
                }

                if (OperatingSystem.IsLinux())
                {
                    return (OSPlatform.Linux, "linux-x64", ".tar.gz", "mlrb-gui");
                }

                return (OSPlatform.OSX, "osx-x64", ".tar.gz", "mlrb-gui");
            }

            static byte[] CreateArchive(OSPlatform platform, string executableName, byte[] executableContent)
            {
                using MemoryStream archiveStream = new();
                if (platform == OSPlatform.Windows)
                {
                    using (ZipArchive archive = new(archiveStream, ZipArchiveMode.Create, true))
                    {
                        using Stream entry = archive.CreateEntry(executableName).Open();
                        entry.Write(executableContent);
                    }

                    return archiveStream.ToArray();
                }

                using (MemoryStream tarStream = new())
                {
                    using (TarWriter tarWriter = new(tarStream, TarEntryFormat.Pax, true))
                    {
                        tarWriter.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, executableName)
                        {
                            DataStream = new MemoryStream(executableContent)
                        });
                    }

                    tarStream.Position = 0;
                    using (GZipStream gzipStream = new(archiveStream, CompressionLevel.Optimal, true))
                    {
                        tarStream.CopyTo(gzipStream);
                    }
                }

                return archiveStream.ToArray();
            }
        }

        sealed class FakeGuiUpdateLauncher : IGuiUpdateLauncher, IDisposable
        {
            public string? StagedExecutablePath { get; private set; }
            public byte[]? StagedContent { get; private set; }

            public void StartUpdateAndRestart(string stagedExecutablePath)
            {
                StagedExecutablePath = stagedExecutablePath;
                StagedContent = File.ReadAllBytes(stagedExecutablePath);
            }

            public void Dispose()
            {
                if (StagedExecutablePath is not null)
                {
                    Directory.Delete(Path.GetDirectoryName(StagedExecutablePath)!, true);
                }
            }
        }

        sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
        {
            public List<string> RequestedUris { get; } = [];

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                     CancellationToken cancellationToken)
            {
                RequestedUris.Add(request.RequestUri!.AbsoluteUri);
                return Task.FromResult(responseFactory(request));
            }
        }
    }
}