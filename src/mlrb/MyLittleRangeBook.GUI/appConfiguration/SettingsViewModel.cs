using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Fisher;
using FluentResults;
using JetBrains.Annotations;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook;
using MyLittleRangeBook.GUI.Helper;
using MyLittleRangeBook.GUI.Properties;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using MyLittleRangeBook.Sqlite;
using SharedControls.Controls;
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
        readonly IGoogleSheetsAuthorization _googleAuthorization;
        readonly IGoogleSheetsWorkbookSettings _workbookSettings;
        readonly IDialogService _dialogService;
        readonly IDocumentSession _session;
        readonly ILogger _logger;
        string _pathToDatabase;
        string? _logsDirectory;

        public SettingsViewModel(IConfiguration config, ISqliteHelper sqliteHelper,
                                 IGitHubGuiReleaseUpdater releaseUpdater,
                                 IAppSettingsConfigurationWriter settingsWriter,
                                 IGoogleSheetsRangeSessionSyncService googleSheetsSyncService,
                                 IGoogleSheetsAuthorization googleAuthorization,
                                 IGoogleSheetsWorkbookSettings workbookSettings,
                                 Func<IDialogParticipant, IDialogService> dialogServiceFactory,
                                 IDocumentSession session,
                                 ILogger logger)
        {
            _config         = config;
            _sqliteHelper   = sqliteHelper;
            _releaseUpdater = releaseUpdater;
            _settingsWriter = settingsWriter;
            _googleSheetsSyncService = googleSheetsSyncService;
            _googleAuthorization = googleAuthorization;
            _workbookSettings = workbookSettings;
            _dialogService = dialogServiceFactory(this);
            _session = session;
            _logger = logger;
            WorkbookUrlOrId = workbookSettings.SpreadsheetId;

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

        [ObservableProperty]
        public partial string WorkbookUrlOrId { get; set; }

        /// <summary>Whether an OAuth client is imported and the user is signed in.</summary>
        [ObservableProperty]
        public partial string? GoogleSheetsAccountStatus { get; set; }

        [ObservableProperty]
        public partial string? GoogleSheetsStorageWarning { get; set; }

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SyncRangeSessionsWithGoogleSheetsCommand))]
        [NotifyCanExecuteChangedFor(nameof(RemoveOAuthClientCommand))]
        public partial bool HasOAuthClient { get; set; }

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SignOutOfGoogleCommand))]
        public partial bool IsSignedInToGoogle { get; set; }

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(SyncRangeSessionsWithGoogleSheetsCommand))]
        [NotifyCanExecuteChangedFor(nameof(SaveWorkbookCommand))]
        [NotifyCanExecuteChangedFor(nameof(ImportOAuthClientCommand))]
        [NotifyCanExecuteChangedFor(nameof(SignOutOfGoogleCommand))]
        [NotifyCanExecuteChangedFor(nameof(RemoveOAuthClientCommand))]
        [NotifyCanExecuteChangedFor(nameof(ExportRangeSessionsToCsvCommand))]
        public partial bool IsGoogleSheetsBusy { get; set; }

        bool CanChangeGoogleSheets => !IsGoogleSheetsBusy;
        bool CanSignOut            => !IsGoogleSheetsBusy && IsSignedInToGoogle;
        bool CanRemoveOAuthClient  => !IsGoogleSheetsBusy && HasOAuthClient;
        bool CanSync => !IsGoogleSheetsBusy && HasOAuthClient && _workbookSettings.SpreadsheetId.Length > 0;

        [RelayCommand]
        async Task RefreshGoogleSheetsStatusAsync(CancellationToken cancellationToken)
        {
            Result<GoogleSheetsAuthorizationStatus> result =
                await _googleAuthorization.GetStatusAsync(cancellationToken);
            if (result.IsFailed)
            {
                HasOAuthClient             = false;
                IsSignedInToGoogle         = false;
                GoogleSheetsStorageWarning = null;
                GoogleSheetsAccountStatus  = JoinErrors(result);
                return;
            }

            GoogleSheetsAuthorizationStatus status = result.Value;
            HasOAuthClient     = status.HasOAuthClient;
            IsSignedInToGoogle = status.IsSignedIn;
            GoogleSheetsAccountStatus = status switch
            {
                { HasOAuthClient: false } => "No OAuth client imported.",
                { IsSignedIn: false } =>
                    "OAuth client imported, not signed in. The next sync opens Google sign-in in your browser.",
                _ => "OAuth client imported, signed in to Google."
            };
            GoogleSheetsStorageWarning = status.UsesFallbackStore
                ? "Warning: the operating system's credential store is unavailable. Google secrets are kept in an " +
                  "encrypted file instead, which is less secure."
                : null;
        }

        [RelayCommand]
        Task ShowGoogleSheetsHelpAsync() =>
            _dialogService.ShowOverlayDialogAsync<DialogResult>(
                "Set up Google Sheets sync", new GoogleSheetsHelpViewModel(),
                // Not a default button: Enter on a link in the help would also close the dialog.
                new DialogCommand { Caption = "Close", IsCancel = true, DialogResult = DialogResult.Cancel });

        [RelayCommand(CanExecute = nameof(CanChangeGoogleSheets))]
        async Task SaveWorkbookAsync(CancellationToken cancellationToken)
        {
            Result<string> result = await _workbookSettings.SaveAsync(WorkbookUrlOrId, false, cancellationToken);
            if (result.HasError<WorkbookReplacementError>())
            {
                DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Replace workbook?", JoinErrors(result) + " Replace it?", DialogCommands.YesNo);
                if (answer != DialogResult.Yes)
                {
                    WorkbookUrlOrId        = _workbookSettings.SpreadsheetId;
                    GoogleSheetsSyncStatus = "The workbook was not changed.";
                    return;
                }

                result = await _workbookSettings.SaveAsync(WorkbookUrlOrId, true, cancellationToken);
            }

            if (result.IsFailed)
            {
                GoogleSheetsSyncStatus = JoinErrors(result);
                return;
            }

            WorkbookUrlOrId        = result.Value;
            GoogleSheetsSyncStatus = "Workbook saved.";
            SyncRangeSessionsWithGoogleSheetsCommand.NotifyCanExecuteChanged();
        }

        [RelayCommand(CanExecute = nameof(CanChangeGoogleSheets))]
        async Task ImportOAuthClientAsync(CancellationToken cancellationToken)
        {
            try
            {
                IStorageFile? file = (await this.OpenFileDialogAsync("Select the OAuth client JSON file",
                                                                     [FileHelper.JsonFileType]))?.FirstOrDefault();
                if (file is null)
                {
                    return;
                }

                await using Stream json = await file.OpenReadAsync();
                await ImportOAuthClientFromAsync(json, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GoogleSheetsSyncStatus = "The OAuth client file could not be read.";
            }
        }

        public async Task ImportOAuthClientFromAsync(Stream json, CancellationToken cancellationToken = default)
        {
            await ChangeGoogleAccountAsync(async () =>
            {
                Result result = await _googleAuthorization.ImportOAuthClientAsync(json, cancellationToken);
                return result.IsSuccess
                    ? "OAuth client imported and stored securely. You can now delete the downloaded JSON file."
                    : JoinErrors(result);
            });
        }

        [RelayCommand(CanExecute = nameof(CanSignOut))]
        Task SignOutOfGoogleAsync(CancellationToken cancellationToken) =>
            ChangeGoogleAccountAsync(async () =>
                                         DescribeSignOut(await _googleAuthorization.SignOutAsync(cancellationToken),
                                                         "Signed out of Google."));

        [RelayCommand(CanExecute = nameof(CanRemoveOAuthClient))]
        async Task RemoveOAuthClientAsync(CancellationToken cancellationToken)
        {
            DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                "Remove OAuth client?",
                "This signs you out of Google and deletes the stored OAuth client. " +
                "You will need its JSON file to sync again. Remove it?",
                DialogCommands.YesNo);
            if (answer != DialogResult.Yes)
            {
                return;
            }

            await ChangeGoogleAccountAsync(async () =>
                                               DescribeSignOut(
                                                   await _googleAuthorization.RemoveOAuthClientAsync(cancellationToken),
                                                   "OAuth client removed."));
        }

        async Task ChangeGoogleAccountAsync(Func<Task<string>> change)
        {
            IsGoogleSheetsBusy = true;
            try
            {
                GoogleSheetsSyncStatus = await change();
            }
            finally
            {
                IsGoogleSheetsBusy = false;
                await RefreshGoogleSheetsStatusAsync(CancellationToken.None);
            }
        }

        static string DescribeSignOut(Result<GoogleSignOutOutcome> result, string success)
        {
            if (result.IsFailed)
            {
                return JoinErrors(result);
            }

            return result.Value == GoogleSignOutOutcome.RemovedLocallyOnly
                ? success + " Google could not be reached to revoke access; " +
                  "you can remove it at https://myaccount.google.com/permissions."
                : success;
        }

        static string JoinErrors(IResultBase result) =>
            string.Join(Environment.NewLine, result.Errors.Select(error => error.Message));

        [RelayCommand(CanExecute = nameof(CanSync), IncludeCancelCommand = true)]
        async Task SyncRangeSessionsWithGoogleSheetsAsync(CancellationToken cancellationToken)
        {
            GoogleSheetsSyncStatus = "Syncing range sessions with Google Sheets...";
            IsGoogleSheetsBusy     = true;
            try
            {
                Result<GoogleSheetsSyncSummary> result = await _googleSheetsSyncService
                    .SyncAsync(_workbookSettings.SpreadsheetId, cancellationToken);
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
            finally
            {
                IsGoogleSheetsBusy = false;
                await RefreshGoogleSheetsStatusAsync(CancellationToken.None);
            }
        }

        [ObservableProperty]
        public partial string? CsvExportStatus { get; set; }

        // A sync changes the range sessions, so an export has to wait for it.
        [RelayCommand(CanExecute = nameof(CanChangeGoogleSheets))]
        async Task ExportRangeSessionsToCsvAsync(CancellationToken cancellationToken)
        {
            CsvExportStatus = null;
            try
            {
                IStorageFile? file = (await this.SafeFileDialogAsync("Export range sessions to CSV",
                                                                     [FileHelper.CsvFileType],
                                                                     "csv",
                                                                     "range-sessions.csv"))?.File;
                if (file is not null)
                {
                    await ExportRangeSessionsToAsync(file, cancellationToken);
                }
            }
            catch (InvalidOperationException ex)
            {
                _logger.Error(ex, "Could not open the save dialog for the range session CSV export.");
                CsvExportStatus = $"Export failed: {ex.Message}";
            }
        }

        public async Task ExportRangeSessionsToAsync(IStorageFile file, CancellationToken cancellationToken = default)
        {
            CsvExportStatus = "Exporting range sessions...";
            try
            {
                // Opening the file truncates it, so wait until there is something to write.
                using MemoryStream csv = new();
                int exportedCount = await SimpleRangeSessionCsvExporter.ExportAsync(_session, csv, cancellationToken);
                csv.Position = 0;
                await using (Stream output = await file.OpenWriteAsync())
                {
                    await csv.CopyToAsync(output, cancellationToken);
                }

                CsvExportStatus = $"Exported {exportedCount} range sessions to '{file.Name}'.";
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                CsvExportStatus = "Export cancelled.";
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "An error occurred while exporting range sessions to CSV.");
                CsvExportStatus = $"Export failed: {ex.Message}";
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
                GuiReleaseCheckResult check = await _releaseUpdater.CheckForUpdateAsync(AppVersion, cancellationToken);
                if (check.Update is not { } update)
                {
                    UpdateStatus = $"You have the latest version ({check.LatestVersion}).";
                    return;
                }

                UpdateStatus = $"Version {update.Version} is available.";
                DialogResult answer = await _dialogService.ShowOverlayDialogAsync<DialogResult>(
                    "Install update?",
                    $"Version {update.Version} is available. My Little Range Book will close and restart to install it. " +
                    "Install it now?",
                    DialogCommands.YesNo);
                if (answer != DialogResult.Yes)
                {
                    UpdateStatus = $"Version {update.Version} is available, but was not installed.";
                    return;
                }

                UpdateStatus = $"Downloading version {update.Version}...";
                await _releaseUpdater.InstallUpdateAsync(update, cancellationToken);
                UpdateStatus = $"Updating to version {update.Version} and restarting...";
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                {
                    desktop.Shutdown();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                UpdateStatus = "Update cancelled.";
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not check for or install a GUI update.");
                UpdateStatus = $"Could not update: {ex.Message}";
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