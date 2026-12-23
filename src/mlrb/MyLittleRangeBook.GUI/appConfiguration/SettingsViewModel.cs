using System.Diagnostics;
using System.IO;
using System.Linq;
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

        public SettingsViewModel(IConfiguration config, ISqliteHelper sqliteHelper,
                                 IGitHubGuiReleaseUpdater releaseUpdater)
        {
            _config         = config;
            _sqliteHelper   = sqliteHelper;
            _releaseUpdater = releaseUpdater;
        }

        /// <summary>
        ///     Gets the application settings instance for binding to UI controls.
        /// </summary>
        public MlrbAppSettings MlrbAppSettings => MlrbAppSettings.Default;

        public string AppVersion => typeof(SettingsViewModel).Assembly.GetAssemblyVersionInformation();

        public string PathToDatabase
        {
            get
            {
                string                        s = _config.GetConnectionString("SqliteConnection") ?? "";
                SqliteConnectionStringBuilder b = new(s);
                return b.DataSource;
            }
        }

        public string FullPathToDatabase => Path.GetFullPath(PathToDatabase);

        [ObservableProperty]
        public partial string? MaintenanceStatus { get; set; }

        [ObservableProperty]
        public partial string? UpdateStatus { get; set; }

        [ObservableProperty]
        public partial string? LogsFolderStatus { get; set; }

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