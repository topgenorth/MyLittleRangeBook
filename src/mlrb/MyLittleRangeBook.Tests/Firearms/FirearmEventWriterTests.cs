using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;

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
            await SqliteTestDatabase.DeleteAsync(_databasePath);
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

        [Fact]
        public async Task UpdateDetailsAsync_UpdatesSeveralFirearmsWhoseSnapshotsPredateNameKey()
        {
            MlrbId cartridgeId = new(Guid.CreateVersion7());
            ICartridgeCatalogService catalog = CreateCatalog(new CartridgeCatalogItem(
                cartridgeId, ".22 LR", null, [], [], [], null, 0, 0, false, true, true));
            Guid[] firearmIds = [Guid.CreateVersion7(), Guid.CreateVersion7()];
            string[] names = ["Armalite M15A4", "CZ-457"];
            await using (IDocumentSession seedSession = _store.IdentitySession())
            {
                for (int i = 0; i < firearmIds.Length; i++)
                {
                    seedSession.Events.StartStream<Firearm>(firearmIds[i],
                        new FirearmCreated(names[i], DateTimeOffset.UtcNow));
                }

                await seedSession.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            // Snapshots written before NameKey was added to the aggregate don't have the property at all.
            await using (SqliteConnection connection = new($"Data Source={_databasePath};Pooling=False"))
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "UPDATE fi_doc_firearm SET data = json_remove(data, '$.nameKey');";
                Assert.Equal(2, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
            }

            foreach (Guid firearmId in firearmIds)
            {
                await using IDocumentSession session = _store.IdentitySession();
                FirearmEventWriter writer = new(session, catalog, Substitute.For<ILogger>());
                Result<DateTimeOffset> result = await writer.UpdateDetailsAsync(
                    firearmId, cartridgeId, FirearmType.Rifle,
                    cancellationToken: TestContext.Current.CancellationToken);
                Assert.True(result.IsSuccess, string.Join(Environment.NewLine, result.Errors));
            }

            // Querying by NameKey reads the stored JSON, so this proves the key was persisted.
            await using IQuerySession query = _store.QuerySession();
            Firearm firearm = Assert.Single(await query.Query<Firearm>()
                .Where(x => x.NameKey == "cz-457")
                .ToListAsync(TestContext.Current.CancellationToken));
            Assert.Equal(firearmIds[1], firearm.Id);
            Assert.Equal(cartridgeId, firearm.CartridgeId);
        }

        [Fact]
        public async Task DeactivateThenActivate_RecordsTheEventsAndNotes()
        {
            Guid firearmId = await SeedAsync("Glock 19");

            Result<FirearmStatusChange> deactivated = await WithWriterAsync(writer =>
                writer.DeactivateAsync(" GLOCK 19 ", " Sold to a friend ", TestContext.Current.CancellationToken));

            deactivated.Value.Changed.ShouldBeTrue();
            deactivated.Value.FirearmName.ShouldBe("Glock 19");
            Firearm firearm = await LoadAsync("glock 19");
            firearm.Status.ShouldBe(FirearmStatus.Inactive);
            firearm.IsActive.ShouldBeFalse();
            firearm.Modified.ShouldBe(deactivated.Value.ModifiedUtc);
            firearm.Notes.Select(note => note.Content).ShouldBe(["Sold to a friend"]);

            (await WithWriterAsync(writer => writer.ActivateAsync(
                "Glock 19", cancellationToken: TestContext.Current.CancellationToken))).Value.Changed.ShouldBeTrue();

            firearm = await LoadAsync("glock 19");
            firearm.Status.ShouldBe(FirearmStatus.Active);
            firearm.Notes.Count.ShouldBe(1);
            (await EventsAsync(firearmId)).Select(e => e.Data.GetType())
                .ShouldBe([typeof(FirearmCreated), typeof(FirearmDeactivated), typeof(FirearmActivated)]);
        }

        [Fact]
        public async Task ActivateAsync_WhenAlreadyActive_SucceedsWithoutAnEvent()
        {
            Guid firearmId = await SeedAsync("Rifle");

            Result<FirearmStatusChange> result = await WithWriterAsync(writer =>
                writer.ActivateAsync("Rifle", "A note", TestContext.Current.CancellationToken));

            result.Value.Changed.ShouldBeFalse();
            (await EventsAsync(firearmId)).Count.ShouldBe(1);
        }

        [Theory]
        [InlineData("Unknown", "Firearm 'Unknown' was not found.")]
        [InlineData(" ", "A firearm name is required.")]
        [InlineData(null, "A firearm name is required.")]
        public async Task DeactivateAsync_RejectsNamesThatAreNotAFirearm(string? firearmName, string expected)
        {
            Result<FirearmStatusChange> result = await WithWriterAsync(writer => writer.DeactivateAsync(
                firearmName, cancellationToken: TestContext.Current.CancellationToken));

            result.Errors.ShouldHaveSingleItem().Message.ShouldBe(expected);
        }

        [Fact]
        public async Task DeactivateAsync_PropagatesCancellation() =>
            await Should.ThrowAsync<OperationCanceledException>(() => WithWriterAsync(writer =>
                writer.DeactivateAsync("Rifle", cancellationToken: new CancellationToken(true))));

        [Fact]
        public async Task AnInactiveFirearm_CanStillBeChanged()
        {
            Guid firearmId = await SeedAsync("Rifle", inactive: true);

            Result<DateTimeOffset> result = await WithWriterAsync(writer => writer.UpdateDetailsAsync(
                firearmId, CartridgeId, FirearmType.Shotgun, "Found the receipt",
                TestContext.Current.CancellationToken));

            result.IsSuccess.ShouldBeTrue();
            Firearm firearm = await LoadAsync("rifle");
            firearm.Type.ShouldBe(FirearmType.Shotgun);
            firearm.Status.ShouldBe(FirearmStatus.Inactive);
        }

        [Fact]
        public async Task CreateAsync_WithTheNameOfAnInactiveFirearm_SuggestsReactivatingIt()
        {
            await SeedAsync("Rifle", inactive: true);

            Result<Guid> result = await WithWriterAsync(writer => writer.CreateAsync(
                "rifle", CartridgeId, FirearmType.Rifle, TestContext.Current.CancellationToken));

            result.Errors.ShouldHaveSingleItem().Message.ShouldContain("inactive");
        }

        [Fact]
        public async Task ASnapshotWithoutAStatus_IsActiveAndCanBeDeactivated()
        {
            await SeedAsync("Rifle");
            await using (SqliteConnection connection = new($"Data Source={_databasePath};Pooling=False"))
            {
                await connection.OpenAsync(TestContext.Current.CancellationToken);
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText =
                    "UPDATE fi_doc_firearm SET data = json_remove(data, '$.status') WHERE json_type(data, '$.status') IS NOT NULL;";
                (await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ShouldBe(1);
            }

            (await CountAsync(active: true)).ShouldBe(1);
            await WithWriterAsync(writer => writer.DeactivateAsync(
                "Rifle", cancellationToken: TestContext.Current.CancellationToken));

            (await CountAsync(active: true)).ShouldBe(0);
            (await CountAsync(active: false)).ShouldBe(1);
        }

        [Fact]
        public async Task ARangeSessionForAnInactiveFirearm_IsAcceptedWithoutReactivatingIt()
        {
            await SeedAsync("Rifle", inactive: true);
            await using IDocumentSession session = _store.IdentitySession();
            Guid id = Guid.CreateVersion7();

            Result result = await new RangeSessionEventWriter(session, Substitute.For<ILogger>()).CreateAsync(
                new SimpleRangeSessionCreatedFromGui(id, id, id, new DateOnly(2026, 12, 13), "Rifle", "", 10, null,
                                                     null, DateTimeOffset.UtcNow),
                TestContext.Current.CancellationToken);

            result.IsSuccess.ShouldBeTrue();
            (await LoadAsync("rifle")).Status.ShouldBe(FirearmStatus.Inactive);
        }

        static readonly MlrbId CartridgeId = new(Guid.CreateVersion7());

        async Task<Guid> SeedAsync(string name, bool inactive = false)
        {
            Guid id = Guid.CreateVersion7();
            await using IDocumentSession session = _store.IdentitySession();
            session.Events.StartStream<Firearm>(id, new FirearmCreated(name, DateTimeOffset.UtcNow));
            if (inactive)
            {
                session.Events.Append(id, new FirearmDeactivated(name, DateTimeOffset.UtcNow));
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            return id;
        }

        async Task<T> WithWriterAsync<T>(Func<FirearmEventWriter, Task<T>> action)
        {
            await using IDocumentSession session = _store.IdentitySession();
            return await action(new FirearmEventWriter(session, CreateCatalog(new CartridgeCatalogItem(
                CartridgeId, ".22 LR", null, [], [], [], null, 0, 0, false, true, true)), Substitute.For<ILogger>()));
        }

        async Task<Firearm> LoadAsync(string nameKey)
        {
            await using IQuerySession query = _store.QuerySession();
            return (await query.Query<Firearm>().Where(x => x.NameKey == nameKey)
                .ToListAsync(TestContext.Current.CancellationToken)).ShouldHaveSingleItem();
        }

        async Task<int> CountAsync(bool active)
        {
            await using IQuerySession query = _store.QuerySession();
            IQueryable<Firearm> firearms = active
                ? query.Query<Firearm>().Where(x => x.IsActive)
                : query.Query<Firearm>().Where(x => !x.IsActive);
            return (await firearms.ToListAsync(TestContext.Current.CancellationToken)).Count;
        }

        async Task<IReadOnlyList<IEvent>> EventsAsync(Guid firearmId)
        {
            await using IQuerySession query = _store.QuerySession();
            return await query.Events.FetchStreamAsync(firearmId, token: TestContext.Current.CancellationToken);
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