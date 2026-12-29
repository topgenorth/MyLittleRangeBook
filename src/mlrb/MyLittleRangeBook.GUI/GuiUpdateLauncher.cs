using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace MyLittleRangeBook.GUI
{
    /// <summary>Starts the detached process that replaces and restarts the GUI executable.</summary>
    public interface IGuiUpdateLauncher
    {
        /// <summary>Starts the update helper for a verified staged executable.</summary>
        /// <param name="stagedExecutablePath">The path to the executable extracted from the verified release archive.</param>
        void StartUpdateAndRestart(string stagedExecutablePath);
    }

    /// <summary>Coordinates safe replacement of the currently running GUI executable.</summary>
    public sealed class GuiUpdateLauncher : IGuiUpdateLauncher
    {
        const string ApplyUpdateArgument = "--apply-gui-release-update";
        const string UpdateFailedArgument = "--gui-update-failed";
        const int SharingViolation = 32;

        // Windows, or a virus scanner, can keep an executable locked for a while after its process has exited.
        static readonly TimeSpan FileLockTimeout = TimeSpan.FromSeconds(30);
        static readonly TimeSpan FileLockRetryDelay = TimeSpan.FromMilliseconds(250);

        /// <inheritdoc />
        public void StartUpdateAndRestart(string stagedExecutablePath)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(stagedExecutablePath);
            string currentExecutablePath = Environment.ProcessPath ??
                                           throw new InvalidOperationException("Could not determine the running GUI executable path.");
            string expectedExecutableName = OperatingSystem.IsWindows() ? "mlrb-gui.exe" : "mlrb-gui";
            if (!string.Equals(Path.GetFileName(currentExecutablePath), expectedExecutableName,
                               StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Self-updates are available only when running the published standalone GUI application.");
            }

            if (!File.Exists(stagedExecutablePath))
            {
                throw new FileNotFoundException("The verified GUI update executable is missing.", stagedExecutablePath);
            }

            string helperDirectory = Path.Combine(Path.GetTempPath(), "mlrb-gui-update-helper-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(helperDirectory);
            string helperExecutablePath = Path.Combine(helperDirectory, expectedExecutableName);
            try
            {
                File.Copy(currentExecutablePath, helperExecutablePath);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(helperExecutablePath, File.GetUnixFileMode(currentExecutablePath));
                }

                ProcessStartInfo startInfo = new(helperExecutablePath)
                {
                    UseShellExecute = false,
                    WorkingDirectory = helperDirectory
                };
                startInfo.ArgumentList.Add(ApplyUpdateArgument);
                startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                startInfo.ArgumentList.Add(currentExecutablePath);
                startInfo.ArgumentList.Add(stagedExecutablePath);
                startInfo.ArgumentList.Add(Path.GetDirectoryName(stagedExecutablePath)!);
                startInfo.ArgumentList.Add(helperDirectory);

                using Process? helperProcess = Process.Start(startInfo);
                if (helperProcess is null)
                {
                    throw new InvalidOperationException("Could not start the GUI update helper.");
                }
            }
            catch
            {
                Directory.Delete(helperDirectory, true);
                throw;
            }
        }

        /// <summary>Handles the private arguments used by update and cleanup helper processes.</summary>
        /// <param name="args">The process command-line arguments.</param>
        /// <returns><see langword="true"/> when the arguments belong to a helper process.</returns>
        public static bool TryRunUpdater(string[] args)
        {
            if (args.Length == 3 && args[0] == "--cleanup-gui-update-helper")
            {
                try
                {
                    WaitForProcessAndDeleteDirectory(args[1], args[2]);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("Could not clean up the GUI update helper: {0}", ex);
                }

                return true;
            }

            if (args.Length != 6 || args[0] != ApplyUpdateArgument)
            {
                return false;
            }

            try
            {
                ApplyUpdateAndRestart(args[1], args[2], args[3], args[4], args[5]);
            }
            catch (Exception ex)
            {
                Trace.TraceError("Failed to apply GUI release update: {0}", ex);
            }

            return true;
        }

        static void ApplyUpdateAndRestart(string processIdText, string currentExecutablePath,
                                          string stagedExecutablePath, string stagingDirectory,
                                          string helperDirectory)
        {
            if (!int.TryParse(processIdText, NumberStyles.None, CultureInfo.InvariantCulture, out int processId))
            {
                throw new InvalidDataException("The GUI update helper received an invalid process ID.");
            }

            if (!File.Exists(currentExecutablePath) || !File.Exists(stagedExecutablePath) ||
                !Directory.Exists(stagingDirectory))
            {
                throw new FileNotFoundException("The GUI update helper could not find the update files.");
            }

            try
            {
                using Process runningGui = Process.GetProcessById(processId);
                runningGui.WaitForExit();
            }
            catch (ArgumentException)
            {
                // The GUI may have exited before the helper began waiting.
            }

            try
            {
                string backupExecutablePath = currentExecutablePath + ".old";
                RetryWhileLocked(() => File.Copy(currentExecutablePath, backupExecutablePath, true), FileLockTimeout);
                ReplaceExecutable(currentExecutablePath, stagedExecutablePath, FileLockTimeout);
                try
                {
                    StartGui(currentExecutablePath);
                }
                catch
                {
                    ReplaceExecutable(currentExecutablePath, backupExecutablePath, FileLockTimeout);
                    throw;
                }
            }
            catch (Exception ex)
            {
                // The restarted GUI logs the failure and shows it to the user. This process has no log or window.
                StartGui(currentExecutablePath, UpdateFailedArgument, ex.Message);
                throw;
            }
            finally
            {
                StartHelperCleanup(currentExecutablePath, helperDirectory);
                try
                {
                    RetryWhileLocked(() => Directory.Delete(stagingDirectory, true), FileLockTimeout);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("Could not remove temporary GUI update files: {0}", ex);
                }
            }
        }

        /// <summary>
        ///     Replaces an executable, and keeps trying while it is locked. If that fails, the executable is unchanged.
        /// </summary>
        /// <param name="executablePath">The executable to replace.</param>
        /// <param name="replacementPath">The executable to replace it with. It is copied, not moved.</param>
        /// <param name="timeout">How long to keep trying.</param>
        public static void ReplaceExecutable(string executablePath, string replacementPath, TimeSpan timeout)
        {
            string newExecutablePath = executablePath + ".new";
            try
            {
                RetryWhileLocked(() => File.Copy(replacementPath, newExecutablePath, true), timeout);
                RetryWhileLocked(() => File.Move(newExecutablePath, executablePath, true), timeout);
            }
            catch
            {
                try
                {
                    File.Delete(newExecutablePath);
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("Could not remove the unused GUI executable: {0}", ex);
                }

                throw;
            }
        }

        /// <summary>Finds why the last update failed, when the GUI was restarted by an update that failed.</summary>
        /// <param name="args">The process command-line arguments.</param>
        /// <returns>The reason, or <see langword="null"/> when no update failed.</returns>
        public static string? FindUpdateFailure(string[]? args) =>
            args is [UpdateFailedArgument, var reason] ? reason : null;

        static void RetryWhileLocked(Action action, TimeSpan timeout)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception ex) when (IsLocked(ex) && stopwatch.Elapsed < timeout)
                {
                    Thread.Sleep(FileLockRetryDelay);
                }
            }
        }

        static bool IsLocked(Exception exception) =>
            exception is UnauthorizedAccessException or Win32Exception { NativeErrorCode: SharingViolation } ||
            (exception is IOException and not (FileNotFoundException or DirectoryNotFoundException));

        static void StartHelperCleanup(string executablePath, string helperDirectory)
        {
            try
            {
                ProcessStartInfo startInfo = new(executablePath)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(executablePath) ?? Environment.CurrentDirectory
                };
                startInfo.ArgumentList.Add("--cleanup-gui-update-helper");
                startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                startInfo.ArgumentList.Add(helperDirectory);

                using Process? cleanupProcess = Process.Start(startInfo);
                if (cleanupProcess is null)
                {
                    Trace.TraceWarning("Could not start the GUI update helper cleanup process.");
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("Could not start the GUI update helper cleanup process: {0}", ex);
            }
        }

        static void WaitForProcessAndDeleteDirectory(string processIdText, string directoryPath)
        {
            if (!int.TryParse(processIdText, NumberStyles.None, CultureInfo.InvariantCulture, out int processId))
            {
                throw new InvalidDataException("The GUI update cleanup process received an invalid process ID.");
            }

            try
            {
                using Process helperProcess = Process.GetProcessById(processId);
                helperProcess.WaitForExit();
            }
            catch (ArgumentException)
            {
                // The update helper may have exited before cleanup began waiting.
            }

            if (Directory.Exists(directoryPath))
            {
                RetryWhileLocked(() => Directory.Delete(directoryPath, true), FileLockTimeout);
            }
        }

        static void StartGui(string executablePath, params string[] arguments)
        {
            ProcessStartInfo startInfo = new(executablePath)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executablePath) ?? Environment.CurrentDirectory
            };
            foreach (string argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            RetryWhileLocked(() =>
            {
                using Process? guiProcess = Process.Start(startInfo);
                if (guiProcess is null)
                {
                    throw new InvalidOperationException("Could not restart the GUI after applying the update.");
                }
            }, FileLockTimeout);
        }
    }
}