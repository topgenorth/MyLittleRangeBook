using Fisher;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class GoogleSheetsRangeSessionExporterTests
    {
        [Fact]
        public async Task ExportAsync_ReplaysSessionsAndRoundCountAdjustmentsFromEvents()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Pooling = false
            }.ToString();
            DocumentStore store = DocumentStore.For(options =>
            {
                options.Connection(connectionString);
                options.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                options.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                options.Schema.For<Firearm>().UseNumericRevisions();
            });

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
                DateTimeOffset createdUtc = new(2025, 6, 12, 14, 30, 0, TimeSpan.Zero);
                Guid sessionId = Guid.CreateVersion7();
                Guid creationEventId;
                await using (IDocumentSession session = store.IdentitySession())
                {
                    SimpleRangeSessionCreatedFromCli createdEvent = new(sessionId,
                                                                        sessionId,
                                                                        Guid.CreateVersion7(),
                                                                        new DateOnly(2025, 6, 12),
                                                                        "Rifle",
                                                                        "North Range",
                                                                        20,
                                                                        "Match",
                                                                        "Practice",
                                                                        createdUtc);
                    StreamAction stream = session.Events.StartStream<SimpleRangeSession>(sessionId, createdEvent);
                    await session.SaveChangesAsync(TestContext.Current.CancellationToken);
                    creationEventId = stream.Events.Single().Id;
                }

                Guid deletedSessionId = Guid.CreateVersion7();
                Guid deletedCreationEventId;
                DateOnly deletedDate = new(2025, 1, 2);
                await using (IDocumentSession session = store.IdentitySession())
                {
                    SimpleRangeSessionCreatedFromCli createdEvent = new(deletedSessionId,
                                                                        deletedSessionId,
                                                                        deletedSessionId,
                                                                        deletedDate,
                                                                        "Pistol",
                                                                        "South Range",
                                                                        10,
                                                                        null,
                                                                        null,
                                                                        createdUtc);
                    StreamAction stream = session.Events.StartStream<SimpleRangeSession>(deletedSessionId,
                                                                                          createdEvent);
                    await session.SaveChangesAsync(TestContext.Current.CancellationToken);
                    deletedCreationEventId = stream.Events.Single().Id;
                }

                await using (IDocumentSession session = store.IdentitySession())
                {
                    session.Events.Append(deletedSessionId,
                                          new SimpleRangeSessionDeletedFromGui(deletedSessionId,
                                                                               deletedSessionId,
                                                                               Guid.CreateVersion7(),
                                                                               deletedDate.ToDateTime(TimeOnly.MinValue),
                                                                               "Pistol",
                                                                               "South Range",
                                                                               10,
                                                                               null,
                                                                               null,
                                                                               createdUtc,
                                                                               createdUtc.AddDays(1)));
                    await session.SaveChangesAsync(TestContext.Current.CancellationToken);
                }

                Guid adjustmentId;
                await using (IDocumentSession session = store.IdentitySession())
                {
                    FirearmRoundCountAltered adjustment = new("Rifle",
                                                              Guid.CreateVersion7(),
                                                              Guid.CreateVersion7(),
                                                              -5,
                                                              createdUtc.AddDays(2),
                                                              new DateOnly(2024, 12, 31),
                                                              "Surplus",
                                                              "Correction");
                    StreamAction stream = session.Events.StartStream<Firearm>(Guid.CreateVersion7(), adjustment);
                    await session.SaveChangesAsync(TestContext.Current.CancellationToken);
                    adjustmentId = stream.Events.Single().Id;
                }

                await using IDocumentSession readSession = store.IdentitySession();
                Result<IReadOnlyList<GoogleSheetsSyncEventRow>> result = await new GoogleSheetsRangeSessionExporter()
                    .ExportAsync(readSession, TestContext.Current.CancellationToken);

                result.IsSuccess.ShouldBeTrue();
                result.Value.Count.ShouldBe(3);
                GoogleSheetsSyncEventRow active = result.Value.Single(row => row.EventId == creationEventId);
                active.IsActive.ShouldBeTrue();
                active.Modified.ShouldBe(createdUtc);
                GoogleSheetsSyncEventRow deleted = result.Value.Single(row => row.EventId == deletedCreationEventId);
                deleted.IsActive.ShouldBeFalse();
                GoogleSheetsSyncEventRow roundAdjustment = result.Value.Single(row => row.EventId == adjustmentId);
                roundAdjustment.Kind.ShouldBe(GoogleSheetsSyncEventKind.RoundCountAdjustment);
                roundAdjustment.RoundsFired.ShouldBe(-5);
                roundAdjustment.RangeName.ShouldBeEmpty();
                result.Value.Select(row => row.EventDate).ShouldBeInOrder(SortDirection.Ascending);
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
    }
}