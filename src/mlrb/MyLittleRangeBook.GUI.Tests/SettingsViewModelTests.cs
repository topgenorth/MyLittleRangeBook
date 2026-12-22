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
            SettingsViewModel viewModel = new(configuration, Substitute.For<ISqliteHelper>());

            viewModel.FullPathToDatabase.ShouldBe(Path.GetFullPath("relative.db"));
        }

        [Fact]
        public void AppVersion_UsesTheGuiAssemblyInformationalVersion()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            SettingsViewModel viewModel = new(configuration, Substitute.For<ISqliteHelper>());

            viewModel.AppVersion.ShouldBe(typeof(SettingsViewModel).Assembly.GetAssemblyVersionInformation());
        }

        [Fact]
        public async Task MaintainDatabaseCommand_RunsMaintenanceAndReportsSuccess()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            ISqliteHelper sqliteHelper = Substitute.For<ISqliteHelper>();
            sqliteHelper.MaintainDatabaseAsync(Arg.Any<CancellationToken>()).Returns(Result.Ok());
            SettingsViewModel viewModel = new(configuration, sqliteHelper);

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
            SettingsViewModel viewModel = new(configuration, sqliteHelper);

            await viewModel.MaintainDatabaseCommand.ExecuteAsync(null);

            viewModel.MaintenanceStatus.ShouldBe("Database is locked.");
        }
    }
}