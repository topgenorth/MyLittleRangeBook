using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Fisher;
using FluentResults;
using JasperFx.Events.Projections;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
using SharedControls.Controls;

namespace MyLittleRangeBook.GUI.Tests
{
    public class ChangeFirearmStatusCommandTests : TestBase
    {
        readonly ICartridgeCatalogService _catalog = Substitute.For<ICartridgeCatalogService>();
        readonly IDialogService           _dialogs = Substitute.For<IDialogService>();

        public ChangeFirearmStatusCommandTests() =>
            _catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>([]));

        [AvaloniaFact]
        public Task MarkingInactive_HidesTheFirearmUntilInactiveOnesAreShown() => WithViewModelAsync(
            async (viewModel, session) =>
            {
                Answer(DialogResult.Ok, "Sold");
                viewModel.SelectedFirearm = viewModel.FirearmViewModels.Single();

                await ChangeStatusAsync(viewModel);

                Assert.Empty(viewModel.FirearmViewModels);
                Assert.Null(viewModel.SelectedFirearm);

                viewModel.ShowInactive = true;
                Dispatcher.UIThread.RunJobs();
                FirearmViewModel firearm = Assert.Single(viewModel.FirearmViewModels);
                Assert.Equal(FirearmStatus.Inactive, firearm.Status);
                Assert.Equal(12, firearm.RoundsFired);
                Assert.Equal("Mark active", firearm.ChangeStatusText);

                // Reading it back through the same session gives the same answer.
                await viewModel.RefreshCommand.ExecuteAsync(null);
                Dispatcher.UIThread.RunJobs();
                firearm = Assert.Single(viewModel.FirearmViewModels);
                Assert.Equal(FirearmStatus.Inactive, firearm.Status);

                EditFirearmViewModel editor = new(firearm, _ => _dialogs, session, Substitute.For<IImageAssetStore>(),
                                                  Substitute.For<IFirearmEventWriter>(), _catalog,
                                                  Substitute.For<ILogger>());
                await editor.InitialLoadTask;
                Assert.Equal("Sold", Assert.Single(editor.Notes).Content);
            });

        [AvaloniaFact]
        public Task MarkingActive_ShowsTheFirearmAgain() => WithViewModelAsync(async (viewModel, _) =>
        {
            Answer(DialogResult.Ok);
            viewModel.ShowInactive = true;
            Dispatcher.UIThread.RunJobs();
            viewModel.SelectedFirearm = viewModel.FirearmViewModels.Single();
            await ChangeStatusAsync(viewModel);
            Assert.Equal(FirearmStatus.Inactive, viewModel.SelectedFirearm?.Status);

            await ChangeStatusAsync(viewModel);

            viewModel.ShowInactive = false;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(FirearmStatus.Active, Assert.Single(viewModel.FirearmViewModels).Status);
        });

        [AvaloniaFact]
        public Task TheToolbar_OffersTheChangeThatAppliesToTheSelectedFirearm() => WithViewModelAsync(
            async (viewModel, _) =>
            {
                Answer(DialogResult.Ok);
                FluentTheme theme = new();
                Application.Current!.Styles.Add(theme);
                Window window = new() { Content = new ManageFirearmsView { DataContext = viewModel } };
                try
                {
                    window.Show();
                    Assert.Equal(["Mark inactive"], VisibleStatusButtons(window));

                    viewModel.ShowInactive    = true;
                    viewModel.SelectedFirearm = viewModel.FirearmViewModels.Single();
                    await ChangeStatusAsync(viewModel);

                    Assert.Equal(["Mark active"], VisibleStatusButtons(window));
                    Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
                                    text => text is { Text: "Inactive", IsVisible: true });
                }
                finally
                {
                    window.Close();
                    Application.Current.Styles.Remove(theme);
                }
            });

        static string[] VisibleStatusButtons(Window window)
        {
            Dispatcher.UIThread.RunJobs();
            return window.GetVisualDescendants().OfType<Button>()
                .Where(button => button.IsVisible)
                .Select(button => ToolTip.GetTip(button) as string)
                .OfType<string>()
                .Where(tip => tip.StartsWith("Mark "))
                .ToArray();
        }

        [AvaloniaFact]
        public Task Cancelling_ChangesNothing() => WithViewModelAsync(async (viewModel, _) =>
        {
            Answer(DialogResult.Cancel);
            viewModel.SelectedFirearm = viewModel.FirearmViewModels.Single();

            await ChangeStatusAsync(viewModel);

            Assert.Equal(FirearmStatus.Active, Assert.Single(viewModel.FirearmViewModels).Status);
        });

        [AvaloniaFact]
        public Task Failure_IsReportedAndTheFirearmStaysListed()
        {
            IFirearmEventWriter writer = Substitute.For<IFirearmEventWriter>();
            writer.DeactivateAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
                .Returns(Result.Fail<FirearmStatusChange>("Database is locked."));
            return WithViewModelAsync(async (viewModel, _) =>
            {
                Answer(DialogResult.Ok);
                viewModel.SelectedFirearm = viewModel.FirearmViewModels.Single();

                await ChangeStatusAsync(viewModel);

                await _dialogs.Received(1).ShowOverlayDialogAsync<DialogResult>(
                    "Error", "Database is locked.", Arg.Any<DialogCommand[]>());
                Assert.Equal(FirearmStatus.Active, Assert.Single(viewModel.FirearmViewModels).Status);
            }, writer);
        }

        void Answer(DialogResult answer, string? note = null) =>
            _dialogs.ShowOverlayDialogAsync<DialogResult>(Arg.Any<string>(), Arg.Any<ChangeFirearmStatusViewModel>(),
                                                          Arg.Any<DialogCommand[]>())
                .Returns(call =>
                {
                    ((ChangeFirearmStatusViewModel)call[1]).Note = note;
                    return answer;
                });

        static async Task ChangeStatusAsync(ManageFirearmsViewModel viewModel)
        {
            await viewModel.ChangeFirearmStatusCommand.ExecuteAsync(viewModel.SelectedFirearm);
            Dispatcher.UIThread.RunJobs();
        }

        async Task WithViewModelAsync(Func<ManageFirearmsViewModel, IDocumentSession, Task> test,
                                      IFirearmEventWriter? writer = null)
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.NewGuid():N}.db");
            DocumentStore store = DocumentStore.For(options =>
            {
                options.Connection($"Data Source={databasePath};Pooling=False");
                options.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
            });
            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                                                            new FirearmCreated("Rifle", DateTimeOffset.UtcNow));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                IFirearmRoundCountService roundCounts = Substitute.For<IFirearmRoundCountService>();
                roundCounts.GetRoundCountsAsync(Arg.Any<CancellationToken>())
                    .Returns(Result.Ok<IReadOnlyList<FirearmRoundCount>>(
                                 [new FirearmRoundCount { Name = "Rifle", RoundCount = 12 }]));

                await using IDocumentSession session = store.IdentitySession();
                ManageFirearmsViewModel viewModel = new(
                    _ => _dialogs, Substitute.For<ILogger>(), session, roundCounts, _catalog,
                    Substitute.For<IImageAssetStore>(),
                    writer ?? new FirearmEventWriter(session, _catalog, Substitute.For<ILogger>()));
                await viewModel.InitialLoadTask;
                Dispatcher.UIThread.RunJobs();
                await test(viewModel, session);
            }
            finally
            {
                await store.DisposeAsync();
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }
    }
}
