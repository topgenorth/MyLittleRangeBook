using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
    public class RecalculateRoundCountsCommandTests : TestBase
    {
        const string DialogTitle = "Recalculate All Round Counts";

        readonly IDialogService           _dialogs     = Substitute.For<IDialogService>();
        readonly IFirearmRoundCountService _roundCounts = Substitute.For<IFirearmRoundCountService>();
        int _storedCount = 520;

        public RecalculateRoundCountsCommandTests()
        {
            _roundCounts.GetRoundCountsAsync(Arg.Any<CancellationToken>())
                .Returns(_ => Result.Ok<IReadOnlyList<FirearmRoundCount>>(
                             [new FirearmRoundCount { Name = "Rifle", RoundCount = _storedCount }]));
            _dialogs.RunWithBusyDialogAsync(Arg.Any<string>(), Arg.Any<string>(),
                                            Arg.Any<Func<Task<Result<IReadOnlyList<FirearmRoundCountCorrection>>>>>())
                .Returns(call => call.Arg<Func<Task<Result<IReadOnlyList<FirearmRoundCountCorrection>>>>>()());
        }

        [AvaloniaFact]
        public Task CorrectedCounts_AreReportedAndTheListIsRefreshed() => WithViewModelAsync(async viewModel =>
        {
            viewModel.SelectedFirearm = viewModel.FirearmViewModels[0];
            RecalculationReturns(() =>
            {
                _storedCount = 480;
                return Corrections(new("Pistol", 0, 7), new("Rifle", 520, 480));
            });

            await RecalculateAsync(viewModel);

            await AssertReportedAsync("Corrected round counts:\nPistol: 0 → 7\nRifle: 520 → 480");
            Assert.Equal("Rifle", viewModel.SelectedFirearm?.Name);
            Assert.Equal(480, viewModel.SelectedFirearm?.RoundsFired);
        });

        [AvaloniaFact]
        public Task CorrectCounts_AreReportedWithoutASelectedFirearm() => WithViewModelAsync(async viewModel =>
        {
            RecalculationReturns(() => Corrections());
            Assert.Null(viewModel.SelectedFirearm);
            Assert.True(viewModel.RecalculateRoundCountsCommand.CanExecute(null));

            await RecalculateAsync(viewModel);

            await AssertReportedAsync("All round counts are already correct.");
        });

        [AvaloniaFact]
        public Task ManyCorrections_AreSummarized() => WithViewModelAsync(async viewModel =>
        {
            RecalculationReturns(() => Corrections(
                Enumerable.Range(1, 12).Select(i => new FirearmRoundCountCorrection($"F{i}", 0, i)).ToArray()));

            await RecalculateAsync(viewModel);

            await _dialogs.Received(1).ShowOverlayDialogAsync<DialogResult>(
                DialogTitle, Arg.Is<string>(m => m.EndsWith("F10: 0 → 10\n…and 2 more.")), Arg.Any<DialogCommand[]>());
        });

        [AvaloniaFact]
        public Task Failure_IsReported() => WithViewModelAsync(async viewModel =>
        {
            RecalculationReturns(
                () => Result.Fail<IReadOnlyList<FirearmRoundCountCorrection>>("Database is locked."));

            await RecalculateAsync(viewModel);

            await AssertReportedAsync(
                "The round counts could not be recalculated, and were not changed. Database is locked.");
        });

        [AvaloniaFact]
        public Task Exception_IsReported() => WithViewModelAsync(async viewModel =>
        {
            RecalculationReturns(() => throw new InvalidOperationException("Boom."));

            await RecalculateAsync(viewModel);

            await AssertReportedAsync("The round counts could not be recalculated, and were not changed. Boom.");
        });

        void RecalculationReturns(Func<Result<IReadOnlyList<FirearmRoundCountCorrection>>> result) =>
            _roundCounts.RecalculateRoundCountsAsync(Arg.Any<CancellationToken>()).Returns(_ => result());

        static Result<IReadOnlyList<FirearmRoundCountCorrection>> Corrections(
            params FirearmRoundCountCorrection[] corrections) =>
            Result.Ok<IReadOnlyList<FirearmRoundCountCorrection>>(corrections);

        static async Task RecalculateAsync(ManageFirearmsViewModel viewModel)
        {
            await viewModel.RecalculateRoundCountsCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
        }

        Task AssertReportedAsync(string message) =>
            _dialogs.Received(1).ShowOverlayDialogAsync<DialogResult>(
                DialogTitle, message, Arg.Any<DialogCommand[]>());

        async Task WithViewModelAsync(Func<ManageFirearmsViewModel, Task> test)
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
                await using IDocumentSession session = store.IdentitySession();
                session.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                                                    new FirearmCreated("Rifle", DateTimeOffset.UtcNow));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);

                ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
                catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                    .Returns(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>([]));
                ManageFirearmsViewModel viewModel = new(_ => _dialogs, Substitute.For<ILogger>(), session, _roundCounts,
                                                        catalog, Substitute.For<IImageAssetStore>(),
                                                        Substitute.For<IFirearmEventWriter>());
                await viewModel.InitialLoadTask;
                Dispatcher.UIThread.RunJobs();
                await test(viewModel);
            }
            finally
            {
                await store.DisposeAsync();
                await SqliteTestDatabase.DeleteAsync(databasePath);
            }
        }
    }
}
