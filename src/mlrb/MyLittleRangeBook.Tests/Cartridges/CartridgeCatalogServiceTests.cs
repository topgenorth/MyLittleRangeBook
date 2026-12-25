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
    public sealed class CartridgeCatalogServiceTests : IAsyncLifetime
    {
        static readonly MlrbId BundledCartridgeId = new(Guid.Parse("0193a2aa-2250-7000-8000-000000000001"));
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
        readonly CartridgeReferenceCatalog _referenceCatalog = new()
        {
            Version = 1,
            Entries =
            [
                new CartridgeReferenceEntry
            {
                Id = BundledCartridgeId,
                Sources =
                [
                    new CartridgeSourceDesignation
                    {
                        Source = CartridgeReferenceSource.Saami,
                        Designation = ".357 Mag.",
                        FullName = ".357 Magnum",
                        Revision = "SAAMI-2025",
                        SourceUrl = "https://saami.org/technical-information/ansi-saami-standards",
                        Status = CartridgeSourceStatus.Current,
                        TechnicalClass = "Centerfire Pistol and Revolver",
                        ProjectileDiameter = new CartridgeProjectileDiameter
                        {
                            Value = 0.357m,
                            Unit = CartridgeDiameterUnit.Inch,
                        },
                    },
                ],
                Aliases =
                [
                    new CartridgeAlias
                    {
                        Name = ".357 S&W Magnum",
                        Kind = CartridgeAliasKind.Historical,
                        Source = CartridgeReferenceSource.Saami,
                        SourceRevision = "SAAMI-2018",
                    },
                ],
                UseTags = [CartridgeUseType.Handgun, CartridgeUseType.Rifle],
            },
        ],
        };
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
                options.Schema.For<Cartridge>().Identity(x => x.Id).UseNumericRevisions();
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
        public async Task Bundled_entries_remain_immutable_while_aliases_are_added_and_removed_by_events()
        {
            await using IDocumentSession session = _store.LightweightSession();
            await using IQuerySession query = _store.QuerySession();
            CartridgeCatalogService service = CreateService(session, query);

            Result result = await service.AddAliasAsync(BundledCartridgeId, " local   search name ",
                                                         TestContext.Current.CancellationToken);

            Assert.True(result.IsSuccess, string.Join("; ", result.Errors.Select(error => error.Message)));
            CartridgeCatalogItem item = Assert.Single((await service.GetAllAsync(
                                                            cancellationToken: TestContext.Current.CancellationToken)).Value);
            Assert.Equal(".357 Magnum", item.Name);
            Assert.True(item.IsBundled);
            Assert.False(item.IsUserCreated);
            Assert.Contains(item.Aliases, alias => alias.Name == "local   search name" && alias.Kind == CartridgeAliasKind.User);
            Assert.Equal("SAAMI-2025", Assert.Single(item.Sources).Revision);
            Assert.Equal(0.357m, Assert.Single(item.Sources).ProjectileDiameter?.Value);

            Result correction = await service.CorrectCustomAsync(BundledCartridgeId, "changed official name", null,
                                                                   null, null, [], false,
                                                                   false, false,
                                                                   TestContext.Current.CancellationToken);
            Result retirement = await service.RetireAsync(BundledCartridgeId, TestContext.Current.CancellationToken);

            Assert.True(correction.IsFailed);
            Assert.True(retirement.IsFailed);
            Assert.True((await service.RemoveAliasAsync(BundledCartridgeId, "local search name",
                                                         TestContext.Current.CancellationToken)).IsSuccess);
            IReadOnlyList<IEvent> events = await query.Events.FetchStreamAsync(
                BundledCartridgeId.ToGuid(),
                token: TestContext.Current.CancellationToken);
            Assert.Equal(2, events.Count);
            Assert.IsType<CartridgeAliasAdded>(events[0].Data);
            Assert.IsType<CartridgeAliasRemoved>(events[1].Data);
            CartridgeCatalogItem unchanged = Assert.Single((await service.GetAllAsync(
                                                                cancellationToken: TestContext.Current.CancellationToken)).Value);
            Assert.Equal(".357 Magnum", unchanged.Name);
            Assert.DoesNotContain(unchanged.Aliases, alias => alias.Kind == CartridgeAliasKind.User);
        }

        [Fact]
        public async Task Custom_entries_support_correction_retirement_and_restoration_through_events()
        {
            await using IDocumentSession session = _store.LightweightSession();
            await using IQuerySession query = _store.QuerySession();
            CartridgeCatalogService service = CreateService(session, query);

            Result<MlrbId> added = await service.AddCustomAsync(" 6.5 Widget ", "Widget", 6.5m,
                                                               CartridgeDiameterUnit.Millimeter,
                                                               [CartridgeUseType.Rifle], false,
                                                               TestContext.Current.CancellationToken);
            Assert.True(added.IsSuccess, string.Join("; ", added.Errors.Select(error => error.Message)));
            MlrbId id = added.Value;

            Result nameOnlyCorrection = await service.CorrectCustomAsync(
                id,
                "6.5 Widget Provisional",
                null,
                null,
                null,
                [],
                false,
                false,
                false,
                TestContext.Current.CancellationToken);
            Assert.True(nameOnlyCorrection.IsSuccess);
            CartridgeCatalogItem provisional = Assert.Single((await service.GetAllAsync(
                                                                   true,
                                                                   TestContext.Current.CancellationToken)).Value,
                                                               item => item.Id == id);
            Assert.Equal("Widget", provisional.CommonName);
            Assert.Equal(6.5m, provisional.UserProjectileDiameter?.Value);
            Assert.Equal([CartridgeUseType.Rifle], provisional.UseTags);

            Result correction = await service.CorrectCustomAsync(id, "6.5 Widget Improved", null, null, null,
                                                                   [CartridgeUseType.Handgun, CartridgeUseType.Shotgun], false,
                                                                   false, false,
                                                                   TestContext.Current.CancellationToken);
            Assert.True(correction.IsSuccess, string.Join("; ", correction.Errors.Select(error => error.Message)));
            Assert.True((await service.RetireAsync(id, TestContext.Current.CancellationToken)).IsSuccess);
            Assert.DoesNotContain((await service.GetAllAsync(cancellationToken: TestContext.Current.CancellationToken)).Value,
                                  item => item.Id == id);
            CartridgeCatalogItem retired = Assert.Single((await service.GetAllAsync(
                                                              true,
                                                              TestContext.Current.CancellationToken)).Value,
                                                          item => item.Id == id);
            Assert.False(retired.IsActive);
            Assert.Equal("6.5 Widget Improved", retired.Name);
            Assert.Equal(6.5m, retired.UserProjectileDiameter?.Value);
            Assert.Equal("Widget", retired.CommonName);
            Assert.Equal([CartridgeUseType.Handgun, CartridgeUseType.Shotgun], retired.UseTags);

            Assert.True((await service.RestoreAsync(id, TestContext.Current.CancellationToken)).IsSuccess);
            CartridgeCatalogItem restored = Assert.Single((await service.GetAllAsync(
                                                               cancellationToken: TestContext.Current.CancellationToken)).Value,
                                                           item => item.Id == id);
            Assert.True(restored.IsActive);
            IReadOnlyList<IEvent> events = await query.Events.FetchStreamAsync(
                id.ToGuid(),
                token: TestContext.Current.CancellationToken);
            Assert.Collection(events,
                              e => Assert.IsType<CartridgeCreated>(e.Data),
                              e => Assert.IsType<CartridgeCorrected>(e.Data),
                              e => Assert.IsType<CartridgeCorrected>(e.Data),
                              e => Assert.IsType<CartridgeRetired>(e.Data),
                              e => Assert.IsType<CartridgeRestored>(e.Data));
        }

        [Fact]
        public async Task Duplicate_suggestions_ignore_case_and_whitespace_but_preserve_punctuation_and_require_choice()
        {
            await using IDocumentSession session = _store.LightweightSession();
            await using IQuerySession query = _store.QuerySession();
            CartridgeCatalogService service = CreateService(session, query);

            IReadOnlyList<CartridgeCatalogItem> caseAndWhitespaceMatches =
                (await service.FindPossibleDuplicatesAsync("  .357   mAgNuM ",
                                                            TestContext.Current.CancellationToken)).Value;
            IReadOnlyList<CartridgeCatalogItem> punctuationSensitiveMatches =
                (await service.FindPossibleDuplicatesAsync(".357Magnum",
                                                            TestContext.Current.CancellationToken)).Value;

            Assert.Equal(BundledCartridgeId, Assert.Single(caseAndWhitespaceMatches).Id);
            Assert.Empty(punctuationSensitiveMatches);

            Result<MlrbId> unconfirmed = await service.AddCustomAsync(".357 MAGNUM", null, null, null, [], false,
                                                                     TestContext.Current.CancellationToken);
            Assert.True(unconfirmed.IsFailed);
            Assert.Contains(BundledCartridgeId.ToString(), string.Join("; ", unconfirmed.Errors.Select(error => error.Message)));

            Result<MlrbId> explicitlyDistinct = await service.AddCustomAsync(".357 MAGNUM", null, null, null, [], true,
                                                                            TestContext.Current.CancellationToken);
            Assert.True(explicitlyDistinct.IsSuccess);
            Assert.NotEqual(BundledCartridgeId, explicitlyDistinct.Value);
        }

        CartridgeCatalogService CreateService(IDocumentSession session, IQuerySession query) =>
            new(session,
                query,
                new CartridgeLegacyMigrationService(session, Substitute.For<ILogger>()),
                new TestReferenceCatalogProvider(_referenceCatalog),
                Substitute.For<ILogger>());

        sealed class TestReferenceCatalogProvider(CartridgeReferenceCatalog catalog) : ICartridgeReferenceCatalogProvider
        {
            public Task<CartridgeReferenceCatalog> LoadAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(catalog);
        }
    }
}