using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ConsoleAppFramework;
using MyLittleRangeBook.Console;

namespace MyLittleRangeBook
{
    /// <summary>
    ///     Updates the application with a new version.
    /// </summary>
    [RegisterCommands("update")]
    public class UpdateApplicationFromGithubReleaseCommand : MlrbCommandBase
    {
        public UpdateApplicationFromGithubReleaseCommand(ILogger logger, ICliDisplay cliDisplay)
            : base(logger, cliDisplay) { }

        /// <summary>
        ///     Updates the MLRB executable from the latest stable GitHub Release.
        /// </summary>
        /// <param name="ct"></param>
        /// <returns></returns>
        [Command("from-release")]
        public async Task<int> UpdateAsync(CancellationToken ct = default)
        {
            CliDisplay.PrintCommandHeader("Update MyLittleRangeBook from GitHub Release");
            Logger.Information("Starting CLI update from the latest stable GitHub Release");

            OSPlatform platform;
            string destinationDir;
            string executableName;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                platform = OSPlatform.Windows;
                destinationDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".bin");
                executableName = "mlrb.exe";
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                platform = OSPlatform.Linux;
                destinationDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                              ".local", "bin");
                executableName = "mlrb";
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                platform = OSPlatform.OSX;
                destinationDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                              ".local", "bin");
                executableName = "mlrb";
            }
            else
            {
                CliDisplay.PrintFailure("Unsupported platform. This command supports Windows, Linux, and macOS only.");
                return ReturnCodes.FAILURE;
            }

            string destinationPath = Path.Combine(destinationDir, executableName);
            string tempRoot = Path.Combine(Path.GetTempPath(), "mlrb-cli-install", Guid.NewGuid().ToString("N"));
            string downloadDir = Path.Combine(tempRoot, "download");
            Logger.Information("Updating CLI for platform {Platform} to {DestinationPath}", platform, destinationPath);
            try
            {
                Directory.CreateDirectory(downloadDir);
                CliDisplay.PrintInfo($"Installing to {destinationPath}...");
                CliDisplay.PrintInfo("Finding and verifying the latest stable GitHub Release archive...");
                using HttpClient httpClient = new();
                GitHubReleaseArchiveDownloader downloader = new(httpClient, Logger);
                await downloader.InstallLatestCliExecutableAsync(
                    platform, executableName, downloadDir, destinationPath,
                    (ex, oldPath) => Logger.Warning(ex,
                        "Failed to move existing executable to {oldPath}. Attempting direct overwrite.", oldPath), ct)
                    .ConfigureAwait(false);
                Logger.Information("CLI executable installed at {DestinationPath}", destinationPath);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Logger.Warning(ex, "Failed to update the CLI from the latest GitHub Release");
                CliDisplay.PrintFailure($"Failed to install the latest GitHub Release: {ex.Message}");
                return ReturnCodes.FAILURE;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempRoot))
                    {
                        Directory.Delete(tempRoot, true);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warning(ex, "Failed to clean up temporary directory {tempRoot}", tempRoot);
                }
            }

            CliDisplay.PrintInfo("Migrating database and running maintenance tasks...");
            Logger.Information("Starting post-update database maintenance");

            // Run post-update tasks using the newly installed executable
            await RunProcessAsync(destinationPath, "db migrate", ct, true).ConfigureAwait(false);
            await RunProcessAsync(destinationPath, "firearms recalculate-round-count", ct, true)
               .ConfigureAwait(false);
            await RunProcessAsync(destinationPath, "db maintenance", ct, true).ConfigureAwait(false);

            CliDisplay.PrintSuccess($"Installed {executableName} to: {destinationPath}");
            Logger.Information("CLI update completed for {DestinationPath}", destinationPath);
            return ReturnCodes.SUCCESS;
        }

        async Task<(int ExitCode, string Output)> RunProcessAsync(string            fileName, string arguments,
                                                                  CancellationToken ct, bool echoOutput = false)
        {
            ProcessStartInfo psi = new()
                                   {
                                       FileName               = fileName,
                                       Arguments              = arguments,
                                       RedirectStandardOutput = true,
                                       RedirectStandardError  = true,
                                       UseShellExecute        = false,
                                       CreateNoWindow         = true,
                                       WorkingDirectory       = Environment.CurrentDirectory,
                                   };

            using Process process = new();
            process.StartInfo = psi;
            StringBuilder output = new();

            process.OutputDataReceived += (s, e) =>
                                          {
                                              if (e.Data == null)
                                              {
                                                  return;
                                              }

                                              output.AppendLine(e.Data);
                                              if (echoOutput)
                                              {
                                                  CliDisplay.Console.WriteLine(e.Data);
                                              }
                                          };
            process.ErrorDataReceived += (s, e) =>
                                         {
                                             if (e.Data == null)
                                             {
                                                 return;
                                             }

                                             if (echoOutput)
                                             {
                                                 CliDisplay.Console.MarkupLine($"[red]{Markup.Escape(e.Data)}[/]");
                                             }
                                         };

            try
            {
                Logger.Information("Running post-update command {Arguments}", arguments);
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                await process.WaitForExitAsync(ct).ConfigureAwait(false);

                if (process.ExitCode == 0)
                {
                    Logger.Information("Post-update command {Arguments} completed successfully", arguments);
                }
                else
                {
                    Logger.Warning("Post-update command {Arguments} exited with code {ExitCode}", arguments,
                                   process.ExitCode);
                }

                return (process.ExitCode, output.ToString());
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to run process {fileName}", fileName);
                return (-1, string.Empty);
            }
        }
    }
}