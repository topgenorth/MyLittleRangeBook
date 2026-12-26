using Fisher;
using JasperFx.Events;
using JasperFx.Events.Projections;
using FluentResults;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.Tests
{
    public class ManageFirearmsViewModelTests : TestBase
    {
        [Fact]
        public async Task InitialLoad_DisplaysActiveFirearmsByNameWithTheirRoundCounts()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.NewGuid():N}.db");
            DocumentStore store = DocumentStore.For(options =>
                                                    {
                                                        options.Connection(
                                                            $"Data Source={databasePath};Pooling=False");
                                                        options.Schema.For<Firearm>()
                                                            .UniqueIndex(firearm => firearm.NameKey)
                                                            .UseNumericRevisions();
                                                        options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                                                    });
            SynchronizationContext? previousContext = SynchronizationContext.Current;

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    DateTimeOffset now = DateTimeOffset.UtcNow;
                    MlrbId cartridgeId = new(Guid.CreateVersion7());
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                        new FirearmCreated("Zulu", now, Guid.CreateVersion7(), cartridgeId, FirearmType.Rifle));
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                        new FirearmCreated("alpha", now, Guid.CreateVersion7(), cartridgeId, FirearmType.Pistol));
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                        new FirearmCreated("Echo", now, Guid.CreateVersion7(), cartridgeId, FirearmType.Shotgun));
                    seedSession.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                        new FirearmCreated("Beta", now, Guid.CreateVersion7(), cartridgeId, FirearmType.Rifle),
                        new FirearmDeactivated("Beta", now));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                    ICartridgeCatalogService catalog = CreateCartridgeCatalogService(new CartridgeCatalogItem(
                        cartridgeId, "9mm Luger", null, [], [], [], null, 0, 0, false, true, true));

                    IReadOnlyList<FirearmRoundCount> roundCounts =
                    [
                        new() { Name = "alpha", RoundCount = 25 },
                        new() { Name = "Zulu", RoundCount = 120 },
                        new() { Name = "Beta", RoundCount = 400 }
                    ];
                    IFirearmRoundCountService roundCountService = Substitute.For<IFirearmRoundCountService>();
                    roundCountService.GetRoundCountsAsync(Arg.Any<CancellationToken>())
                        .Returns(Result.Ok(roundCounts));

                    SynchronizationContext.SetSynchronizationContext(new ImmediateSynchronizationContext());
                    await using IDocumentSession session = store.IdentitySession();
                    ManageFirearmsViewModel viewModel = new(
                        _ => Substitute.For<IDialogService>(),
                        Substitute.For<ILogger>(),
                        session,
                        roundCountService,
                        catalog,
                        Substitute.For<IImageAssetStore>(),
                        Substitute.For<IFirearmEventWriter>());

                    await viewModel.InitialLoadTask;

                    Assert.Equal(new[] { "alpha", "Echo", "Zulu" },
                        viewModel.FirearmViewModels.Select(firearm => firearm.Name));
                    Assert.Equal(new[] { 25, 0, 120 },
                        viewModel.FirearmViewModels.Select(firearm => firearm.RoundsFired));
                    Assert.Equal(new[] { FirearmType.Pistol, FirearmType.Shotgun, FirearmType.Rifle },
                        viewModel.FirearmViewModels.Select(firearm => firearm.Type));
                    Assert.All(viewModel.FirearmViewModels, firearm => Assert.Equal("9mm Luger", firearm.CartridgeName));
                }
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
                await store.DisposeAsync();
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        [Fact]
        public async Task LoadDataCommand_PropagatesCancellation()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.NewGuid():N}.db");
            DocumentStore store = DocumentStore.For(options =>
                                                    {
                                                        options.Connection(
                                                            $"Data Source={databasePath};Pooling=False");
                                                        options.Schema.For<Firearm>()
                                                            .UniqueIndex(firearm => firearm.NameKey)
                                                            .UseNumericRevisions();
                                                        options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                                                    });
            SynchronizationContext? previousContext = SynchronizationContext.Current;

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);

                TaskCompletionSource roundCountRequestStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
                int roundCountCallCount = 0;
                IFirearmRoundCountService roundCountService = Substitute.For<IFirearmRoundCountService>();
                roundCountService.GetRoundCountsAsync(Arg.Any<CancellationToken>())
                    .Returns(async callInfo =>
                    {
                        if (Interlocked.Increment(ref roundCountCallCount) == 1)
                        {
                            return Result.Ok<IReadOnlyList<FirearmRoundCount>>([]);
                        }

                        roundCountRequestStarted.SetResult();
                        await Task.Delay(Timeout.Infinite, callInfo.Arg<CancellationToken>());
                        return Result.Ok<IReadOnlyList<FirearmRoundCount>>([]);
                    });

                SynchronizationContext.SetSynchronizationContext(new ImmediateSynchronizationContext());
                await using IDocumentSession session = store.IdentitySession();
                ManageFirearmsViewModel viewModel = new(
                    _ => Substitute.For<IDialogService>(),
                    Substitute.For<ILogger>(),
                    session,
                    roundCountService,
                    CreateCartridgeCatalogService(),
                    Substitute.For<IImageAssetStore>(),
                    Substitute.For<IFirearmEventWriter>());
                await viewModel.InitialLoadTask;

                Task loadTask = viewModel.LoadDataCommand.ExecuteAsync(null);
                await roundCountRequestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5),
                    TestContext.Current.CancellationToken);
                viewModel.LoadDataCommand.Cancel();

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    loadTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
                await store.DisposeAsync();
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        sealed class ImmediateSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback callback, object? state) => callback(state);
        }

        static ICartridgeCatalogService CreateCartridgeCatalogService(params CartridgeCatalogItem[] cartridges)
        {
            ICartridgeCatalogService service = Substitute.For<ICartridgeCatalogService>();
            service.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>(cartridges)));
            return service;
        }
    }
}