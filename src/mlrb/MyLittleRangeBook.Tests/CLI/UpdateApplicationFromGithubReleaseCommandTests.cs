using System.IO.Compression;
using System.Formats.Tar;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyLittleRangeBook.Tests.CLI
{
    public sealed class UpdateApplicationFromGithubReleaseCommandTests
    {
        [Fact]
        public void FindCliArchiveAssetName_SelectsArchiveForEachSupportedPlatform()
        {
            string[] assets =
            [
                "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip",
                "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-linux-x64.tar.gz",
                "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-osx-x64.tar.gz"
            ];

            GitHubReleaseArchiveDownloader.FindCliArchiveAssetName("v1.2.3", OSPlatform.Windows, assets)
                .ShouldBe(assets[0]);
            GitHubReleaseArchiveDownloader.FindCliArchiveAssetName("v1.2.3", OSPlatform.Linux, assets)
                .ShouldBe(assets[1]);
            GitHubReleaseArchiveDownloader.FindCliArchiveAssetName("v1.2.3", OSPlatform.OSX, assets)
                .ShouldBe(assets[2]);
        }

        [Fact]
        public void FindCliArchiveAssetName_RejectsMissingPlatformAsset()
        {
            Should.Throw<InvalidDataException>(() =>
                GitHubReleaseArchiveDownloader.FindCliArchiveAssetName(
                    "v1.2.3", OSPlatform.Windows, ["MyLittleRangeBook-CLI-1.2.3+abc-linux-x64.tar.gz"]));
        }

        [Fact]
        public async Task DownloadAndVerifyLatestCliArchiveAsync_AcceptsMatchingChecksum()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            byte[] archiveBytes = Encoding.UTF8.GetBytes("verified archive bytes");
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip";
            string checksum = Convert.ToHexString(SHA256.HashData(archiveBytes)).ToLowerInvariant();
            using HttpClient client = CreateHttpClient(archiveName, archiveBytes, $"{checksum}  {archiveName}\n");
            ILogger logger = Substitute.For<ILogger>();
            GitHubReleaseArchiveDownloader downloader = new(client, logger);
            string downloadDirectory = CreateTemporaryDirectory();

            try
            {
                string archivePath = await downloader.DownloadAndVerifyLatestCliArchiveAsync(
                    OSPlatform.Windows, downloadDirectory, cancellationToken);

                Path.GetFileName(archivePath).ShouldBe(archiveName);
                (await File.ReadAllBytesAsync(archivePath, cancellationToken)).ShouldBe(archiveBytes);
                logger.Received(1).Information("Verified SHA-256 checksum for CLI release archive {ArchiveName}",
                                               archiveName);
            }
            finally
            {
                Directory.Delete(downloadDirectory, true);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
        public async Task DownloadAndVerifyLatestCliArchiveAsync_RejectsMissingOrMismatchedChecksum(string checksum)
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            byte[] archiveBytes = Encoding.UTF8.GetBytes("archive bytes");
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip";
            string manifest = string.IsNullOrEmpty(checksum) ? string.Empty : $"{checksum}  {archiveName}\n";
            using HttpClient client = CreateHttpClient(archiveName, archiveBytes, manifest);
            GitHubReleaseArchiveDownloader downloader = new(client);
            string downloadDirectory = CreateTemporaryDirectory();

            try
            {
                await Should.ThrowAsync<InvalidDataException>(() =>
                    downloader.DownloadAndVerifyLatestCliArchiveAsync(OSPlatform.Windows, downloadDirectory,
                                                                      cancellationToken));
            }
            finally
            {
                Directory.Delete(downloadDirectory, true);
            }
        }

        [Fact]
        public async Task DownloadAndVerifyLatestCliArchiveAsync_ReportsMissingRelease()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            using HttpClient client = CreateHttpClient("archive.zip", [], string.Empty, HttpStatusCode.NotFound);
            GitHubReleaseArchiveDownloader downloader = new(client);
            string downloadDirectory = CreateTemporaryDirectory();

            try
            {
                await Should.ThrowAsync<HttpRequestException>(() =>
                    downloader.DownloadAndVerifyLatestCliArchiveAsync(OSPlatform.Windows, downloadDirectory,
                                                                      cancellationToken));
            }
            finally
            {
                Directory.Delete(downloadDirectory, true);
            }
        }

        [Fact]
        public async Task DownloadAndVerifyLatestCliArchiveAsync_ReportsMissingPlatformAsset()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            using HttpClient client = CreateHttpClient("archive.zip", [], string.Empty, includeArchive: false);
            GitHubReleaseArchiveDownloader downloader = new(client);
            string downloadDirectory = CreateTemporaryDirectory();

            try
            {
                await Should.ThrowAsync<InvalidDataException>(() =>
                    downloader.DownloadAndVerifyLatestCliArchiveAsync(OSPlatform.Windows, downloadDirectory,
                                                                      cancellationToken));
            }
            finally
            {
                Directory.Delete(downloadDirectory, true);
            }
        }

        [Fact]
        public async Task DownloadAndVerifyLatestCliArchiveAsync_ReportsArchiveDownloadFailure()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip";
            using HttpClient client = CreateHttpClient(archiveName, [], string.Empty,
                                                       archiveStatus: HttpStatusCode.InternalServerError);
            GitHubReleaseArchiveDownloader downloader = new(client);
            string downloadDirectory = CreateTemporaryDirectory();

            try
            {
                await Should.ThrowAsync<HttpRequestException>(() =>
                    downloader.DownloadAndVerifyLatestCliArchiveAsync(OSPlatform.Windows, downloadDirectory,
                                                                      cancellationToken));
            }
            finally
            {
                Directory.Delete(downloadDirectory, true);
            }
        }

        [Fact]
        public async Task InstallLatestCliExecutableAsync_DoesNotReplaceInstalledExecutableWhenChecksumFails()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            byte[] archiveBytes = Encoding.UTF8.GetBytes("unverified archive bytes");
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip";
            using HttpClient client = CreateHttpClient(archiveName, archiveBytes, string.Empty);
            GitHubReleaseArchiveDownloader downloader = new(client);
            string temporaryDirectory = CreateTemporaryDirectory();
            string downloadDirectory = Path.Combine(temporaryDirectory, "download");
            string destinationPath = Path.Combine(temporaryDirectory, "install", "mlrb.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            await File.WriteAllTextAsync(destinationPath, "installed executable", cancellationToken);

            try
            {
                await Should.ThrowAsync<InvalidDataException>(() => downloader.InstallLatestCliExecutableAsync(
                    OSPlatform.Windows, "mlrb.exe", downloadDirectory, destinationPath,
                    cancellationToken: cancellationToken));

                (await File.ReadAllTextAsync(destinationPath, cancellationToken)).ShouldBe("installed executable");
                File.Exists(destinationPath + ".old").ShouldBeFalse();
            }
            finally
            {
                Directory.Delete(temporaryDirectory, true);
            }
        }

        [Fact]
        public async Task InstallLatestCliExecutableAsync_LeavesInstalledExecutableUntouchedWhenExtractionFails()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            byte[] archiveBytes = Encoding.UTF8.GetBytes("not a zip archive");
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip";
            string checksum = Convert.ToHexString(SHA256.HashData(archiveBytes)).ToLowerInvariant();
            using HttpClient client = CreateHttpClient(archiveName, archiveBytes, $"{checksum}  {archiveName}\n");
            GitHubReleaseArchiveDownloader downloader = new(client);
            string temporaryDirectory = CreateTemporaryDirectory();
            string downloadDirectory = Path.Combine(temporaryDirectory, "download");
            string destinationPath = Path.Combine(temporaryDirectory, "install", "mlrb.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            await File.WriteAllTextAsync(destinationPath, "installed executable", cancellationToken);

            try
            {
                await Should.ThrowAsync<InvalidDataException>(() => downloader.InstallLatestCliExecutableAsync(
                    OSPlatform.Windows, "mlrb.exe", downloadDirectory, destinationPath,
                    cancellationToken: cancellationToken));

                (await File.ReadAllTextAsync(destinationPath, cancellationToken)).ShouldBe("installed executable");
                File.Exists(destinationPath + ".old").ShouldBeFalse();
            }
            finally
            {
                Directory.Delete(temporaryDirectory, true);
            }
        }

        [Fact]
        public async Task InstallLatestCliExecutableAsync_ReplacesAndBacksUpExistingExecutable()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            byte[] archiveBytes = CreateZipArchive("mlrb.exe", "updated executable");
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-win-x64.zip";
            string checksum = Convert.ToHexString(SHA256.HashData(archiveBytes)).ToLowerInvariant();
            using HttpClient client = CreateHttpClient(archiveName, archiveBytes, $"{checksum}  {archiveName}\n");
            GitHubReleaseArchiveDownloader downloader = new(client);
            string temporaryDirectory = CreateTemporaryDirectory();
            string downloadDirectory = Path.Combine(temporaryDirectory, "download");
            string destinationPath = Path.Combine(temporaryDirectory, "install", "mlrb.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            await File.WriteAllTextAsync(destinationPath, "installed executable", cancellationToken);

            try
            {
                await downloader.InstallLatestCliExecutableAsync(
                    OSPlatform.Windows, "mlrb.exe", downloadDirectory, destinationPath,
                    cancellationToken: cancellationToken);

                (await File.ReadAllTextAsync(destinationPath, cancellationToken)).ShouldBe("updated executable");
                (await File.ReadAllTextAsync(destinationPath + ".old", cancellationToken))
                    .ShouldBe("installed executable");
            }
            finally
            {
                Directory.Delete(temporaryDirectory, true);
            }
        }

        [Fact]
        public async Task InstallLatestCliExecutableAsync_ExtractsFromTarGzipReleaseArchive()
        {
            CancellationToken cancellationToken = TestContext.Current.CancellationToken;
            byte[] archiveBytes = CreateTarGZipArchive("MyLittleRangeBook-CLI/mlrb", "updated executable");
            string archiveName = "MyLittleRangeBook-CLI-1.2.3+abc.run.4.attempt.1-linux-x64.tar.gz";
            string checksum = Convert.ToHexString(SHA256.HashData(archiveBytes)).ToLowerInvariant();
            using HttpClient client = CreateHttpClient(archiveName, archiveBytes, $"{checksum}  {archiveName}\n");
            GitHubReleaseArchiveDownloader downloader = new(client);
            string temporaryDirectory = CreateTemporaryDirectory();
            string downloadDirectory = Path.Combine(temporaryDirectory, "download");
            string destinationPath = Path.Combine(temporaryDirectory, "install", "mlrb");

            try
            {
                await downloader.InstallLatestCliExecutableAsync(
                    OSPlatform.Linux, "mlrb", downloadDirectory, destinationPath,
                    cancellationToken: cancellationToken);

                (await File.ReadAllTextAsync(destinationPath, cancellationToken)).ShouldBe("updated executable");
            }
            finally
            {
                Directory.Delete(temporaryDirectory, true);
            }
        }

        static HttpClient CreateHttpClient(string archiveName, byte[] archiveBytes, string checksumManifest,
                                           HttpStatusCode releaseStatus = HttpStatusCode.OK,
                                           HttpStatusCode archiveStatus = HttpStatusCode.OK,
                                           bool includeArchive = true)
        {
            object checksumAsset = new { name = "SHA256SUMS.txt", browser_download_url = "https://github.com/test/checksums" };
            object[] assets = includeArchive
                ? [new { name = archiveName, browser_download_url = "https://github.com/test/archive" }, checksumAsset]
                : [checksumAsset];
            string releaseJson = JsonSerializer.Serialize(new
            {
                tag_name = "v1.2.3",
                draft = false,
                prerelease = false,
                assets
            });

            CallbackHttpMessageHandler handler = new(request => request.RequestUri!.AbsolutePath switch
            {
                "/repos/topgenorth/MyLittleRangeBook/releases/latest" =>
                    new HttpResponseMessage(releaseStatus) { Content = new StringContent(releaseJson) },
                "/test/checksums" =>
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(checksumManifest) },
                "/test/archive" =>
                    new HttpResponseMessage(archiveStatus) { Content = new ByteArrayContent(archiveBytes) },
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            });

            return new HttpClient(handler);
        }

        static byte[] CreateZipArchive(string entryName, string contents)
        {
            using MemoryStream archiveStream = new();
            using (ZipArchive archive = new(archiveStream, ZipArchiveMode.Create, true))
            {
                ZipArchiveEntry entry = archive.CreateEntry(entryName);
                using Stream entryStream = entry.Open();
                byte[] entryBytes = Encoding.UTF8.GetBytes(contents);
                entryStream.Write(entryBytes);
            }

            return archiveStream.ToArray();
        }

        static byte[] CreateTarGZipArchive(string entryName, string contents)
        {
            using MemoryStream archiveStream = new();
            using (GZipStream gzipStream = new(archiveStream, CompressionLevel.Optimal, true))
            using (TarWriter tarWriter = new(gzipStream, TarEntryFormat.Pax, true))
            {
                byte[] entryBytes = Encoding.UTF8.GetBytes(contents);
                using MemoryStream entryStream = new(entryBytes);
                PaxTarEntry entry = new(TarEntryType.RegularFile, entryName) { DataStream = entryStream };
                tarWriter.WriteEntry(entry);
            }

            return archiveStream.ToArray();
        }

        static string CreateTemporaryDirectory()
        {
            string directory = Path.Combine(Path.GetTempPath(), $"mlrb-release-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            return directory;
        }

        sealed class CallbackHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
            : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                                                                    CancellationToken cancellationToken)
            {
                return Task.FromResult(responseFactory(request));
            }
        }
    }
}