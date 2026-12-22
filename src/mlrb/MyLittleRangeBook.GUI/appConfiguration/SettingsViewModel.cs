using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

        public SettingsViewModel(IConfiguration config, ISqliteHelper sqliteHelper)
        {
            _config       = config;
            _sqliteHelper = sqliteHelper;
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