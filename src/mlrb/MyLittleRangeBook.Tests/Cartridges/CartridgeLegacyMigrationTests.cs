using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Tests.Cartridges
{
    public sealed class CartridgeLegacyMigrationTests : IAsyncLifetime
    {
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
        DocumentStore _store = null!;

        public async ValueTask InitializeAsync()
        {
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = _databasePath,
                Pooling = false,
            }.ToString();

            _store = DocumentStore.For(options =>
            {
                options.Connection(connectionString);
                options.Schema.For<Cartridge>()
                    .Metadata(metadata =>
                    {
                        metadata.CreatedAt.Enabled = true;
                        metadata.CreatedAt.MapTo(cartridge => cartridge.Created);
                        metadata.LastModified.MapTo(cartridge => cartridge.Modified);
                    })
                    .Index(cartridge => cartridge.CommonName)
                    .UniqueIndex(cartridge => cartridge.Name)
                    .Identity(cartridge => cartridge.Id)
                    .UseNumericRevisions();
                options.Schema.For<CartridgeCatalogEntry>().Identity(x => x.Id).UseNumericRevisions();
                options.Projections.Snapshot<CartridgeCatalogEntry>(SnapshotLifecycle.Inline);
            });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await _store.DisposeAsync();
            SqliteConnection.ClearAllPools();
            try
            {
                File.Delete(_databasePath);
            }
            catch (IOException)
            {
            }
        }

        [Fact]
        public async Task Migration_preserves_legacy_fields_ids_and_is_repeatable()
        {
            DateTimeOffset created = new(2022, 4, 5, 6, 7, 8, TimeSpan.Zero);
            DateTimeOffset modified = new(2023, 5, 6, 7, 8, 9, TimeSpan.Zero);
            Cartridge populated = new()
            {
                Id = new MlrbId(),
                Name = ".357 Magnum",
                CommonName = "357 Mag",
                ProjectileDiameterMetric = 9.07,
                ProjectileDiameterImperial = 0.357,
                SuitableForRifle = true,
                SuitableForPistol = true,
                IsActive = true,
                Created = created,
                Modified = modified,
            };
            Cartridge partiallyPopulated = new()
            {
                Id = new MlrbId(),
                Name = string.Empty,
                CommonName = null,
                ProjectileDiameterMetric = 0,
                ProjectileDiameterImperial = 0,
                SuitableForRifle = false,
                SuitableForPistol = false,
                IsActive = false,
                Created = created,
                Modified = modified,
            };
            await StoreLegacyCartridgesAsync(populated, partiallyPopulated);
            Cartridge[] persistedLegacyCartridges =
            [
                await LoadLegacyCartridgeAsync(populated.Id),
            await LoadLegacyCartridgeAsync(partiallyPopulated.Id),
        ];

            Result<CartridgeLegacyMigrationResult> firstRun = await MigrateAsync();

            Assert.True(firstRun.IsSuccess, string.Join("; ", firstRun.Errors.Select(error => error.Message)));
            Assert.Equal(2, firstRun.Value.ImportedCount);
            Assert.Equal(0, firstRun.Value.AlreadyMigratedCount);
            foreach (Cartridge legacy in persistedLegacyCartridges)
            {
                await AssertMigrationPreservedAsync(legacy);
            }

            DateTimeOffset correctedUtc = DateTimeOffset.UtcNow;
            await using (IDocumentSession session = _store.LightweightSession())
            {
                Guid correlationId = Guid.CreateVersion7();
                session.Events.Append(
                    populated.Id.ToGuid(),
                    new CartridgeCorrected("Corrected after migration", null, null, [], correlationId, correlationId,
                                           correctedUtc));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            Result<CartridgeLegacyMigrationResult> secondRun = await MigrateAsync();

            Assert.True(secondRun.IsSuccess, string.Join("; ", secondRun.Errors.Select(error => error.Message)));
            Assert.Equal(0, secondRun.Value.ImportedCount);
            Assert.Equal(2, secondRun.Value.AlreadyMigratedCount);
            await AssertInitialEventAndCountAsync(populated.Id, 2);
            await AssertInitialEventAndCountAsync(partiallyPopulated.Id, 1);
            await using IQuerySession query = _store.QuerySession();
            CartridgeCatalogEntry corrected = Assert.Single(await query.Query<CartridgeCatalogEntry>()
                .Where(entry => entry.Id == populated.Id)
                .ToListAsync(TestContext.Current.CancellationToken));
            Assert.Equal("Corrected after migration", corrected.Name);
            Assert.Equal(correctedUtc, corrected.Modified);
        }

        [Fact]
        public async Task Migration_stops_on_an_existing_non_migration_stream_for_a_legacy_id()
        {
            Cartridge legacy = new()
            {
                Id = new MlrbId(),
                Name = "Legacy",
            };
            await StoreLegacyCartridgesAsync(legacy);
            await using (IDocumentSession session = _store.LightweightSession())
            {
                Guid correlationId = Guid.CreateVersion7();
                session.Events.StartStream<CartridgeCatalogEntry>(
                    legacy.Id.ToGuid(),
                    new CartridgeCreated("Already event sourced", null, null, [], correlationId, correlationId,
                                         DateTimeOffset.UtcNow));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            Result<CartridgeLegacyMigrationResult> result = await MigrateAsync();

            Assert.True(result.IsFailed);
            Assert.Contains(result.Errors, error => error.Message.Contains("already has an event stream", StringComparison.Ordinal));
            await using IQuerySession query = _store.QuerySession();
            IReadOnlyList<IEvent> events = await query.Events.FetchStreamAsync(legacy.Id.ToGuid(),
                                                                               token: TestContext.Current.CancellationToken);
            Assert.Single(events);
            Assert.IsType<CartridgeCreated>(Assert.Single(events).Data);
        }

        [Fact]
        public async Task Migration_of_an_empty_legacy_collection_is_a_no_op()
        {
            Result<CartridgeLegacyMigrationResult> result = await MigrateAsync();

            Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(error => error.Message)));
            Assert.Equal(0, result.Value.ImportedCount);
            Assert.Equal(0, result.Value.AlreadyMigratedCount);
        }

        async Task<Result<CartridgeLegacyMigrationResult>> MigrateAsync()
        {
            await using IDocumentSession session = _store.LightweightSession();
            CartridgeLegacyMigrationService migration = new(session, Substitute.For<ILogger>());
            return await migration.MigrateAsync(TestContext.Current.CancellationToken);
        }

        async Task StoreLegacyCartridgesAsync(params Cartridge[] cartridges)
        {
            await using IDocumentSession session = _store.LightweightSession();
            foreach (Cartridge cartridge in cartridges)
            {
                session.Store(cartridge);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        async Task<Cartridge> LoadLegacyCartridgeAsync(MlrbId cartridgeId)
        {
            await using IQuerySession query = _store.QuerySession();
            Cartridge? cartridge = await query.LoadAsync<Cartridge, MlrbId>(cartridgeId,
                                                                            TestContext.Current.CancellationToken);
            Assert.NotNull(cartridge);
            return cartridge;
        }

        async Task AssertMigrationPreservedAsync(Cartridge legacy)
        {
            await using IQuerySession query = _store.QuerySession();
            CartridgeCatalogEntry projection = Assert.Single(await query.Query<CartridgeCatalogEntry>()
                .Where(entry => entry.Id == legacy.Id)
                .ToListAsync(TestContext.Current.CancellationToken));

            Assert.Equal(legacy.Id, projection.Id);
            Assert.Equal(legacy.Name, projection.Name);
            Assert.Equal(legacy.CommonName, projection.CommonName);
            Assert.Equal(legacy.ProjectileDiameterMetric, projection.LegacyProjectileDiameterMetric);
            Assert.Equal(legacy.ProjectileDiameterImperial, projection.LegacyProjectileDiameterImperial);
            Assert.Equal(legacy.SuitableForRifle, projection.LegacySuitableForRifle);
            Assert.Equal(legacy.SuitableForPistol, projection.LegacySuitableForPistol);
            Assert.Equal(legacy.IsActive, projection.IsActive);
            Assert.Equal(legacy.Created, projection.Created);
            Assert.Equal(legacy.Modified, projection.Modified);
            Assert.True(projection.IsUserCreated);
            Assert.Equal(legacy.SuitableForPistol, projection.UseTags.Contains(CartridgeUseType.Handgun));
            Assert.Equal(legacy.SuitableForRifle, projection.UseTags.Contains(CartridgeUseType.Rifle));

            Cartridge? storedLegacy = await query.LoadAsync<Cartridge, MlrbId>(legacy.Id,
                                                                               TestContext.Current.CancellationToken);
            Assert.NotNull(storedLegacy);
            Assert.Equal(legacy.Name, storedLegacy.Name);
            Assert.Equal(legacy.ProjectileDiameterMetric, storedLegacy.ProjectileDiameterMetric);
            Assert.Equal(legacy.ProjectileDiameterImperial, storedLegacy.ProjectileDiameterImperial);
        }

        async Task AssertInitialEventAndCountAsync(MlrbId cartridgeId, int expectedCount)
        {
            await using IQuerySession query = _store.QuerySession();
            IReadOnlyList<IEvent> events = await query.Events.FetchStreamAsync(
                cartridgeId.ToGuid(),
                token: TestContext.Current.CancellationToken);

            Assert.Equal(expectedCount, events.Count);
            Assert.IsType<CartridgeImportedFromLegacy>(events[0].Data);
        }
    }
}