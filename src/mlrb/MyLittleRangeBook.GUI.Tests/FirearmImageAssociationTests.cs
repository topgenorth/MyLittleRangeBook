using System.Security.Cryptography;
using FluentResults;
using Fisher;
using Fisher.Linq;
using Avalonia.Headless.XUnit;
using JasperFx.Events.Projections;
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
    [CollectionDefinition("Firearm image association", DisableParallelization = true)]
    public sealed class FirearmImageAssociationCollection
    {
    }

    [Collection("Firearm image association")]
    public sealed class FirearmImageAssociationTests : TestBase
    {
        [AvaloniaFact]
        public async Task InitialLoad_DoesNotShowImagesFromHistoricalSessionsUsingFirearmName()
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

                await imageAssetStore.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
                Assert.Empty(viewModel.Images);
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

        [AvaloniaFact]
        public async Task InitialLoad_DoesNotAssociateSessionImagesWithCurrentFirearm()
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
                await imageAssetStore.DidNotReceive().GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
                Assert.Empty(previousFirearm.Images);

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
                Assert.Empty(newFirearm.Images);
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

        [AvaloniaFact]
        public async Task InitialLoad_LoadsImagesFromSelectedFirearmStreamOnly()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.CreateVersion7():N}.db");
            DocumentStore store = CreateStore(databasePath);

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);

                Guid firearmId = Guid.CreateVersion7();
                Guid otherFirearmId = Guid.CreateVersion7();
                Guid firearmImageId = Guid.CreateVersion7();
                Guid otherFirearmImageId = Guid.CreateVersion7();
                DateTimeOffset now = DateTimeOffset.UtcNow;
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    AddSessionWithImage(seedSession, Guid.CreateVersion7(), "Rifle", Guid.CreateVersion7());
                    seedSession.Events.StartStream<Firearm>(firearmId,
                        new FirearmCreated("Rifle", now),
                        new FirearmImageAddedToFirearm("Rifle", firearmImageId, Guid.CreateVersion7(),
                            Guid.CreateVersion7(), "rifle.jpg", "image/jpeg", 4, "hash", now));
                    seedSession.Events.StartStream<Firearm>(otherFirearmId,
                        new FirearmCreated("Shotgun", now),
                        new FirearmImageAddedToFirearm("Shotgun", otherFirearmImageId, Guid.CreateVersion7(),
                            Guid.CreateVersion7(), "shotgun.jpg", "image/jpeg", 4, "hash", now));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                IImageAssetStore imageAssetStore = CreateImageAssetStore();
                await using IDocumentSession editSession = store.IdentitySession();
                Firearm firearm = Assert.Single(await editSession.Query<Firearm>()
                    .Where(item => item.Id == firearmId)
                    .ToListAsync(TestContext.Current.CancellationToken));
                EditFirearmViewModel viewModel = new(new FirearmViewModel(firearm, 0),
                    _ => Substitute.For<IDialogService>(),
                    editSession,
                    imageAssetStore,
                    Substitute.For<IFirearmEventWriter>(),
                    CreateCartridgeCatalogService(),
                    Substitute.For<ILogger>());
                await viewModel.InitialLoadTask;

                FirearmImageViewModel image = Assert.Single(viewModel.Images);
                Assert.Equal(firearmImageId, image.ImageId);
                Assert.Equal("image/jpeg", image.MediaType);
                Assert.Equal(4, image.ByteLength);
                Assert.Equal("4 B", image.FormattedSize);
                await imageAssetStore.Received(1).GetAsync(firearmImageId, Arg.Any<CancellationToken>());
                await imageAssetStore.DidNotReceive().GetAsync(otherFirearmImageId, Arg.Any<CancellationToken>());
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

        [AvaloniaFact]
        public async Task AddImageAsync_AppendsFirearmImageEventAndStoresTheAsset()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.CreateVersion7():N}.db");
            string connectionString = $"Data Source={databasePath};Pooling=False";
            DocumentStore store = CreateStore(databasePath);
            Guid firearmId = Guid.CreateVersion7();
            byte[] imageBytes = [1, 2, 3, 4];

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.OpenAsync(TestContext.Current.CancellationToken);
                    await using SqliteCommand createMediaAssetsTable = connection.CreateCommand();
                    createMediaAssetsTable.CommandText =
                        "CREATE TABLE media_assets (image_id TEXT PRIMARY KEY NOT NULL, image_data BLOB NOT NULL);";
                    await createMediaAssetsTable.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
                }

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Events.StartStream<Firearm>(firearmId,
                        new FirearmCreated("Rifle", DateTimeOffset.UtcNow));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                await using IDocumentSession session = store.IdentitySession();
                FirearmEventWriter writer = new(session,
                    CreateCartridgeCatalogService(),
                    Substitute.For<ILogger>());
                Result<FirearmImageAddedToFirearm> result = await writer.AddImageAsync(
                    firearmId,
                    "C:\\private\\rifle.png",
                    "image/png",
                    imageBytes,
                    TestContext.Current.CancellationToken);

                Assert.True(result.IsSuccess, string.Join(Environment.NewLine, result.Errors));
                Assert.Equal("rifle.png", result.Value.OriginalFileName);
                Assert.Equal(imageBytes.LongLength, result.Value.ByteLength);
                Assert.Equal(Convert.ToHexString(SHA256.HashData(imageBytes)), result.Value.ContentHash);

                await using (IDocumentSession querySession = store.IdentitySession())
                {
                    Firearm firearm = Assert.Single(await querySession.Query<Firearm>()
                        .ToListAsync(TestContext.Current.CancellationToken));
                    Assert.Equal(result.Value.ImageId, Assert.Single(firearm.Images).ImageId);
                    IReadOnlyList<JasperFx.Events.IEvent> events = await querySession.Events.FetchStreamAsync(
                        firearmId,
                        token: TestContext.Current.CancellationToken);
                    Assert.Equal(2, events.Count);
                }

                await using SqliteConnection verifyConnection = new(connectionString);
                await verifyConnection.OpenAsync(TestContext.Current.CancellationToken);
                await using SqliteCommand getImage = verifyConnection.CreateCommand();
                getImage.CommandText = "SELECT image_data FROM media_assets WHERE image_id = $imageId;";
                getImage.Parameters.AddWithValue("$imageId", result.Value.ImageId.ToString("D"));
                byte[] storedImageBytes = (byte[])(await getImage.ExecuteScalarAsync(
                    TestContext.Current.CancellationToken))!;
                Assert.Equal(imageBytes, storedImageBytes);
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

        [AvaloniaFact]
        public async Task SaveCommand_CreatesFirearmWithSelectedCartridgeAndType()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-gui-{Guid.CreateVersion7():N}.db");
            DocumentStore store = CreateStore(databasePath);
            MlrbId cartridgeId = new(Guid.CreateVersion7());
            CartridgeCatalogItem cartridge = new(cartridgeId, "9mm Luger", null, [], [],
                [CartridgeUseType.Handgun], null, 0, 0,
                false, true, true);
            ICartridgeCatalogService cartridgeService = CreateCartridgeCatalogService(cartridge);

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                await using IDocumentSession session = store.IdentitySession();
                EditFirearmViewModel viewModel = new(new FirearmViewModel(),
                    _ => Substitute.For<IDialogService>(),
                    session,
                    CreateImageAssetStore(),
                    new FirearmEventWriter(session, cartridgeService, Substitute.For<ILogger>()),
                    cartridgeService,
                    Substitute.For<ILogger>());
                await viewModel.InitialLoadTask;
                viewModel.Item.Name = "Glock 19";
                viewModel.SelectedCartridge = cartridge;
                viewModel.SelectedType = FirearmType.Pistol;

                await viewModel.SaveCommand.ExecuteAsync(null);

                Assert.NotEqual(Guid.Empty, viewModel.Item.Id);
                await using IQuerySession query = store.QuerySession();
                Firearm firearm = Assert.Single(await query.Query<Firearm>()
                    .ToListAsync(TestContext.Current.CancellationToken));
                Assert.Equal(viewModel.Item.Id, firearm.Id);
                Assert.Equal("Glock 19", firearm.Name);
                Assert.Equal(cartridgeId, firearm.CartridgeId);
                Assert.Equal(FirearmType.Pistol, firearm.Type);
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

        [AvaloniaFact]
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
                    MlrbId cartridgeId = new(Guid.CreateVersion7());
                    seedSession.Events.StartStream<Firearm>(firearmId,
                        new FirearmCreated("Rifle",
                                           DateTimeOffset.UtcNow,
                                           Guid.CreateVersion7(),
                                           cartridgeId,
                                           FirearmType.Rifle));
                    await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);

                    MlrbId updatedCartridgeId = new(Guid.CreateVersion7());
                    CartridgeCatalogItem updatedCartridge = new(updatedCartridgeId, "12 Gauge", null, [], [],
                        [CartridgeUseType.Shotgun],
                        null, 0, 0, false, true, true);
                    ICartridgeCatalogService cartridgeService = CreateCartridgeCatalogService(
                        new CartridgeCatalogItem(cartridgeId, ".223 Remington", null, [], [],
                            [CartridgeUseType.Rifle], null, 0, 0,
                            false, true, true),
                        updatedCartridge);
                    IImageAssetStore imageAssetStore = CreateImageAssetStore();
                    await using IDocumentSession editSession = store.IdentitySession();
                    Firearm firearm = Assert.Single(await editSession.Query<Firearm>()
                        .ToListAsync(TestContext.Current.CancellationToken));
                    EditFirearmViewModel viewModel = new(new FirearmViewModel(firearm, 0),
                        _ => Substitute.For<IDialogService>(),
                        editSession,
                        imageAssetStore,
                        new FirearmEventWriter(editSession, cartridgeService, Substitute.For<ILogger>()),
                        cartridgeService,
                        Substitute.For<ILogger>());
                    await viewModel.InitialLoadTask;
                    viewModel.ModificationDescription = "Replaced the sights.";
                    viewModel.SelectedCartridge = updatedCartridge;
                    viewModel.SelectedType = FirearmType.Shotgun;

                    await viewModel.SaveCommand.ExecuteAsync(null);

                    await using IDocumentSession querySession = store.IdentitySession();
                    Firearm updatedFirearm = Assert.Single(await querySession.Query<Firearm>()
                        .ToListAsync(TestContext.Current.CancellationToken));
                    IReadOnlyList<JasperFx.Events.IEvent> events = await querySession.Events.FetchStreamAsync(
                        firearmId,
                        token: TestContext.Current.CancellationToken);

                    Assert.Equal(3, events.Count);
                    Assert.IsType<FirearmDetailsChanged>(events[1].Data);
                    Assert.IsType<FirearmModified>(events[2].Data);
                    Assert.Equal("Rifle", updatedFirearm.Name);
                    Assert.Equal(updatedCartridgeId, updatedFirearm.CartridgeId);
                    Assert.Equal(FirearmType.Shotgun, updatedFirearm.Type);
                    Assert.Equal(viewModel.Item.Modified, updatedFirearm.Modified);
                    Assert.Equal($"Firearm modified:  {Environment.NewLine}Replaced the sights.",
                        Assert.Single(updatedFirearm.Notes).Content);
                    Assert.Equal(updatedFirearm.Modified, updatedFirearm.Notes[0].ModifiedUtc);
                    Assert.NotEqual(Guid.Empty, updatedFirearm.CorrelationId);
                    Assert.Equal(updatedFirearm.CorrelationId, updatedFirearm.CausationId);
                }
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

        static ICartridgeCatalogService CreateCartridgeCatalogService(params CartridgeCatalogItem[] cartridges)
        {
            ICartridgeCatalogService service = Substitute.For<ICartridgeCatalogService>();
            service.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>(cartridges)));
            return service;
        }

        static EditFirearmViewModel CreateViewModel(string firearmName,
                                                    IDocumentSession session,
                                                    IImageAssetStore imageAssetStore) =>
            new(new FirearmViewModel(new Firearm { Name = firearmName }, 0),
                _ => Substitute.For<IDialogService>(),
                session,
                imageAssetStore,
                Substitute.For<IFirearmEventWriter>(),
                CreateCartridgeCatalogService(),
                Substitute.For<ILogger>());
    }
}