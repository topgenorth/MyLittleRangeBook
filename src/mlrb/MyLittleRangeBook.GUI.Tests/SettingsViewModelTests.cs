using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Fisher;
using FluentResults;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MyLittleRangeBook;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using MyLittleRangeBook.Sqlite;
using NSubstitute;
using SharedControls.Controls;
using SharedControls.Services;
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
        public async Task CheckForUpdatesCommand_WhenUpToDate_ReportsTheVersionWithoutAsking()
        {
            IGitHubGuiReleaseUpdater updater = UpdaterFinding(null);
            IDialogService dialogs = Substitute.For<IDialogService>();
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), releaseUpdater: updater,
                                                          dialogService: dialogs);

            await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            viewModel.UpdateStatus.ShouldBe("You have the latest version (1.2.3).");
            await dialogs.DidNotReceive().ShowOverlayDialogAsync<DialogResult>(
                Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<DialogCommand[]>());
        }

        [Theory]
        [InlineData(DialogResult.Yes, 1, "Updating to version 1.2.3 and restarting...")]
        [InlineData(DialogResult.No, 0, "Version 1.2.3 is available, but was not installed.")]
        [InlineData(DialogResult.None, 0, "Version 1.2.3 is available, but was not installed.")]
        public async Task CheckForUpdatesCommand_InstallsAnUpdateOnlyWhenTheUserAgrees(
            DialogResult answer, int installs, string status)
        {
            GuiReleaseUpdate update = CreateUpdate();
            IGitHubGuiReleaseUpdater updater = UpdaterFinding(update);
            IDialogService dialogs = Substitute.For<IDialogService>();
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), releaseUpdater: updater,
                                                          dialogAnswer: answer, dialogService: dialogs);

            await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            await dialogs.Received(1).ShowOverlayDialogAsync<DialogResult>(
                "Install update?", Arg.Is<object?>(message => message!.ToString()!.Contains("1.2.3")),
                Arg.Any<DialogCommand[]>());
            await updater.Received(installs).InstallUpdateAsync(update, Arg.Any<CancellationToken>());
            viewModel.UpdateStatus.ShouldBe(status);
        }

        [Fact]
        public async Task CheckForUpdatesCommand_ReportsACheckFailure()
        {
            IGitHubGuiReleaseUpdater updater = Substitute.For<IGitHubGuiReleaseUpdater>();
            updater.CheckForUpdateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                   .Returns<Task<GuiReleaseCheckResult>>(_ => throw new HttpRequestException("GitHub is unavailable."));
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), releaseUpdater: updater);

            await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            viewModel.UpdateStatus.ShouldBe("Could not update: GitHub is unavailable.");
        }

        [Fact]
        public async Task CheckForUpdatesCommand_ReportsAnInstallFailure()
        {
            IGitHubGuiReleaseUpdater updater = UpdaterFinding(CreateUpdate());
            updater.InstallUpdateAsync(Arg.Any<GuiReleaseUpdate>(), Arg.Any<CancellationToken>())
                   .Returns(Task.FromException(new InvalidDataException("The checksum is wrong.")));
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), releaseUpdater: updater,
                                                          dialogAnswer: DialogResult.Yes);

            await viewModel.CheckForUpdatesCommand.ExecuteAsync(null);

            viewModel.UpdateStatus.ShouldBe("Could not update: The checksum is wrong.");
        }

        static GuiReleaseUpdate CreateUpdate() =>
            new(new Version(1, 2, 3), new GitHubReleaseAsset("gui.zip", null), new GitHubReleaseAsset("sums", null));

        static IGitHubGuiReleaseUpdater UpdaterFinding(GuiReleaseUpdate? update)
        {
            IGitHubGuiReleaseUpdater updater = Substitute.For<IGitHubGuiReleaseUpdater>();
            updater.CheckForUpdateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
                   .Returns(new GuiReleaseCheckResult(new Version(1, 2, 3), update));
            return updater;
        }

        [Fact]
        public async Task SyncRangeSessionsWithGoogleSheetsCommand_ReportsSummaryAndWarnings()
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"{GoogleSheetsSyncConfiguration.SectionName}:{GoogleSheetsSyncConfiguration.SpreadsheetIdKey}"] =
                        "spreadsheet-id"
                })
                .Build();
            IGoogleSheetsRangeSessionSyncService syncService =
                Substitute.For<IGoogleSheetsRangeSessionSyncService>();
            syncService.SyncAsync("spreadsheet-id", Arg.Any<CancellationToken>())
                       .Returns(Result.Ok(new GoogleSheetsSyncSummary(2, 1, 3, 4, 5, ["One row was skipped."])));
            SettingsViewModel viewModel = CreateViewModel(configuration, googleSheetsSyncService: syncService);

            await viewModel.SyncRangeSessionsWithGoogleSheetsCommand.ExecuteAsync(null);

            await syncService.Received(1).SyncAsync("spreadsheet-id", Arg.Any<CancellationToken>());
            string status = viewModel.GoogleSheetsSyncStatus ??
                            throw new InvalidOperationException("The sync command did not report a status.");
            status.ShouldContain("completed with warnings");
            status.ShouldContain("Exported 2 range sessions");
            status.ShouldContain("One row was skipped.");
        }

        [Fact]
        public async Task SyncRangeSessionsWithGoogleSheetsCommand_ReportsSyncFailure()
        {
            IConfiguration configuration = new ConfigurationBuilder().Build();
            IGoogleSheetsRangeSessionSyncService syncService =
                Substitute.For<IGoogleSheetsRangeSessionSyncService>();
            syncService.SyncAsync(string.Empty, Arg.Any<CancellationToken>())
                       .Returns(Result.Fail<GoogleSheetsSyncSummary>("A Google spreadsheet ID is required."));
            SettingsViewModel viewModel = CreateViewModel(configuration, googleSheetsSyncService: syncService);

            await viewModel.SyncRangeSessionsWithGoogleSheetsCommand.ExecuteAsync(null);

            await syncService.Received(1).SyncAsync(string.Empty, Arg.Any<CancellationToken>());
            viewModel.GoogleSheetsSyncStatus.ShouldBe(
                "Google Sheets sync failed: A Google spreadsheet ID is required.");
        }

        [AvaloniaFact]
        public async Task SettingsView_SyncButton_ExecutesSyncCommandThroughCompiledBinding()
        {
            IConfiguration configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    [$"{GoogleSheetsSyncConfiguration.SectionName}:{GoogleSheetsSyncConfiguration.SpreadsheetIdKey}"] =
                        "spreadsheet-id"
                })
                .Build();
            IGoogleSheetsRangeSessionSyncService syncService =
                Substitute.For<IGoogleSheetsRangeSessionSyncService>();
            syncService.SyncAsync("spreadsheet-id", Arg.Any<CancellationToken>())
                       .Returns(Result.Ok(new GoogleSheetsSyncSummary(0, 0, 0, 0, 0, [])));
            SettingsViewModel viewModel = CreateViewModel(configuration, googleSheetsSyncService: syncService);
            SettingsView view = new() { DataContext = viewModel };
            Window window = new() { Content = view };
            window.Show();

            try
            {
                Button syncButton = window.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.Content?.ToString() == "Sync range sessions with Google Sheets");

                syncButton.Command!.Execute(null);
                await viewModel.SyncRangeSessionsWithGoogleSheetsCommand.ExecutionTask!;

                await syncService.Received(1).SyncAsync("spreadsheet-id", Arg.Any<CancellationToken>());
            }
            finally
            {
                window.Close();
            }
        }

        [Theory]
        [InlineData("book-1", true, true)]
        [InlineData("", true, false)]
        [InlineData("book-1", false, false)]
        public async Task SyncCommand_IsEnabledOnlyWhenWorkbookAndOAuthClientAreSet(string workbook, bool hasClient,
                                                                                   bool enabled)
        {
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(),
                                                          authorization: Authorization(hasClient),
                                                          workbookSettings: WorkbookSettings(workbook));

            await viewModel.RefreshGoogleSheetsStatusCommand.ExecuteAsync(null);

            viewModel.SyncRangeSessionsWithGoogleSheetsCommand.CanExecute(null).ShouldBe(enabled);
            viewModel.RemoveOAuthClientCommand.CanExecute(null).ShouldBe(hasClient);
            viewModel.SignOutOfGoogleCommand.CanExecute(null).ShouldBeFalse();
        }

        [Fact]
        public async Task WhileSyncing_OnlyCancelIsAvailable()
        {
            IGoogleSheetsRangeSessionSyncService syncService = Substitute.For<IGoogleSheetsRangeSessionSyncService>();
            syncService.SyncAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(async call =>
            {
                await Task.Delay(Timeout.Infinite, call.Arg<CancellationToken>());
                return Result.Ok(new GoogleSheetsSyncSummary(0, 0, 0, 0, 0, []));
            });
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(),
                                                          googleSheetsSyncService: syncService,
                                                          authorization: Authorization(true, true),
                                                          workbookSettings: WorkbookSettings("book-1"));
            await viewModel.RefreshGoogleSheetsStatusCommand.ExecuteAsync(null);

            Task sync = viewModel.SyncRangeSessionsWithGoogleSheetsCommand.ExecuteAsync(null);

            viewModel.SaveWorkbookCommand.CanExecute(null).ShouldBeFalse();
            viewModel.ImportOAuthClientCommand.CanExecute(null).ShouldBeFalse();
            viewModel.SignOutOfGoogleCommand.CanExecute(null).ShouldBeFalse();
            viewModel.RemoveOAuthClientCommand.CanExecute(null).ShouldBeFalse();
            viewModel.ExportRangeSessionsToCsvCommand.CanExecute(null).ShouldBeFalse();
            viewModel.SyncRangeSessionsWithGoogleSheetsCancelCommand.CanExecute(null).ShouldBeTrue();
            viewModel.SyncRangeSessionsWithGoogleSheetsCancelCommand.Execute(null);
            await sync;

            viewModel.GoogleSheetsSyncStatus.ShouldBe("Google Sheets sync cancelled.");
            viewModel.SignOutOfGoogleCommand.CanExecute(null).ShouldBeTrue();
        }

        [Theory]
        [InlineData(DialogResult.Yes, "book-2")]
        [InlineData(DialogResult.No, "book-1")]
        public async Task SaveWorkbook_WhenReplacing_AsksFirst(DialogResult answer, string expected)
        {
            IGoogleSheetsWorkbookSettings settings = WorkbookSettings("book-1");
            settings.SaveAsync("book-2", false, Arg.Any<CancellationToken>())
                    .Returns(Result.Fail<string>(new WorkbookReplacementError("book-1", "book-2")));
            settings.SaveAsync("book-2", true, Arg.Any<CancellationToken>()).Returns(Result.Ok("book-2"));
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(),
                                                          workbookSettings: settings, dialogAnswer: answer);
            viewModel.WorkbookUrlOrId.ShouldBe("book-1");
            viewModel.WorkbookUrlOrId = "book-2";

            await viewModel.SaveWorkbookCommand.ExecuteAsync(null);

            viewModel.WorkbookUrlOrId.ShouldBe(expected);
            await settings.Received(answer == DialogResult.Yes ? 1 : 0)
                          .SaveAsync("book-2", true, Arg.Any<CancellationToken>());
        }

        [Theory]
        [InlineData(DialogResult.Yes, 1)]
        [InlineData(DialogResult.No, 0)]
        public async Task RemoveOAuthClient_AsksFirst(DialogResult answer, int calls)
        {
            IGoogleSheetsAuthorization authorization = Authorization(true, true);
            authorization.RemoveOAuthClientAsync(Arg.Any<CancellationToken>())
                         .Returns(Result.Ok(GoogleSignOutOutcome.RemovedLocallyOnly));
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(),
                                                          authorization: authorization, dialogAnswer: answer);

            await viewModel.RemoveOAuthClientCommand.ExecuteAsync(null);

            await authorization.Received(calls).RemoveOAuthClientAsync(Arg.Any<CancellationToken>());
            if (calls == 1)
            {
                viewModel.GoogleSheetsSyncStatus!.ShouldContain("could not be reached");
            }
        }

        [Fact]
        public async Task ImportOAuthClient_ReportsSuccessAndRefreshesStatus()
        {
            IGoogleSheetsAuthorization authorization = Authorization(true, usesFallback: true);
            authorization.ImportOAuthClientAsync(Arg.Any<Stream>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(),
                                                          authorization: authorization);

            await viewModel.ImportOAuthClientFromAsync(new MemoryStream(), TestContext.Current.CancellationToken);

            viewModel.GoogleSheetsSyncStatus!.ShouldContain("You can now delete");
            viewModel.HasOAuthClient.ShouldBeTrue();
            viewModel.GoogleSheetsStorageWarning.ShouldNotBeNull();
        }

        [AvaloniaFact]
        public async Task SettingsView_HelpButton_ShowsTheGoogleSheetsInstructions()
        {
            IDialogService dialogService = Substitute.For<IDialogService>();
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(),
                                                          dialogService: dialogService);
            Window window = new() { Content = new SettingsView { DataContext = viewModel } };
            window.Show();

            try
            {
                Button helpButton = window.GetVisualDescendants().OfType<Button>()
                    .Single(button => AutomationProperties.GetName(button) == "Google Sheets setup help");

                helpButton.Command!.Execute(null);
                await viewModel.ShowGoogleSheetsHelpCommand.ExecutionTask!;

                await dialogService.Received(1).ShowOverlayDialogAsync<DialogResult>(
                    "Set up Google Sheets sync", Arg.Any<GoogleSheetsHelpViewModel>(), Arg.Any<DialogCommand[]>());
            }
            finally
            {
                window.Close();
            }
        }

        [AvaloniaFact]
        public void GoogleSheetsHelpView_LinksToGoogle()
        {
            Window window = new() { Content = new GoogleSheetsHelpView() };
            window.Show();

            try
            {
                window.GetVisualDescendants().OfType<HyperlinkButton>()
                      .Select(link => link.NavigateUri?.AbsoluteUri)
                      .ShouldBe([
                          "https://docs.google.com/spreadsheets/",
                          "https://console.cloud.google.com/",
                          "https://developers.google.com/workspace/guides/create-credentials"
                      ]);
            }
            finally
            {
                window.Close();
            }
        }

        [Fact]
        public async Task ExportRangeSessions_WritesTheSelectedFileAndReportsTheCount()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Pooling = false
            }.ToString();
            try
            {
                await using DocumentStore store = DocumentStore.For(options =>
                {
                    options.Connection(connectionString);
                    options.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    options.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using IDocumentSession session = store.IdentitySession();
                Guid id = Guid.CreateVersion7();
                session.Events.StartStream<SimpleRangeSession>(id, new SimpleRangeSessionCreatedFromCli(
                    id, id, id, new DateOnly(2025, 6, 12), "Rifle", "North Range", 20, null, null,
                    DateTimeOffset.UtcNow));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
                using MemoryStream output = new();
                IStorageFile file = Substitute.For<IStorageFile>();
                file.Name.Returns("chosen.csv");
                file.OpenWriteAsync().Returns(output);
                SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), session: session);

                await viewModel.ExportRangeSessionsToAsync(file, TestContext.Current.CancellationToken);

                viewModel.CsvExportStatus.ShouldBe("Exported 1 range sessions to 'chosen.csv'.");
                string[] lines = System.Text.Encoding.UTF8.GetString(output.ToArray())
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries);
                lines.Length.ShouldBe(2);
                lines[1].ShouldContain("2025-06-12,Rifle,North Range,20");
            }
            finally
            {
                File.Delete(databasePath);
            }
        }

        [Fact]
        public async Task ExportRangeSessions_WhenReadingFails_LeavesTheSelectedFileAlone()
        {
            IDocumentSession session = Substitute.For<IDocumentSession>();
            session.Events.Returns(_ => throw new InvalidOperationException("Database is locked."));
            IStorageFile file = Substitute.For<IStorageFile>();
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), session: session);

            await viewModel.ExportRangeSessionsToAsync(file, TestContext.Current.CancellationToken);

            viewModel.CsvExportStatus.ShouldBe("Export failed: Database is locked.");
            await file.DidNotReceive().OpenWriteAsync();
        }

        [AvaloniaFact]
        public async Task SettingsView_ExportButton_DoesNothingWhenNoFileIsSelected()
        {
            // The headless storage provider behaves as if the user cancelled the save dialog.
            IDocumentSession session = Substitute.For<IDocumentSession>();
            SettingsViewModel viewModel = CreateViewModel(new ConfigurationBuilder().Build(), session: session);
            Window window = new() { Content = new SettingsView { DataContext = viewModel } };
            // The test application doesn't load the app's icons, so stand in for the one the button uses.
            StreamGeometry icon = new();
            window.Resources["PhosphorIcons.FileCsvLight"] = icon;
            window.Show();

            try
            {
                Button exportButton = window.GetVisualDescendants().OfType<Button>()
                    .Single(button => AutomationProperties.GetName(button) == "Export range sessions to CSV…");
                exportButton.GetVisualDescendants().OfType<PathIcon>().Single().Data
                    .ShouldBeSameAs(icon);

                exportButton.Command!.Execute(null);
                await viewModel.ExportRangeSessionsToCsvCommand.ExecutionTask!;

                viewModel.CsvExportStatus.ShouldBeNull();
                session.ReceivedCalls().ShouldBeEmpty();
            }
            finally
            {
                window.Close();
            }
        }

        static IGoogleSheetsAuthorization Authorization(bool hasClient, bool signedIn = false, bool usesFallback = false)
        {
            IGoogleSheetsAuthorization authorization = Substitute.For<IGoogleSheetsAuthorization>();
            authorization.GetStatusAsync(Arg.Any<CancellationToken>())
                         .Returns(Result.Ok(new GoogleSheetsAuthorizationStatus(hasClient, signedIn, usesFallback)));
            return authorization;
        }

        static IGoogleSheetsWorkbookSettings WorkbookSettings(string spreadsheetId)
        {
            IGoogleSheetsWorkbookSettings settings = Substitute.For<IGoogleSheetsWorkbookSettings>();
            settings.SpreadsheetId.Returns(spreadsheetId);
            return settings;
        }

        static SettingsViewModel CreateViewModel(IConfiguration configuration, ISqliteHelper? sqliteHelper = null,
                                                 IGitHubGuiReleaseUpdater? releaseUpdater = null,
                                                 IAppSettingsConfigurationWriter? settingsWriter = null,
                                                 IGoogleSheetsRangeSessionSyncService? googleSheetsSyncService = null,
                                                 IGoogleSheetsAuthorization? authorization = null,
                                                 IGoogleSheetsWorkbookSettings? workbookSettings = null,
                                                 DialogResult dialogAnswer = DialogResult.None,
                                                 IDialogService? dialogService = null,
                                                 IDocumentSession? session = null)
        {
            dialogService ??= Substitute.For<IDialogService>();
            dialogService.ShowOverlayDialogAsync<DialogResult>(Arg.Any<string>(), Arg.Any<object?>(),
                                                               Arg.Any<DialogCommand[]>())
                         .Returns(dialogAnswer);
            return new SettingsViewModel(configuration, sqliteHelper ?? Substitute.For<ISqliteHelper>(),
                                         releaseUpdater ?? Substitute.For<IGitHubGuiReleaseUpdater>(),
                                         settingsWriter ?? Substitute.For<IAppSettingsConfigurationWriter>(),
                                         googleSheetsSyncService ??
                                         Substitute.For<IGoogleSheetsRangeSessionSyncService>(),
                                         authorization ?? Authorization(false),
                                         workbookSettings ?? WorkbookSettings(configuration[
                                             $"{GoogleSheetsSyncConfiguration.SectionName}:{GoogleSheetsSyncConfiguration.SpreadsheetIdKey}"] ?? string.Empty),
                                         _ => dialogService,
                                         session ?? Substitute.For<IDocumentSession>(),
                                         Substitute.For<Serilog.ILogger>());
        }
    }
}