using Dapper;
using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class RangeSessionEventWriterTests
    {
        [Fact]
        public async Task CreateAsync_PropagatesCancellation()
        {
            CancellationToken cancellationToken = new(true);
            IDocumentSession  session           = Substitute.For<IDocumentSession>();
            session.SaveChangesAsync(cancellationToken).Returns(Task.FromCanceled(cancellationToken));
            RangeSessionEventWriter writer = new(session, Substitute.For<ILogger>());

            await Should.ThrowAsync<OperationCanceledException>(() =>
                                                                    writer.CreateAsync(Array.Empty<
                                                                            SimpleRangeSessionCreatedFromCli>(),
                                                                        cancellationToken));
        }

        [Fact]
        public async Task CreateAsync_CapturesTheSessionWithoutCreatingAFirearmAggregate()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }
               .ToString();

            try
            {
                await using DocumentStore store = DocumentStore.For(opts =>
                                                                    {
                                                                        opts.Connection(connectionString);
                                                                        opts.Schema.For<SimpleRangeSession>()
                                                                            .UseNumericRevisions();
                                                                        opts.Projections.Snapshot<SimpleRangeSession>(
                                                                         SnapshotLifecycle.Inline);
                                                                        opts.Projections
                                                                            .Add(new FirearmRoundCountProjection(),
                                                                                 ProjectionLifecycle.Inline);
                                                                        opts.Projections.Add<RangeVisitProjection>(
                                                                            ProjectionLifecycle.Inline);
                                                                        opts.Schema.For<Firearm>()
                                                                            .UniqueIndex(firearm => firearm.Name)
                                                                            .UseNumericRevisions();
                                                                        opts.Projections.Snapshot<Firearm>(
                                                                         SnapshotLifecycle.Inline);
                                                                    });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (SqliteConnection schemaConnection = new(connectionString))
                {
                    await schemaConnection.ExecuteAsync(
                        """
                        CREATE TABLE range_visit_counts
                        (
                            range_name TEXT PRIMARY KEY NOT NULL,
                            visit_count INTEGER DEFAULT 0 NOT NULL
                        );
                        """);
                }

                SimpleRangeSessionCreatedFromCli rangeSessionEvent = new(
                                                                         Guid.CreateVersion7(),
                                                                         Guid.CreateVersion7(),
                                                                         Guid.CreateVersion7(),
                                                                         new DateOnly(2026, 12, 13),
                                                                         "Rifle",
                                                                         "",
                                                                         12,
                                                                         null,
                                                                         null,
                                                                         DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromGui guiRangeSessionEvent = new(
                                                                            new DateTime(2026, 12, 13),
                                                                            Guid.CreateVersion7(),
                                                                            Guid.CreateVersion7(),
                                                                            Guid.CreateVersion7(),
                                                                            DateTimeOffset.UtcNow,
                                                                            "Rifle",
                                                                            "",
                                                                            8,
                                                                            "",
                                                                            "",
                                                                            DateTimeOffset.UtcNow,
                                                                            DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromCli zeroRoundSessionEvent = new(
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             new DateOnly(2026, 12, 13),
                                                                             "Shotgun",
                                                                             "",
                                                                             0,
                                                                             null,
                                                                             null,
                                                                             DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromCli rangedSessionEvent = new(
                                                                          Guid.CreateVersion7(),
                                                                          Guid.CreateVersion7(),
                                                                          Guid.CreateVersion7(),
                                                                          new DateOnly(2026, 12, 13),
                                                                          "Carbine",
                                                                          "North Range",
                                                                          10,
                                                                          null,
                                                                          null,
                                                                          DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromGui guiRangedSessionEvent = new(
                                                                             new DateTime(2026, 12, 13),
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             DateTimeOffset.UtcNow,
                                                                             "Carbine",
                                                                             "North Range",
                                                                             15,
                                                                             "",
                                                                             "",
                                                                             DateTimeOffset.UtcNow,
                                                                             DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromCli zeroRoundRangedSessionEvent = new(
                                                                                  Guid.CreateVersion7(),
                                                                                  Guid.CreateVersion7(),
                                                                                  Guid.CreateVersion7(),
                                                                                  new DateOnly(2026, 12, 13),
                                                                                  "Carbine",
                                                                                  "North Range",
                                                                                  0,
                                                                                  null,
                                                                                  null,
                                                                                  DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromGui unnamedRangeSessionEvent = new(
                                                                                new DateTime(2026, 12, 13),
                                                                                Guid.CreateVersion7(),
                                                                                Guid.CreateVersion7(),
                                                                                Guid.CreateVersion7(),
                                                                                DateTimeOffset.UtcNow,
                                                                                "Carbine",
                                                                                "   ",
                                                                                7,
                                                                                "",
                                                                                "",
                                                                                DateTimeOffset.UtcNow,
                                                                                DateTimeOffset.UtcNow);

                await using (IDocumentSession session = store.IdentitySession())
                {
                    RangeSessionEventWriter writer          = new(session, Substitute.For<ILogger>());
                    Result                  result          = await writer.CreateAsync(rangeSessionEvent);
                    Result                  guiResult       = await writer.CreateAsync(guiRangeSessionEvent);
                    Result                  zeroRoundResult = await writer.CreateAsync(zeroRoundSessionEvent);
                    Result                  rangedResult    = await writer.CreateAsync(rangedSessionEvent);
                    Result                  guiRangedResult = await writer.CreateAsync(guiRangedSessionEvent);
                    Result zeroRoundRangedResult = await writer.CreateAsync(zeroRoundRangedSessionEvent);
                    Result unnamedRangeResult = await writer.CreateAsync(unnamedRangeSessionEvent);

                    result.IsSuccess.ShouldBeTrue();
                    guiResult.IsSuccess.ShouldBeTrue();
                    zeroRoundResult.IsSuccess.ShouldBeTrue();
                    rangedResult.IsSuccess.ShouldBeTrue();
                    guiRangedResult.IsSuccess.ShouldBeTrue();
                    zeroRoundRangedResult.IsSuccess.ShouldBeTrue();
                    unnamedRangeResult.IsSuccess.ShouldBeTrue();
                }

                await using IQuerySession query = store.QuerySession();
                (await query.Query<SimpleRangeSession>().ToListAsync()).Count.ShouldBe(7);
                (await query.Query<Firearm>().ToListAsync()).ShouldBeEmpty();

                await using SqliteConnection connection = new(connectionString);
                IReadOnlyList<FirearmRoundCount> roundCounts =
                    (await connection.QueryAsync<FirearmRoundCount>(
                                                                    """
                                                                    SELECT firearm_name AS Name, round_count AS RoundCount
                                                                    FROM firearm_round_counts
                                                                    ORDER BY firearm_name;
                                                                    """)).AsList();
                roundCounts.Select(roundCount => (roundCount.Name, roundCount.RoundCount))
                           .ShouldBe([("Carbine", 32), ("Rifle", 20), ("Shotgun", 0)]);

                int rangeVisitCount = await connection.ExecuteScalarAsync<int>(
                    "SELECT visit_count FROM range_visit_counts WHERE range_name = @RangeName;",
                    new { RangeName = "North Range" });
                int rangeVisitRows = await connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM range_visit_counts;");
                rangeVisitCount.ShouldBe(2);
                rangeVisitRows.ShouldBe(1);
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