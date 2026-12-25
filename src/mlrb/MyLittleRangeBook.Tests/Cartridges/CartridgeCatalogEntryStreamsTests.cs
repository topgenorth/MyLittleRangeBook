using Fisher;
using Fisher.Linq;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Tests.Cartridges
{
    public sealed class CartridgeCatalogEntryStreamsTests : IAsyncLifetime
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
        public async Task Events_replay_custom_cartridge_changes_aliases_and_lifecycle()
        {
            MlrbId cartridgeId = new();
            Guid streamId = cartridgeId.ToGuid();
            Guid correlationId = Guid.CreateVersion7();
            Guid causationId = Guid.CreateVersion7();
            DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
            CartridgeAlias alias = new()
            {
                Name = ".357 S&W Magnum",
                Kind = CartridgeAliasKind.User,
            };

            await using (IDocumentSession session = _store.LightweightSession())
            {
                session.Events.StartStream<CartridgeCatalogEntry>(
                    streamId,
                    new CartridgeCreated(
                        ".357 Mag.",
                        "Three-fifty-seven Magnum",
                        new CartridgeProjectileDiameter { Value = 0.357m, Unit = CartridgeDiameterUnit.Inch },
                        [CartridgeUseType.Handgun, CartridgeUseType.Rifle],
                        correlationId,
                        causationId,
                        occurredUtc));
                session.Events.Append(streamId, new CartridgeAliasAdded(alias, correlationId, causationId, occurredUtc));
                session.Events.Append(
                    streamId,
                    new CartridgeCorrected(
                        ".357 Magnum",
                        "Three-fifty-seven Magnum",
                        new CartridgeProjectileDiameter { Value = 9.07m, Unit = CartridgeDiameterUnit.Millimeter },
                        [CartridgeUseType.Handgun, CartridgeUseType.Rifle],
                        correlationId,
                        causationId,
                        occurredUtc.AddMinutes(1)));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            CartridgeCatalogEntry created = await FindCartridgeAsync(cartridgeId);
            Assert.Equal(cartridgeId, created.Id);
            Assert.Equal(".357 Magnum", created.Name);
            Assert.Equal(9.07m, created.ProjectileDiameter?.Value);
            Assert.Equal(CartridgeUseType.Rifle, created.UseTags[1]);
            Assert.Equal(alias, Assert.Single(created.UserAliases));
            Assert.True(created.IsUserCreated);
            Assert.Equal(correlationId, created.CorrelationId);
            Assert.Equal(causationId, created.CausationId);
            Assert.Equal(occurredUtc.AddMinutes(1), created.Modified);

            await using (IDocumentSession session = _store.LightweightSession())
            {
                session.Events.Append(streamId, new CartridgeAliasRemoved(alias, correlationId, causationId,
                                                                               occurredUtc.AddMinutes(2)));
                session.Events.Append(streamId, new CartridgeRetired(correlationId, causationId,
                                                                         occurredUtc.AddMinutes(3)));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            CartridgeCatalogEntry retired = await FindCartridgeAsync(cartridgeId);
            Assert.False(retired.IsActive);
            Assert.Empty(retired.UserAliases);

            await using (IDocumentSession session = _store.LightweightSession())
            {
                session.Events.Append(streamId, new CartridgeRestored(correlationId, causationId,
                                                                          occurredUtc.AddMinutes(4)));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            CartridgeCatalogEntry restored = await FindCartridgeAsync(cartridgeId);
            Assert.True(restored.IsActive);
            Assert.Equal(occurredUtc.AddMinutes(4), restored.Modified);
        }

        [Fact]
        public async Task Alias_event_creates_an_overlay_for_a_bundled_identity_without_customizing_official_data()
        {
            MlrbId bundledCartridgeId = new();
            Guid streamId = bundledCartridgeId.ToGuid();
            Guid correlationId = Guid.CreateVersion7();
            Guid causationId = Guid.CreateVersion7();
            CartridgeAlias alias = new()
            {
                Name = "local search name",
                Kind = CartridgeAliasKind.User,
            };

            await using (IDocumentSession session = _store.LightweightSession())
            {
                session.Events.StartStream<CartridgeCatalogEntry>(
                    streamId,
                    new CartridgeAliasAdded(alias, correlationId, causationId, DateTimeOffset.UtcNow));
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            CartridgeCatalogEntry overlay = await FindCartridgeAsync(bundledCartridgeId);
            Assert.Equal(bundledCartridgeId, overlay.Id);
            Assert.False(overlay.IsUserCreated);
            Assert.Null(overlay.Name);
            Assert.True(overlay.IsActive);
            Assert.Equal(alias, Assert.Single(overlay.UserAliases));
            Assert.Equal(correlationId, overlay.CorrelationId);
            Assert.Equal(causationId, overlay.CausationId);
        }

        async Task<CartridgeCatalogEntry> FindCartridgeAsync(MlrbId id)
        {
            await using IQuerySession query = _store.QuerySession();
            return (await query.Query<CartridgeCatalogEntry>()
                               .Where(entry => entry.Id == id)
                               .ToListAsync(TestContext.Current.CancellationToken))
                .Single();
        }
    }
}