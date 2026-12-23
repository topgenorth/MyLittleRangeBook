using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyLittleRangeBook
{
    public sealed class GitHubReleaseArchiveDownloader(HttpClient httpClient, ILogger? logger = null)
    {
        readonly ILogger? _logger = logger;
        const string ReleaseApiUrl = "https://api.github.com/repos/topgenorth/MyLittleRangeBook/releases/latest";
        static readonly Regex StableTagPattern = new(
            @"^v(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        public async Task<string> DownloadAndVerifyLatestCliArchiveAsync(OSPlatform platform, string downloadDirectory,
                                                                          CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentException.ThrowIfNullOrWhiteSpace(downloadDirectory);

            _logger?.Information("Checking for the latest stable GitHub Release");
            GitHubRelease release = await GetLatestStableReleaseAsync(cancellationToken).ConfigureAwait(false);
            _logger?.Information("Found latest stable GitHub Release {ReleaseTag}", release.TagName);
            GitHubReleaseAsset[] releaseAssets = release.Assets
                ?? throw new InvalidDataException("GitHub did not return release assets.");
            string archiveName = FindCliArchiveAssetName(release.TagName!, platform,
                                                         releaseAssets.Select(asset => asset.Name ?? string.Empty));
            GitHubReleaseAsset archiveAsset = releaseAssets.SingleOrDefault(asset => asset.Name == archiveName)
                ?? throw new InvalidDataException($"The latest stable GitHub Release is missing {archiveName}.");
            GitHubReleaseAsset checksumAsset = releaseAssets.SingleOrDefault(asset => asset.Name == "SHA256SUMS.txt")
                ?? throw new InvalidDataException("The latest stable GitHub Release is missing SHA256SUMS.txt.");
            _logger?.Information("Selected CLI release archive {ArchiveName} for {Platform}", archiveName, platform);

            Directory.CreateDirectory(downloadDirectory);
            string archivePath = Path.Combine(downloadDirectory, archiveName);
            string checksumPath = Path.Combine(downloadDirectory, "SHA256SUMS.txt");
            await DownloadAssetAsync(checksumAsset, checksumPath, cancellationToken).ConfigureAwait(false);
            await DownloadAssetAsync(archiveAsset, archivePath, cancellationToken).ConfigureAwait(false);

            string expectedHash = await FindExpectedChecksumAsync(checksumPath, archiveName, cancellationToken)
               .ConfigureAwait(false)
                ?? throw new InvalidDataException($"SHA256SUMS.txt does not contain a checksum for {archiveName}.");

            await using FileStream archiveStream = File.OpenRead(archivePath);
            byte[] actualHash = await SHA256.HashDataAsync(archiveStream, cancellationToken).ConfigureAwait(false);
            byte[] expectedHashBytes = Convert.FromHexString(expectedHash);
            if (!CryptographicOperations.FixedTimeEquals(actualHash, expectedHashBytes))
            {
                throw new InvalidDataException($"SHA-256 checksum verification failed for {archiveName}.");
            }

            _logger?.Information("Verified SHA-256 checksum for CLI release archive {ArchiveName}", archiveName);
            return archivePath;
        }

        public async Task InstallLatestCliExecutableAsync(OSPlatform platform, string executableName,
                                                            string downloadDirectory, string destinationPath,
                                                            Action<Exception, string>? backupFailureLogger = null,
                                                            CancellationToken cancellationToken = default)
        {
            string archivePath = await DownloadAndVerifyLatestCliArchiveAsync(platform, downloadDirectory, cancellationToken)
               .ConfigureAwait(false);
            string executablePath = await ExtractExecutableAsync(archivePath, downloadDirectory, executableName,
                                                                  cancellationToken).ConfigureAwait(false);
            _logger?.Information("Extracted CLI executable {ExecutableName} from the verified release archive",
                                 executableName);
            string? destinationDirectory = Path.GetDirectoryName(destinationPath);
            if (string.IsNullOrWhiteSpace(destinationDirectory))
            {
                throw new InvalidOperationException("The executable installation path must include a destination directory.");
            }

            Directory.CreateDirectory(destinationDirectory);
            if (File.Exists(destinationPath))
            {
                string oldPath = destinationPath + ".old";
                try
                {
                    if (File.Exists(oldPath))
                    {
                        File.Delete(oldPath);
                    }

                    File.Move(destinationPath, oldPath);
                }
                catch (Exception ex)
                {
                    backupFailureLogger?.Invoke(ex, oldPath);
                }
            }

            File.Copy(executablePath, destinationPath, true);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(destinationPath,
                                     UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                     UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                                     UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            _logger?.Information("Installed CLI executable at {DestinationPath}", destinationPath);
        }

        public static string FindCliArchiveAssetName(string releaseTag, OSPlatform platform,
                                                      IEnumerable<string> assetNames)
        {
            Match tagMatch = StableTagPattern.Match(releaseTag);
            if (!tagMatch.Success)
            {
                throw new InvalidDataException($"Release tag '{releaseTag}' is not a stable version tag.");
            }

            (string runtimeIdentifier, string archiveExtension) = GetPlatformArchiveDetails(platform);
            string version = tagMatch.Groups["major"].Value + "." +
                             tagMatch.Groups["minor"].Value + "." + tagMatch.Groups["patch"].Value;
            string archiveNamePrefix = $"MyLittleRangeBook-CLI-{version}";
            string archiveNameSuffix = $"-{runtimeIdentifier}{archiveExtension}";
            string[] matches = assetNames.Where(name =>
                name.StartsWith(archiveNamePrefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(archiveNameSuffix, StringComparison.OrdinalIgnoreCase) &&
                (name.Length == archiveNamePrefix.Length + archiveNameSuffix.Length ||
                 name[archiveNamePrefix.Length] == '+')).ToArray();
            return matches.Length switch
                   {
                       1 => matches[0],
                       0 => throw new InvalidDataException(
                           $"The latest stable GitHub Release does not contain a CLI archive for {runtimeIdentifier}."),
                       _ => throw new InvalidDataException(
                           $"The latest stable GitHub Release contains multiple CLI archives for {runtimeIdentifier}.")
                   };
        }

        static (string RuntimeIdentifier, string ArchiveExtension) GetPlatformArchiveDetails(OSPlatform platform)
        {
            if (platform == OSPlatform.Windows)
            {
                return ("win-x64", ".zip");
            }

            if (platform == OSPlatform.Linux)
            {
                return ("linux-x64", ".tar.gz");
            }

            if (platform == OSPlatform.OSX)
            {
                return ("osx-x64", ".tar.gz");
            }

            throw new InvalidDataException("Unsupported platform. This command supports Windows, Linux, and macOS only.");
        }

        static async Task<string> ExtractExecutableAsync(string archivePath, string downloadDirectory,
                                                          string executableName, CancellationToken cancellationToken)
        {
            string extractedExecutable = Path.Combine(downloadDirectory, "extracted", executableName);
            Directory.CreateDirectory(Path.GetDirectoryName(extractedExecutable)!);

            if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using ZipArchive archive = ZipFile.OpenRead(archivePath);
                ZipArchiveEntry[] matches = archive.Entries
                                                   .Where(entry => string.Equals(entry.Name, executableName,
                                                       StringComparison.OrdinalIgnoreCase))
                                                   .ToArray();
                if (matches.Length != 1)
                {
                    throw new InvalidDataException(
                        matches.Length == 0
                            ? $"The release archive does not contain {executableName}."
                            : $"The release archive contains multiple files named {executableName}.");
                }

                await using Stream source = matches[0].Open();
                await using FileStream destination = File.Create(extractedExecutable);
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                return extractedExecutable;
            }

            await using FileStream archiveFile = File.OpenRead(archivePath);
            await using GZipStream gzipStream = new(archiveFile, CompressionMode.Decompress);
            using TarReader tarReader = new(gzipStream);
            string? matchedEntry = null;
            TarEntry? tarEntry;
            while ((tarEntry = tarReader.GetNextEntry()) is not null)
            {
                string entryName = Path.GetFileName(tarEntry.Name.Replace('/', Path.DirectorySeparatorChar));
                if (!string.Equals(entryName, executableName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (matchedEntry is not null || tarEntry.DataStream is null)
                {
                    throw new InvalidDataException(
                        $"The release archive contains multiple files named {executableName} or an invalid executable entry.");
                }

                matchedEntry = tarEntry.Name;
                await using FileStream destination = File.Create(extractedExecutable);
                await tarEntry.DataStream.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }

            return matchedEntry is null
                ? throw new InvalidDataException($"The release archive does not contain {executableName}.")
                : extractedExecutable;
        }

        async Task<GitHubRelease> GetLatestStableReleaseAsync(CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, ReleaseApiUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("MyLittleRangeBook", "1.0"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using HttpResponseMessage response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                                                                            cancellationToken)
               .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using Stream content = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument document = await JsonDocument.ParseAsync(content, cancellationToken: cancellationToken)
               .ConfigureAwait(false);
            JsonElement root = document.RootElement;
            GitHubReleaseAsset[]? assets = null;
            if (root.TryGetProperty("assets", out JsonElement releaseAssets) &&
                releaseAssets.ValueKind == JsonValueKind.Array)
            {
                assets = releaseAssets.EnumerateArray()
                    .Select(asset => new GitHubReleaseAsset(ReadStringProperty(asset, "name"),
                                                           ReadStringProperty(asset, "browser_download_url")))
                    .ToArray();
            }

            GitHubRelease release = new(
                ReadStringProperty(root, "tag_name"),
                ReadBooleanProperty(root, "draft"),
                ReadBooleanProperty(root, "prerelease"),
                assets);
            if (release.Draft || release.Prerelease ||
                string.IsNullOrWhiteSpace(release.TagName) || !StableTagPattern.IsMatch(release.TagName) ||
                release.Assets is null)
            {
                throw new InvalidDataException("GitHub did not return a valid latest stable release with assets.");
            }

            return release;
        }

        static string? ReadStringProperty(JsonElement element, string propertyName)
        {
            return element.TryGetProperty(propertyName, out JsonElement property) &&
                   property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
        }

        static bool ReadBooleanProperty(JsonElement element, string propertyName)
        {
            return element.TryGetProperty(propertyName, out JsonElement property) &&
                   property.ValueKind == JsonValueKind.True;
        }

        async Task DownloadAssetAsync(GitHubReleaseAsset asset, string destinationPath,
                                      CancellationToken cancellationToken)
        {
            if (!Uri.TryCreate(asset.BrowserDownloadUrl, UriKind.Absolute, out Uri? downloadUri) ||
                downloadUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidDataException($"GitHub Release asset '{asset.Name}' has an invalid download URL.");
            }

            using HttpResponseMessage response = await httpClient.GetAsync(downloadUri, HttpCompletionOption.ResponseHeadersRead,
                                                                           cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using FileStream destination = new(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None,
                                                      81920, FileOptions.Asynchronous);
            await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            _logger?.Information("Downloaded GitHub Release asset {AssetName}", asset.Name);
        }

        static async Task<string?> FindExpectedChecksumAsync(string checksumPath, string archiveName,
                                                              CancellationToken cancellationToken)
        {
            string? expectedHash = null;
            await foreach (string line in File.ReadLinesAsync(checksumPath, cancellationToken).ConfigureAwait(false))
            {
                string[] fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length != 2 || !string.Equals(fields[1].TrimStart('*'), archiveName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (expectedHash is not null)
                {
                    throw new InvalidDataException($"SHA256SUMS.txt contains multiple checksums for {archiveName}.");
                }

                if (fields[0].Length != 64 || !fields[0].All(Uri.IsHexDigit))
                {
                    throw new InvalidDataException($"SHA256SUMS.txt contains an invalid checksum for {archiveName}.");
                }

                expectedHash = fields[0];
            }

            return expectedHash;
        }

        sealed record GitHubRelease(string? TagName, bool Draft, bool Prerelease, GitHubReleaseAsset[]? Assets);

        sealed record GitHubReleaseAsset(string? Name, string? BrowserDownloadUrl);
    }
}