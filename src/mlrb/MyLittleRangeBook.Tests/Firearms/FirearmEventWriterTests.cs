using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Tests.Firearms
{
    public sealed class FirearmEventWriterTests : IAsyncLifetime
    {
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
        DocumentStore _store = null!;

        public async ValueTask InitializeAsync()
        {
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = _databasePath,
                Pooling = false
            }.ToString();
            _store = DocumentStore.For(options =>
            {
                options.Connection(connectionString);
                options.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
            });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await _store.DisposeAsync();
            SqliteConnection.ClearAllPools();
            if (File.Exists(_databasePath))
            {
                File.Delete(_databasePath);
            }
        }

        [Fact]
        public async Task CreateAsync_PersistsCartridgeAndTypeInTheCreationEventAndSnapshot()
        {
            MlrbId cartridgeId = new(Guid.CreateVersion7());
            ICartridgeCatalogService catalog = CreateCatalog(new CartridgeCatalogItem(
                cartridgeId, "9mm Luger", null, [], [], [], null, 0, 0, false, true, true));
            await using IDocumentSession session = _store.IdentitySession();
            FirearmEventWriter writer = new(session, catalog, Substitute.For<ILogger>());

            Result<Guid> result = await writer.CreateAsync("  Glock 19  ", cartridgeId, FirearmType.Pistol,
                TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccess, string.Join(Environment.NewLine, result.Errors));
            await using IQuerySession query = _store.QuerySession();
            Firearm firearm = Assert.Single(await query.Query<Firearm>().ToListAsync(TestContext.Current.CancellationToken));
            Assert.Equal("Glock 19", firearm.Name);
            Assert.Equal(cartridgeId, firearm.CartridgeId);
            Assert.Equal(FirearmType.Pistol, firearm.Type);
            IReadOnlyList<IEvent> events = await query.Events.FetchStreamAsync(result.Value,
                token: TestContext.Current.CancellationToken);
            FirearmCreated created = Assert.IsType<FirearmCreated>(Assert.Single(events).Data);
            Assert.Equal(cartridgeId, created.CartridgeId);
            Assert.Equal(FirearmType.Pistol, created.Type);
        }

        [Fact]
        public async Task CreateAsync_RejectsRetiredCartridges()
        {
            MlrbId cartridgeId = new(Guid.CreateVersion7());
            ICartridgeCatalogService catalog = CreateCatalog(new CartridgeCatalogItem(
                cartridgeId, "Retired cartridge", null, [], [], [], null, 0, 0, false, true, false));
            await using IDocumentSession session = _store.IdentitySession();
            FirearmEventWriter writer = new(session, catalog, Substitute.For<ILogger>());

            Result<Guid> result = await writer.CreateAsync("Rifle", cartridgeId, FirearmType.Rifle,
                TestContext.Current.CancellationToken);

            Assert.True(result.IsFailed);
            await using IQuerySession query = _store.QuerySession();
            Assert.Empty(await query.Query<Firearm>().ToListAsync(TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task UpdateDetailsAsync_AppendsAnEventAndReturnsItsPersistedTimestamp()
        {
            MlrbId originalCartridgeId = new(Guid.CreateVersion7());
            MlrbId newCartridgeId = new(Guid.CreateVersion7());
            ICartridgeCatalogService catalog = CreateCatalog(
                new CartridgeCatalogItem(originalCartridgeId, "Old cartridge", null, [], [], [], null, 0, 0,
                    false, true, true),
                new CartridgeCatalogItem(newCartridgeId, "New cartridge", null, [], [], [], null, 0, 0,
                    false, true, true));
            Guid firearmId = Guid.CreateVersion7();
            await using (IDocumentSession seedSession = _store.IdentitySession())
            {
                seedSession.Events.StartStream<Firearm>(firearmId,
                    new FirearmCreated("Rifle", DateTimeOffset.UtcNow, Guid.CreateVersion7(),
                        originalCartridgeId, FirearmType.Rifle));
                await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using IDocumentSession session = _store.IdentitySession();
            FirearmEventWriter writer = new(session, catalog, Substitute.For<ILogger>());
            Result<DateTimeOffset> result = await writer.UpdateDetailsAsync(
                firearmId, newCartridgeId, FirearmType.Shotgun, "Changed configuration",
                TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccess, string.Join(Environment.NewLine, result.Errors));
            await using IQuerySession query = _store.QuerySession();
            Firearm firearm = Assert.Single(await query.Query<Firearm>().ToListAsync(TestContext.Current.CancellationToken));
            Assert.Equal(newCartridgeId, firearm.CartridgeId);
            Assert.Equal(FirearmType.Shotgun, firearm.Type);
            Assert.Equal(result.Value, firearm.Modified);
            IReadOnlyList<IEvent> events = await query.Events.FetchStreamAsync(firearmId,
                token: TestContext.Current.CancellationToken);
            Assert.Equal(3, events.Count);
            Assert.IsType<FirearmDetailsChanged>(events[1].Data);
            Assert.IsType<FirearmModified>(events[2].Data);
        }

        static ICartridgeCatalogService CreateCatalog(params CartridgeCatalogItem[] cartridges)
        {
            ICartridgeCatalogService service = Substitute.For<ICartridgeCatalogService>();
            service.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>(cartridges)));
            return service;
        }
    }
}