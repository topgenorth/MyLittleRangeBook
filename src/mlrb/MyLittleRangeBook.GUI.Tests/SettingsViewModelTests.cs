using FluentResults;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook;
using MyLittleRangeBook.Sqlite;
using NSubstitute;
using Shouldly;

namespace MyLittleRangeBook.GUI.Tests
{
    public class SettingsViewModelTests
    {
        [Fact]
        public void FullPathToDatabase_ResolvesRelativeDataSource()
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SqliteConnection"] = "Data Source=relative.db"
                })
                .Build();
            SettingsViewModel viewModel = CreateViewModel(configuration);

            viewModel.FullPathToDatabase.ShouldBe(Path.GetFullPath("relative.db"));
        }

        [Theory]
        [InlineData(573440L, "560KB")]
        [InlineData(11272192L, "10.8MB")]
        public void DatabaseSize_WhenDatabaseFileExists_FormatsSize(long sizeInBytes, string expectedSize)
        {
            string databaseDirectory = Path.Combine(Path.GetTempPath(), $"mlrb-database-{Guid.NewGuid():N}");
            Directory.CreateDirectory(databaseDirectory);
            string databasePath = Path.Combine(databaseDirectory, "mlrb.db");
            using (FileStream databaseFile = File.Create(databasePath))
            {
                databaseFile.SetLength(sizeInBytes);
            }

            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SqliteConnection"] = $"Data Source={databasePath}"
                })
                .Build();

            try
            {
                SettingsViewModel viewModel = CreateViewModel(configuration);

                viewModel.DatabaseSize.ShouldBe(expectedSize);
            }
            finally
            {
                Directory.Delete(databaseDirectory, recursive: true);
            }
        }

        [Fact]
        public void DatabaseSize_WhenDatabaseFileDoesNotExist_ReportsNotFound()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-database-{Guid.NewGuid():N}.db");
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SqliteConnection"] = $"Data Source={databasePath}"
                })
                .Build();
            SettingsViewModel viewModel = CreateViewModel(configuration);

            viewModel.DatabaseSize.ShouldBe("Not found");
        }

        [Fact]
        public void PathToDatabase_WhenChanged_SavesTheNewPath()
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SqliteConnection"] = "Data Source=relative.db"
                })
                .Build();
            IAppSettingsConfigurationWriter settingsWriter = Substitute.For<IAppSettingsConfigurationWriter>();
            SettingsViewModel viewModel = CreateViewModel(configuration, settingsWriter: settingsWriter);
            string newPath = Path.Combine(Path.GetTempPath(), "MyLittleRangeBook", "new.db");

            viewModel.PathToDatabase = newPath;

            settingsWriter.Received(1).SaveDatabasePathAsync(newPath);
        }

        [Fact]
        public void LogsDirectory_WhenChanged_SavesTheNewPath()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            IAppSettingsConfigurationWriter settingsWriter = Substitute.For<IAppSettingsConfigurationWriter>();
            SettingsViewModel viewModel = CreateViewModel(configuration, settingsWriter: settingsWriter);
            string newPath = Path.Combine(Path.GetTempPath(), "MyLittleRangeBook", "Logs");

            viewModel.LogsDirectory = newPath;

            settingsWriter.Received(1).SaveLogsDirectoryAsync(newPath);
        }

        [Fact]
        public void AppVersion_UsesTheGuiAssemblyInformationalVersion()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            SettingsViewModel viewModel = CreateViewModel(configuration);

            viewModel.AppVersion.ShouldBe(typeof(SettingsViewModel).Assembly.GetAssemblyVersionInformation());
        }

        [Fact]
        public void OpenLogsFolderCommand_ReportsWhenLogsDirectoryIsNotConfigured()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            SettingsViewModel viewModel = CreateViewModel(configuration);

            viewModel.OpenLogsFolderCommand.Execute("");

            viewModel.LogsFolderStatus.ShouldBe("The logs directory is not configured.");
        }

        [Fact]
        public async Task MaintainDatabaseCommand_RunsMaintenanceAndReportsSuccess()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            ISqliteHelper sqliteHelper = Substitute.For<ISqliteHelper>();
            sqliteHelper.MaintainDatabaseAsync(Arg.Any<CancellationToken>()).Returns(Result.Ok());
            SettingsViewModel viewModel = CreateViewModel(configuration, sqliteHelper);

            await viewModel.MaintainDatabaseCommand.ExecuteAsync(null);

            await sqliteHelper.Received(1).MaintainDatabaseAsync(Arg.Any<CancellationToken>());
            viewModel.MaintenanceStatus.ShouldBe("Database vacuumed, indexes rebuilt, and statistics updated.");
        }

        [Fact]
        public async Task MaintainDatabaseCommand_ReportsMaintenanceFailure()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            ISqliteHelper sqliteHelper = Substitute.For<ISqliteHelper>();
            sqliteHelper.MaintainDatabaseAsync(Arg.Any<CancellationToken>()).Returns(Result.Fail("Database is locked."));
            SettingsViewModel viewModel = CreateViewModel(configuration, sqliteHelper);

            await viewModel.MaintainDatabaseCommand.ExecuteAsync(null);

            viewModel.MaintenanceStatus.ShouldBe("Database is locked.");
        }

        [Fact]
        public async Task CheckForUpdatesCommand_ReportsUpdaterResult()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            IGitHubGuiReleaseUpdater updater = Substitute.For<IGitHubGuiReleaseUpdater>();
            updater.CheckAndInstallUpdateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                   .Returns(new GuiReleaseUpdateResult(false, "You have the latest version (1.2.3)."));
            SettingsViewModel viewModel = CreateViewModel(configuration, releaseUpdater: updater);

            await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            await updater.Received(1).CheckAndInstallUpdateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
            viewModel.UpdateStatus.ShouldBe("You have the latest version (1.2.3).");
        }

        [Fact]
        public async Task CheckForUpdatesCommand_ReportsUpdaterFailure()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            IGitHubGuiReleaseUpdater updater = Substitute.For<IGitHubGuiReleaseUpdater>();
            updater.CheckAndInstallUpdateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                   .Returns<Task<GuiReleaseUpdateResult>>(_ => throw new HttpRequestException("GitHub is unavailable."));
            SettingsViewModel viewModel = CreateViewModel(configuration, releaseUpdater: updater);

            await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            viewModel.UpdateStatus.ShouldBe("Could not check for updates: GitHub is unavailable.");
        }

        static SettingsViewModel CreateViewModel(IConfiguration configuration, ISqliteHelper? sqliteHelper = null,
                                                 IGitHubGuiReleaseUpdater? releaseUpdater = null,
                                                 IAppSettingsConfigurationWriter? settingsWriter = null)
        {
            return new SettingsViewModel(configuration, sqliteHelper ?? Substitute.For<ISqliteHelper>(),
                                         releaseUpdater ?? Substitute.For<IGitHubGuiReleaseUpdater>(),
                                         settingsWriter ?? Substitute.For<IAppSettingsConfigurationWriter>());
        }
    }
}