using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentResults;
using JetBrains.Annotations;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook;
using MyLittleRangeBook.GUI.Properties;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using MyLittleRangeBook.Sqlite;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     ViewModel responsible for managing application settings and data operations.
    ///     Handles theme switching, data import/export, and database management.
    /// </summary>
    public partial class SettingsViewModel : ViewModelBase, IDialogParticipant
    {
        readonly IConfiguration _config;
        readonly ISqliteHelper _sqliteHelper;
        readonly IGitHubGuiReleaseUpdater _releaseUpdater;
        readonly IAppSettingsConfigurationWriter _settingsWriter;
        readonly IGoogleSheetsRangeSessionSyncService _googleSheetsSyncService;
        string _pathToDatabase;
        string? _logsDirectory;

        public SettingsViewModel(IConfiguration config, ISqliteHelper sqliteHelper,
                                 IGitHubGuiReleaseUpdater releaseUpdater,
                                 IAppSettingsConfigurationWriter settingsWriter,
                                 IGoogleSheetsRangeSessionSyncService googleSheetsSyncService)
        {
            _config         = config;
            _sqliteHelper   = sqliteHelper;
            _releaseUpdater = releaseUpdater;
            _settingsWriter = settingsWriter;
            _googleSheetsSyncService = googleSheetsSyncService;

            string connectionString = _config.GetConnectionString("SqliteConnection") ?? string.Empty;
            _pathToDatabase = new SqliteConnectionStringBuilder(connectionString).DataSource;
            _logsDirectory = Path.GetDirectoryName(_config["Serilog:WriteTo:2:Args:path"] ?? string.Empty)
                             ?? "UNKNOWN";
        }

        /// <summary>
        ///     Gets the application settings instance for binding to UI controls.
        /// </summary>
        public MlrbAppSettings MlrbAppSettings => MlrbAppSettings.Default;

        public string AppVersion => typeof(SettingsViewModel).Assembly.GetAssemblyVersionInformation();

        public string PathToDatabase
        {
            get => _pathToDatabase;
            set
            {
                if (!SetProperty(ref _pathToDatabase, value))
                {
                    return;
                }

                OnPropertyChanged(nameof(FullPathToDatabase));
                OnPropertyChanged(nameof(PathToAssets));
                OnPropertyChanged(nameof(DatabaseSize));
                _ = SaveDatabasePathAsync(value);
            }
        }

        public string? LogsDirectory
        {
            get => _logsDirectory;
            set
            {
                if (!SetProperty(ref _logsDirectory, value))
                {
                    return;
                }

                MlrbAppSettings.Default.LogsDirectory = value;
                _ = SaveLogsDirectoryAsync(value);
            }
        }

        public string FullPathToDatabase => Path.GetFullPath(PathToDatabase);

        public string DatabaseSize
        {
            get
            {
                if (string.IsNullOrWhiteSpace(PathToDatabase))
                {
                    return "Not found";
                }

                try
                {
                    FileInfo databaseFile = new(PathToDatabase);
                    return databaseFile.Exists ? FormatFileSize(databaseFile.Length) : "Not found";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                           NotSupportedException or SecurityException)
                {
                    return "Unavailable";
                }
            }
        }

        [ObservableProperty]
        public partial string? MaintenanceStatus { get; set; }

        [ObservableProperty]
        public partial string? UpdateStatus { get; set; }

        [ObservableProperty]
        public partial string? LogsFolderStatus { get; set; }

        [ObservableProperty]
        public partial string? SettingsStatus { get; set; }

        [ObservableProperty]
        public partial string? GoogleSheetsSyncStatus { get; set; }

        [RelayCommand]
        async Task SyncRangeSessionsWithGoogleSheetsAsync(CancellationToken cancellationToken)
        {
            GoogleSheetsSyncStatus = "Syncing range sessions with Google Sheets...";
            string spreadsheetId = _config[
                $"{GoogleSheetsSyncConfiguration.SectionName}:{GoogleSheetsSyncConfiguration.SpreadsheetIdKey}"] ??
                                   string.Empty;
            try
            {
                Result<GoogleSheetsSyncSummary> result = await _googleSheetsSyncService
                    .SyncAsync(spreadsheetId, cancellationToken);
                if (result.IsFailed)
                {
                    GoogleSheetsSyncStatus =
                        $"Google Sheets sync failed: {string.Join(Environment.NewLine, result.Errors.Select(error => error.Message))}";
                    return;
                }

                GoogleSheetsSyncSummary summary = result.Value;
                GoogleSheetsSyncStatus =
                    $"Google Sheets sync {(summary.IsComplete ? "completed" : "completed with warnings")}. " +
                    $"Exported {summary.ExportedRangeSessions} range sessions and " +
                    $"{summary.ExportedRoundCountAdjustments} round-count adjustments; imported " +
                    $"{summary.ImportedRangeSessions} range sessions and " +
                    $"{summary.ImportedRoundCountAdjustments} adjustments; reconciled {summary.ReconciledRows} rows.";
                if (!summary.IsComplete)
                {
                    GoogleSheetsSyncStatus += $"{Environment.NewLine}{string.Join(Environment.NewLine, summary.Warnings)}";
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                GoogleSheetsSyncStatus = "Google Sheets sync cancelled.";
            }
            catch (Exception ex)
            {
                GoogleSheetsSyncStatus = $"Google Sheets sync failed: {ex.Message}";
            }
        }

        [RelayCommand]
        void OpenLogsFolder(string? logsDirectory)
        {
            if (string.IsNullOrWhiteSpace(logsDirectory))
            {
                LogsFolderStatus = "The logs directory is not configured.";
                return;
            }

            try
            {
                string fullPath = Path.GetFullPath(logsDirectory);
                if (!Directory.Exists(fullPath))
                {
                    LogsFolderStatus = "The logs directory does not exist.";
                    return;
                }

                ProcessStartInfo startInfo = new(fullPath)
                {
                    UseShellExecute = true
                };
                using Process? folderProcess = Process.Start(startInfo);
                LogsFolderStatus = null;
            }
            catch (Exception ex)
            {
                LogsFolderStatus = $"Could not open logs folder: {ex.Message}";
            }
        }

        async Task SaveDatabasePathAsync(string databasePath)
        {
            await SaveSettingsAsync(() => _settingsWriter.SaveDatabasePathAsync(databasePath));
        }

        async Task SaveLogsDirectoryAsync(string? logsDirectory)
        {
            if (string.IsNullOrWhiteSpace(logsDirectory))
            {
                SettingsStatus = "The logs directory cannot be empty.";
                return;
            }

            await SaveSettingsAsync(() => _settingsWriter.SaveLogsDirectoryAsync(logsDirectory));
        }

        async Task SaveSettingsAsync(Func<Task> saveSettings)
        {
            try
            {
                await saveSettings();
                SettingsStatus = "Settings saved. Restart the application to use the new paths.";
            }
            catch (Exception ex)
            {
                SettingsStatus = $"Could not save settings: {ex.Message}";
            }
        }

        [RelayCommand]
        async Task CheckForUpdatesAsync(CancellationToken cancellationToken)
        {
            UpdateStatus = "Checking for updates...";
            try
            {
                GuiReleaseUpdateResult result = await _releaseUpdater
                   .CheckAndInstallUpdateAsync(AppVersion, cancellationToken);
                UpdateStatus = result.Message;
                if (result.UpdateStarted && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                {
                    desktop.Shutdown();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                UpdateStatus = "Update check cancelled.";
            }
            catch (Exception ex)
            {
                UpdateStatus = $"Could not check for updates: {ex.Message}";
            }
        }

        [RelayCommand]
        async Task MaintainDatabaseAsync(CancellationToken cancellationToken)
        {
            MaintenanceStatus = "Maintaining database...";
            Result result = await _sqliteHelper.MaintainDatabaseAsync(cancellationToken);
            MaintenanceStatus = result.IsSuccess
                ? "Database vacuumed, indexes rebuilt, and statistics updated."
                : string.Join("; ", result.Errors.Select(error => error.Message));
            OnPropertyChanged(nameof(DatabaseSize));
        }

        static string FormatFileSize(long sizeInBytes)
        {
            string[] units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];
            double size = sizeInBytes;
            int unitIndex = 0;

            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            if (unitIndex > 0 && Math.Round(size, 1, MidpointRounding.AwayFromZero) >= 1024 &&
                unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return unitIndex == 0
                ? $"{sizeInBytes}{units[unitIndex]}"
                : $"{size.ToString("0.#", CultureInfo.InvariantCulture)}{units[unitIndex]}";
        }

        public string PathToAssets
        {
            get
            {
                string dbDir    = Path.GetDirectoryName(PathToDatabase) ?? string.Empty;
                string assetDir = Path.Combine(dbDir, OperatingSystem.IsWindows() ? "Assets" : "assets");
                return assetDir;
            }
        }

        /// <summary>
        ///     Array of available theme variants that users can select from.
        ///     Includes Default, Dark, and Light theme options.
        /// </summary>
        [UsedImplicitly]
        public string[] AvailableThemeVariants { get; } =
            [
                ThemeVariant.Default.ToString(),
                ThemeVariant.Dark.ToString(),
                ThemeVariant.Light.ToString(),
            ];
    }
}