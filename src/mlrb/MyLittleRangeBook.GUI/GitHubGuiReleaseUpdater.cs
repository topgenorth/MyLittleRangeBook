using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MyLittleRangeBook.GUI
{
    /// <summary>Checks and stages GUI updates published in GitHub Releases.</summary>
    public interface IGitHubGuiReleaseUpdater
    {
        /// <summary>Checks for a newer stable release. Nothing is downloaded or installed.</summary>
        /// <param name="currentVersion">The running GUI's informational version.</param>
        /// <param name="cancellationToken">A token that cancels the release check.</param>
        /// <returns>The latest version, and the update to it when it is newer.</returns>
        Task<GuiReleaseCheckResult> CheckForUpdateAsync(string currentVersion,
                                                        CancellationToken cancellationToken = default);

        /// <summary>
        ///     Downloads and verifies an update, and starts its installation. The GUI must then exit, so that it can be
        ///     replaced.
        /// </summary>
        /// <param name="update">The update that <see cref="CheckForUpdateAsync"/> found.</param>
        /// <param name="cancellationToken">A token that cancels the download.</param>
        Task InstallUpdateAsync(GuiReleaseUpdate update, CancellationToken cancellationToken = default);
    }

    /// <summary>Describes the result of a GUI release update check.</summary>
    /// <param name="LatestVersion">The version of the latest stable release.</param>
    /// <param name="Update">The update to that release, or null when the running GUI isn't older.</param>
    public sealed record GuiReleaseCheckResult(Version LatestVersion, GuiReleaseUpdate? Update);

    /// <summary>A GUI release that can be installed.</summary>
    /// <param name="Version">The version of the release.</param>
    /// <param name="Archive">The archive that contains the GUI for this platform.</param>
    /// <param name="Checksums">The file that contains the checksum of the archive.</param>
    public sealed record GuiReleaseUpdate(Version Version, GitHubReleaseAsset Archive, GitHubReleaseAsset Checksums);

    /// <summary>A file attached to a GitHub Release.</summary>
    /// <param name="Name">The file name.</param>
    /// <param name="BrowserDownloadUrl">Where the file can be downloaded.</param>
    public sealed record GitHubReleaseAsset(string? Name, string? BrowserDownloadUrl);

    /// <summary>Downloads and verifies GUI release archives from GitHub.</summary>
    /// <param name="httpClient">The HTTP client used for release metadata and asset downloads.</param>
    /// <param name="updateLauncher">The helper that replaces and restarts the running GUI.</param>
    /// <param name="logger">The logger used to record GUI update stages.</param>
    public sealed class GitHubGuiReleaseUpdater(HttpClient httpClient, IGuiUpdateLauncher updateLauncher, ILogger logger)
        : IGitHubGuiReleaseUpdater
    {
        const string ReleaseApiUrl = "https://api.github.com/repos/topgenorth/MyLittleRangeBook/releases/latest";
        const string ExecutableName = "mlrb-gui";
        static readonly Regex StableTagPattern = new(
            @"^v(?<major>0|[1-9][0-9]*)\.(?<minor>0|[1-9][0-9]*)\.(?<patch>0|[1-9][0-9]*)$",
            RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <inheritdoc />
        public async Task<GuiReleaseCheckResult> CheckForUpdateAsync(string currentVersion,
                                                                     CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

            logger.Information("Checking for the latest stable GUI release");
            GitHubRelease release = await GetLatestStableReleaseAsync(cancellationToken).ConfigureAwait(false);
            Version latestVersion = ParseVersion(release.TagName!);
            logger.Information("Found latest stable GUI release {ReleaseVersion}", latestVersion);
            if (!IsNewerVersion(release.TagName!, currentVersion))
            {
                logger.Information("GUI is already at the latest stable release {ReleaseVersion}", latestVersion);
                return new GuiReleaseCheckResult(latestVersion, null);
            }

            OSPlatform platform = GetCurrentPlatform();
            GitHubReleaseAsset[] releaseAssets = release.Assets!;
            string archiveName = FindGuiArchiveAssetName(release.TagName!, platform,
                                                         releaseAssets.Select(asset => asset.Name ?? string.Empty));
            logger.Information("Selected GUI release archive {ArchiveName} for {Platform}", archiveName, platform);
            GitHubReleaseAsset archiveAsset = FindSingleAsset(releaseAssets, archiveName);
            GitHubReleaseAsset checksumAsset = FindSingleAsset(releaseAssets, "SHA256SUMS.txt");
            return new GuiReleaseCheckResult(latestVersion,
                                             new GuiReleaseUpdate(latestVersion, archiveAsset, checksumAsset));
        }

        /// <inheritdoc />
        public async Task InstallUpdateAsync(GuiReleaseUpdate update, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(update);
            string archiveName = update.Archive.Name ??
                                 throw new InvalidDataException("The GUI release archive has no name.");

            string downloadDirectory = Path.Combine(Path.GetTempPath(), "mlrb-gui-update-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(downloadDirectory);
            bool updateStarted = false;
            try
            {
                string archivePath = Path.Combine(downloadDirectory, archiveName);
                string checksumPath = Path.Combine(downloadDirectory, "SHA256SUMS.txt");
                await DownloadAssetAsync(update.Checksums, checksumPath, cancellationToken).ConfigureAwait(false);
                await DownloadAssetAsync(update.Archive, archivePath, cancellationToken).ConfigureAwait(false);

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
                logger.Information("Verified SHA-256 checksum for GUI release archive {ArchiveName}", archiveName);

                string executableName = OperatingSystem.IsWindows() ? ExecutableName + ".exe" : ExecutableName;
                string executablePath = await ExtractExecutableAsync(archivePath, downloadDirectory, executableName,
                                                                       cancellationToken).ConfigureAwait(false);
                logger.Information("Extracted GUI executable from verified release archive {ArchiveName}", archiveName);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(executablePath,
                                         UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                         UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                                         UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                }

                updateLauncher.StartUpdateAndRestart(executablePath);
                updateStarted = true;
                logger.Information("Started GUI update to version {ReleaseVersion}", update.Version);
            }
            finally
            {
                if (!updateStarted && Directory.Exists(downloadDirectory))
                {
                    Directory.Delete(downloadDirectory, true);
                }
            }
        }

        /// <summary>Determines whether a stable release tag is newer than an informational version.</summary>
        /// <param name="releaseTag">The release's stable version tag.</param>
        /// <param name="currentVersion">The running GUI's informational version.</param>
        /// <returns><see langword="true"/> when the release's major, minor, or patch version is greater.</returns>
        public static bool IsNewerVersion(string releaseTag, string currentVersion)
        {
            return ParseVersion(releaseTag).CompareTo(ParseVersion(currentVersion)) > 0;
        }

        /// <summary>Finds the release archive matching the GUI version and platform.</summary>
        /// <param name="releaseTag">The release's stable version tag.</param>
        /// <param name="platform">The target operating system.</param>
        /// <param name="assetNames">The names of assets attached to the release.</param>
        /// <returns>The matching GUI archive asset name.</returns>
        public static string FindGuiArchiveAssetName(string releaseTag, OSPlatform platform,
                                                      IEnumerable<string> assetNames)
        {
            Match tagMatch = StableTagPattern.Match(releaseTag);
            if (!tagMatch.Success)
            {
                throw new InvalidDataException($"Release tag '{releaseTag}' is not a stable version tag.");
            }

            (string runtimeIdentifier, string archiveExtension) = GetPlatformArchiveDetails(platform);
            string version = tagMatch.Groups["major"].Value + "." +
                             tagMatch.Groups["minor"].Value + "." +
                             tagMatch.Groups["patch"].Value;
            string pattern = "^MyLittleRangeBook-GUI-" + Regex.Escape(version) +
                             "(?:\\+[A-Za-z0-9.-]+)?-" + Regex.Escape(runtimeIdentifier) +
                             Regex.Escape(archiveExtension) + "$";
            string[] matches = assetNames.Where(name => Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase |
                                                                                      RegexOptions.CultureInvariant))
                                         .ToArray();
            return matches.Length switch
                   {
                       1 => matches[0],
                       0 => throw new InvalidDataException(
                           $"The latest stable GitHub Release does not contain a GUI archive for {runtimeIdentifier}."),
                       _ => throw new InvalidDataException(
                           $"The latest stable GitHub Release contains multiple GUI archives for {runtimeIdentifier}.")
                   };
        }

        static Version ParseVersion(string version)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(version);
            string coreVersion = version.Trim();
            if (coreVersion.StartsWith('v'))
            {
                coreVersion = coreVersion[1..];
            }

            int metadataIndex = coreVersion.IndexOf('+');
            if (metadataIndex >= 0)
            {
                coreVersion = coreVersion[..metadataIndex];
            }

            int prereleaseIndex = coreVersion.IndexOf('-');
            if (prereleaseIndex >= 0)
            {
                coreVersion = coreVersion[..prereleaseIndex];
            }

            if (!Version.TryParse(coreVersion, out Version? parsedVersion) || parsedVersion.Build < 0)
            {
                throw new InvalidDataException($"Version '{version}' is not a valid semantic version.");
            }

            return new Version(parsedVersion.Major, parsedVersion.Minor, parsedVersion.Build);
        }

        static OSPlatform GetCurrentPlatform()
        {
            if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            {
                throw new InvalidDataException("GUI updates are currently supported on x64 platforms only.");
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return OSPlatform.Windows;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                return OSPlatform.Linux;
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return OSPlatform.OSX;
            }

            throw new InvalidDataException("GUI updates are supported on Windows, Linux, and macOS only.");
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

            throw new InvalidDataException("GUI updates are supported on Windows, Linux, and macOS only.");
        }

        static GitHubReleaseAsset FindSingleAsset(GitHubReleaseAsset[] assets, string assetName)
        {
            GitHubReleaseAsset[] matches = assets.Where(asset => asset.Name == assetName).ToArray();
            return matches.Length switch
                   {
                       1 => matches[0],
                       0 => throw new InvalidDataException($"The latest stable GitHub Release is missing {assetName}."),
                       _ => throw new InvalidDataException($"The latest stable GitHub Release contains multiple assets named {assetName}.")
                   };
        }

        async Task<GitHubRelease> GetLatestStableReleaseAsync(CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, ReleaseApiUrl);
            request.Headers.UserAgent.Add(new ProductInfoHeaderValue("MyLittleRangeBook", "1.0"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));

            using HttpResponseMessage response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                                                                            cancellationToken)
               .ConfigureAwait(false);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                throw new InvalidDataException("No stable GitHub Release is currently available.");
            }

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

            GitHubRelease release = new(ReadStringProperty(root, "tag_name"),
                                         ReadBooleanProperty(root, "draft"),
                                         ReadBooleanProperty(root, "prerelease"),
                                         assets);
            if (release.Draft || release.Prerelease || string.IsNullOrWhiteSpace(release.TagName) ||
                !StableTagPattern.IsMatch(release.TagName) || release.Assets is null)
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
            logger.Information("Downloaded GUI release asset {AssetName}", asset.Name);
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

        static async Task<string> ExtractExecutableAsync(string archivePath, string downloadDirectory,
                                                         string executableName, CancellationToken cancellationToken)
        {
            string extractedExecutable = Path.Combine(downloadDirectory, executableName);
            if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using ZipArchive archive = ZipFile.OpenRead(archivePath);
                ZipArchiveEntry[] matches = archive.Entries
                                                   .Where(entry => string.Equals(entry.Name, executableName,
                                                       StringComparison.OrdinalIgnoreCase))
                                                   .ToArray();
                if (matches.Length != 1)
                {
                    throw new InvalidDataException(matches.Length == 0
                        ? $"The GUI release archive does not contain {executableName}."
                        : $"The GUI release archive contains multiple files named {executableName}.");
                }

                await using Stream source = matches[0].Open();
                await using FileStream destination = File.Create(extractedExecutable);
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                return extractedExecutable;
            }

            await using FileStream archiveFile = File.OpenRead(archivePath);
            await using GZipStream gzipStream = new(archiveFile, CompressionMode.Decompress);
            using TarReader tarReader = new(gzipStream);
            bool foundExecutable = false;
            TarEntry? tarEntry;
            while ((tarEntry = tarReader.GetNextEntry()) is not null)
            {
                string entryName = Path.GetFileName(tarEntry.Name.Replace('/', Path.DirectorySeparatorChar));
                if (!string.Equals(entryName, executableName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (foundExecutable || tarEntry.DataStream is null)
                {
                    throw new InvalidDataException($"The GUI release archive contains multiple or invalid {executableName} entries.");
                }

                foundExecutable = true;
                await using FileStream destination = File.Create(extractedExecutable);
                await tarEntry.DataStream.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }

            return foundExecutable
                ? extractedExecutable
                : throw new InvalidDataException($"The GUI release archive does not contain {executableName}.");
        }

        sealed record GitHubRelease(string? TagName, bool Draft, bool Prerelease, GitHubReleaseAsset[]? Assets);
    }
}