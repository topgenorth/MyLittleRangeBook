using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.Tests.Firearms
{
    public sealed class FirearmStreamsTests : IAsyncLifetime
    {
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
        DocumentStore   _store        = null!;

        public async ValueTask InitializeAsync()
        {
            string connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

            _store = DocumentStore.For(opts =>
                                       {
                                           opts.Connection(connectionString);
                                           opts.Schema.For<Firearm>()
                                               .UniqueIndex(x => x.NameKey)
                                               .UseNumericRevisions();
                                           opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                                       });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync();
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
                // Windows can briefly hold the file after the store is disposed; it's a temp file, so leave it.
            }
        }

        [Theory]
        [InlineData("glock 19")]
        [InlineData("GLOCK 19")]
        [InlineData("  Glock 19  ")]
        public async Task FetchOrStartFirearmAsync_IgnoresCaseAndSurroundingWhitespace(string otherSpelling)
        {
            Guid original = await CreateFirearmAsync("Glock 19");

            Guid matched = await CreateFirearmAsync(otherSpelling);

            matched.ShouldBe(original);
            await using IQuerySession query = _store.QuerySession();
            IReadOnlyList<Firearm> firearms = await query.Query<Firearm>().ToListAsync();
            firearms.Count.ShouldBe(1);
        }

        [Fact]
        public async Task FetchOrStartFirearmAsync_StoresTheTrimmedNameWithItsOriginalCasing()
        {
            Guid id = await CreateFirearmAsync("  Glock 19  ");

            await using IQuerySession query   = _store.QuerySession();
            Firearm?                  firearm = await query.LoadAsync<Firearm>(id);
            firearm.ShouldNotBeNull();
            firearm.Name.ShouldBe("Glock 19");
            firearm.NameKey.ShouldBe("glock 19");
        }

        [Fact]
        public async Task StartingASecondStreamForTheSameNormalizedName_IsRefused()
        {
            await CreateFirearmAsync("Glock 19");

            await using IDocumentSession session = _store.LightweightSession();
            session.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                                                new FirearmCreated(" GLOCK 19", DateTimeOffset.UtcNow));

            // Refused by the unique index on NameKey or by the natural key claim, whichever runs first.
            await Should.ThrowAsync<Exception>(() => session.SaveChangesAsync());

            await using IQuerySession query = _store.QuerySession();
            (await query.Query<Firearm>().CountAsync()).ShouldBe(1);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task FetchOrStartFirearmAsync_FailsForABlankName(string firearmName)
        {
            await using IDocumentSession session = _store.LightweightSession();

            Result<Guid> result = await session.FetchOrStartFirearmAsync(firearmName);

            result.IsFailed.ShouldBeTrue();
        }

        async Task<Guid> CreateFirearmAsync(string firearmName)
        {
            await using IDocumentSession session = _store.LightweightSession();

            Result<Guid> result = await session.FetchOrStartFirearmAsync(firearmName);
            result.IsSuccess.ShouldBeTrue();
            await session.SaveChangesAsync();
            return result.Value;
        }
    }
}
