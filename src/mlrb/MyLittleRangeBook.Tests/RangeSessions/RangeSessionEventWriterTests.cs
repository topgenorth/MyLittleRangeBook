using FluentResults;
using Fisher;
using Fisher.Linq;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;
using Shouldly;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class RangeSessionEventWriterTests
    {
        [Fact]
        public async Task CreateAsync_PropagatesCancellation()
        {
            CancellationToken cancellationToken = new(canceled: true);
            IDocumentSession session = Substitute.For<IDocumentSession>();
            session.SaveChangesAsync(cancellationToken).Returns(Task.FromCanceled(cancellationToken));
            RangeSessionEventWriter writer = new(session, Substitute.For<ILogger>());

            await Should.ThrowAsync<OperationCanceledException>(() =>
                writer.CreateAsync(Array.Empty<SimpleRangeSessionCreatedFromCli>(), cancellationToken));
        }

        [Fact]
        public async Task CreateAsync_CapturesTheSessionWithoutCreatingAFirearmAggregate()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder
                                      {
                                          DataSource = databasePath,
                                          Pooling = false
                                      }.ToString();

            try
            {
                await using DocumentStore store = DocumentStore.For(opts =>
                                                                   {
                                                                       opts.Connection(connectionString);
                                                                       opts.Schema.For<SimpleRangeSession>()
                                                                           .UseNumericRevisions();
                                                                       opts.Projections.Snapshot<SimpleRangeSession>(
                                                                           SnapshotLifecycle.Inline);
                                                                       opts.Schema.For<Firearm>()
                                                                           .UniqueIndex(firearm => firearm.Name)
                                                                           .UseNumericRevisions();
                                                                       opts.Projections.Snapshot<Firearm>(
                                                                           SnapshotLifecycle.Inline);
                                                                   });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                SimpleRangeSessionCreatedFromCli rangeSessionEvent = new(
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    Guid.CreateVersion7(),
                    new DateOnly(2026, 12, 13),
                    "Rifle",
                    "",
                    0,
                    null,
                    null,
                    DateTimeOffset.UtcNow);

                await using (IDocumentSession session = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(session, Substitute.For<ILogger>());
                    Result result = await writer.CreateAsync(rangeSessionEvent);

                    result.IsSuccess.ShouldBeTrue();
                }

                await using IQuerySession query = store.QuerySession();
                (await query.Query<SimpleRangeSession>().ToListAsync()).ShouldHaveSingleItem();
                (await query.Query<Firearm>().ToListAsync()).ShouldBeEmpty();
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }
    }
}
