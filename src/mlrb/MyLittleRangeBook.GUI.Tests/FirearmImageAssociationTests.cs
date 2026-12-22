using FluentResults;
using Fisher;
using Fisher.Linq;
using Avalonia;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Serilog;
using SharedControls.Services;

namespace MyLittleRangeBook.GUI.Tests
{
    [CollectionDefinition("Firearm image association", DisableParallelization = true)]
    public sealed class FirearmImageAssociationCollection
    {
    }

    [Collection("Firearm image association")]
    public sealed class FirearmImageAssociationTests : TestBase
    {
        static FirearmImageAssociationTests() => AvaloniaGuiTestApplication.BuildAvaloniaApp()
            .SetupWithoutStarting();

        [Fact]
        public async Task InitialLoad_ShowsImagesFromHistoricalSessionsUsingNormalizedFirearmName()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.CreateVersion7():N}.db");
            DocumentStore store = CreateStore(databasePath);

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);

                Guid sharedImageId = Guid.CreateVersion7();
                Guid otherImageId = Guid.CreateVersion7();
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    AddSessionWithImage(seedSession, Guid.CreateVersion7(), "  rIFLE  ", sharedImageId);
                    AddSessionWithImage(seedSession, Guid.CreateVersion7(), "RIFLE", sharedImageId);
                    AddSessionWithImage(seedSession, Guid.CreateVersion7(), "Rifle", otherImageId);
                    AddSessionWithImage(seedSession, Guid.CreateVersion7(), "Shotgun", Guid.CreateVersion7());
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                IImageAssetStore imageAssetStore = CreateImageAssetStore();
                await using IDocumentSession querySession = store.IdentitySession();
                EditFirearmViewModel viewModel = CreateViewModel("Rifle", querySession, imageAssetStore);

                await viewModel.InitialLoadTask;

                await imageAssetStore.Received(1).GetAsync(sharedImageId, Arg.Any<CancellationToken>());
                await imageAssetStore.Received(1).GetAsync(otherImageId, Arg.Any<CancellationToken>());
                Assert.Equal(new[] { sharedImageId, otherImageId }.Order(),
                             viewModel.Images.Select(image => image.ImageId).Order());
            }
            finally
            {
                await store.DisposeAsync();
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        [Fact]
        public async Task InitialLoad_MovesImageToTheSessionCurrentFirearm()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.CreateVersion7():N}.db");
            DocumentStore store = CreateStore(databasePath);

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);

                Guid rangeSessionId = Guid.CreateVersion7();
                Guid imageId = Guid.CreateVersion7();
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    AddSessionWithImage(seedSession, rangeSessionId, "Rifle", imageId);
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                IImageAssetStore imageAssetStore = CreateImageAssetStore();
                await using IDocumentSession previousFirearmSession = store.IdentitySession();
                EditFirearmViewModel previousFirearm = CreateViewModel("Rifle", previousFirearmSession,
                                                                        imageAssetStore);
                await previousFirearm.InitialLoadTask;
                await imageAssetStore.Received(1).GetAsync(imageId, Arg.Any<CancellationToken>());
                Assert.Equal(new[] { imageId }, previousFirearm.Images.Select(image => image.ImageId));

                await using (IDocumentSession updateSession = store.IdentitySession())
                {
                    updateSession.Events.Append(rangeSessionId,
                        new SimpleRangeSessionModifiedFromGui(rangeSessionId,
                                                               Guid.CreateVersion7(),
                                                               Guid.CreateVersion7(),
                                                               new DateOnly(2026, 12, 13),
                                                               "Rifle",
                                                               "Range",
                                                               10,
                                                               "Shotgun",
                                                               "Range",
                                                               10,
                                                               null,
                                                               null,
                                                               DateTimeOffset.UtcNow));
                    await updateSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                await using IDocumentSession oldFirearmQuerySession = store.IdentitySession();
                EditFirearmViewModel oldFirearm = CreateViewModel("Rifle", oldFirearmQuerySession,
                                                                  imageAssetStore);
                await oldFirearm.InitialLoadTask;
                await using IDocumentSession newFirearmQuerySession = store.IdentitySession();
                EditFirearmViewModel newFirearm = CreateViewModel("Shotgun", newFirearmQuerySession,
                                                                  imageAssetStore);
                await newFirearm.InitialLoadTask;

                Assert.Empty(oldFirearm.Images);
                Assert.Equal(new[] { imageId }, newFirearm.Images.Select(image => image.ImageId));
            }
            finally
            {
                await store.DisposeAsync();
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        [Fact]
        public async Task SaveCommand_AppendsModificationEventAndUpdatesFirearmSnapshot()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.CreateVersion7():N}.db");
            DocumentStore store = CreateStore(databasePath);
            Guid firearmId = Guid.CreateVersion7();

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Events.StartStream<Firearm>(firearmId,
                        new FirearmCreated("Rifle", DateTimeOffset.UtcNow, Guid.CreateVersion7()));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                IImageAssetStore imageAssetStore = CreateImageAssetStore();
                await using IDocumentSession editSession = store.IdentitySession();
                Firearm firearm = Assert.Single(await editSession.Query<Firearm>()
                    .ToListAsync(TestContext.Current.CancellationToken));
                EditFirearmViewModel viewModel = new(new FirearmViewModel(firearm, 0),
                    _ => Substitute.For<IDialogService>(),
                    editSession,
                    imageAssetStore,
                    Substitute.For<ILogger>());
                await viewModel.InitialLoadTask;
                viewModel.ModificationDescription = "Replaced the sights.";

                await viewModel.SaveCommand.ExecuteAsync(null);

                await using IDocumentSession querySession = store.IdentitySession();
                Firearm updatedFirearm = Assert.Single(await querySession.Query<Firearm>()
                    .ToListAsync(TestContext.Current.CancellationToken));
                IReadOnlyList<JasperFx.Events.IEvent> events = await querySession.Events.FetchStreamAsync(
                    firearmId,
                    token: TestContext.Current.CancellationToken);

                Assert.Equal(2, events.Count);
                Assert.Equal("Rifle", updatedFirearm.Name);
                Assert.Equal(viewModel.Item.Modified, updatedFirearm.Modified);
                Assert.Equal($"Firearm modified:  {Environment.NewLine}Replaced the sights.",
                    Assert.Single(updatedFirearm.Notes).Content);
                Assert.Equal(updatedFirearm.Modified, updatedFirearm.Notes[0].ModifiedUtc);
                Assert.NotEqual(Guid.Empty, updatedFirearm.CorrelationId);
                Assert.Equal(updatedFirearm.CorrelationId, updatedFirearm.CausationId);
            }
            finally
            {
                await store.DisposeAsync();
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        static DocumentStore CreateStore(string databasePath) => DocumentStore.For(options =>
        {
            options.Connection($"Data Source={databasePath};Pooling=False");
            options.Schema.For<SimpleRangeSession>().UseNumericRevisions();
            options.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
            options.Schema.For<Firearm>()
                .UniqueIndex(firearm => firearm.NameKey)
                .UseNumericRevisions();
            options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
        });

        static void AddSessionWithImage(IDocumentSession session,
                                        Guid rangeSessionId,
                                        string firearmName,
                                        Guid imageId)
        {
            session.Events.StartStream<SimpleRangeSession>(rangeSessionId,
                new SimpleRangeSessionCreatedFromGui(rangeSessionId,
                                                     rangeSessionId,
                                                     rangeSessionId,
                                                     new DateOnly(2026, 12, 13),
                                                     firearmName,
                                                     "Range",
                                                     10,
                                                     null,
                                                     null,
                                                     DateTimeOffset.UtcNow),
                new SimpleRangeSessionImageAdded(rangeSessionId,
                                                 imageId,
                                                 rangeSessionId,
                                                 rangeSessionId,
                                                 "target.jpg",
                                                 "image/jpeg",
                                                 4,
                                                 "hash",
                                                 DateTimeOffset.UtcNow));
        }

        static IImageAssetStore CreateImageAssetStore()
        {
            byte[] imageBytes = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR4nGNgYAAAAAMAASsJTYQAAAAASUVORK5CYII=");
            IImageAssetStore imageAssetStore = Substitute.For<IImageAssetStore>();
            imageAssetStore.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok(imageBytes)));
            return imageAssetStore;
        }

        static EditFirearmViewModel CreateViewModel(string firearmName,
                                                    IDocumentSession session,
                                                    IImageAssetStore imageAssetStore) =>
            new(new FirearmViewModel(new Firearm { Name = firearmName }, 0),
                _ => Substitute.For<IDialogService>(),
                session,
                imageAssetStore,
                Substitute.For<ILogger>());
    }
}