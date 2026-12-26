using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Fisher;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;

namespace MyLittleRangeBook.Tests.CLI.RangeSessions
{
    public sealed class ExportRangeSessionsToCsvCommandTests
    {
        [Fact]
        public async Task ExportToCsvFile_ReplaysStreamsAndExportsSortedRowsWithOriginalRowIds()
        {
            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            string csvPath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.csv");
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Pooling = false
            }.ToString();
            DocumentStore store = DocumentStore.For(opts =>
            {
                opts.Connection(connectionString);
                opts.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
            });

            try
            {
                await store.ApplyAllConfiguredChangesToDatabaseAsync();
                Guid firstSessionId = Guid.CreateVersion7();
                Guid firstCreationEventId = await AddSessionAsync(store, firstSessionId, new DateOnly(2025, 3, 2),
                                                                  "First", "North", 10);
                await ModifySessionAsync(store, firstSessionId, new DateOnly(2025, 1, 3), "Updated", "South", 20);
                Guid secondCreationEventId = await AddSessionAsync(store, Guid.CreateVersion7(),
                                                                   new DateOnly(2025, 1, 2), "Second", "East", 5);
                await AddDeletedSessionAsync(store, Guid.CreateVersion7(), new DateOnly(2025, 1, 1));

                ICliDisplay display = Substitute.For<ICliDisplay>();
                ILogger logger = Substitute.For<ILogger>();
                int result;
                await using (IDocumentSession session = store.IdentitySession())
                {
                    ExportRangeSessionsToCsvCommand command = new(display, session, logger);
                    result = await command.ExportToCsvFile(csvPath);
                }

                string exceptionDetails = string.Join(Environment.NewLine,
                    logger.ReceivedCalls()
                        .SelectMany(call => call.GetArguments())
                        .OfType<Exception>()
                        .Select(exception => exception.ToString()));
                result.ShouldBe(ReturnCodes.SUCCESS, exceptionDetails);
                display.Received(1).PrintSuccess(Arg.Is<string>(message => message.Contains("Exported 2 range sessions")));

                using StringReader reader = new(await File.ReadAllTextAsync(csvPath));
                using CsvReader csv = new(reader, new CsvConfiguration(CultureInfo.InvariantCulture));
                (await csv.ReadAsync()).ShouldBeTrue();
                csv.ReadHeader();
                csv.HeaderRecord.ShouldBe(
                    ["Id", "RowId", "EventDate", "FirearmName", "RangeName", "RoundsFired", "AmmoDescription",
                        "Notes", "Created", "Modified", "mlrb_event_id"]);

                List<string[]> rows = [];
                while (await csv.ReadAsync())
                {
                    rows.Add(Enumerable.Range(0, csv.Parser.Count).Select(index => csv.GetField(index) ?? string.Empty)
                        .ToArray());
                }

                rows.Count.ShouldBe(2);
                AssertExportedEventId(rows[0][0], secondCreationEventId);
                rows[0][1].ShouldBe("2");
                rows[0][2].ShouldBe("2025-01-02");
                rows[0][3].ShouldBe("Second");
                rows[0][10].ShouldBe(secondCreationEventId.ToString("D"));
                AssertExportedEventId(rows[1][0], firstCreationEventId);
                rows[1][1].ShouldBe("1");
                rows[1][2].ShouldBe("2025-01-03");
                rows[1][3].ShouldBe("Updated");
                rows[1][4].ShouldBe("South");
                rows[1][5].ShouldBe("20");
                rows[1][10].ShouldBe(firstCreationEventId.ToString("D"));
            }
            finally
            {
                await store.DisposeAsync();
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }

                if (File.Exists(csvPath))
                {
                    File.Delete(csvPath);
                }
            }
        }

        static void AssertExportedEventId(string value, Guid expectedEventId)
        {
            Guid actualEventId = Guid.TryParse(value, out Guid guid)
                ? guid
                : MlrbId.FromString(value).ToGuid();
            actualEventId.ShouldBe(expectedEventId);
        }

        static async Task<Guid> AddSessionAsync(DocumentStore store,
                                                Guid sessionId,
                                                DateOnly eventDate,
                                                string firearmName,
                                                string rangeName,
                                                int roundsFired)
        {
            await using IDocumentSession session = store.IdentitySession();
            SimpleRangeSessionCreatedFromCli createdEvent = new(sessionId,
                                                                sessionId,
                                                                sessionId,
                                                                eventDate,
                                                                firearmName,
                                                                rangeName,
                                                                roundsFired,
                                                                null,
                                                                null,
                                                                DateTimeOffset.UtcNow);
            StreamAction stream = session.Events.StartStream<SimpleRangeSession>(sessionId, createdEvent);
            await session.SaveChangesAsync();
            return stream.Events.Single().Id;
        }

        static async Task ModifySessionAsync(DocumentStore store,
                                             Guid sessionId,
                                             DateOnly eventDate,
                                             string firearmName,
                                             string rangeName,
                                             int roundsFired)
        {
            await using IDocumentSession session = store.IdentitySession();
            session.Events.Append(sessionId,
                                  new SimpleRangeSessionModifiedFromGui(sessionId,
                                                                        sessionId,
                                                                        Guid.CreateVersion7(),
                                                                        eventDate,
                                                                        "First",
                                                                        "North",
                                                                        10,
                                                                        firearmName,
                                                                        rangeName,
                                                                        roundsFired,
                                                                        "Ammo",
                                                                        "Updated note",
                                                                        DateTimeOffset.UtcNow));
            await session.SaveChangesAsync();
        }

        static async Task AddDeletedSessionAsync(DocumentStore store, Guid sessionId, DateOnly eventDate)
        {
            await AddSessionAsync(store, sessionId, eventDate, "Deleted", "West", 3);
            await using IDocumentSession session = store.IdentitySession();
            session.Events.Append(sessionId,
                                  new SimpleRangeSessionDeletedFromGui(sessionId,
                                                                       sessionId,
                                                                       Guid.CreateVersion7(),
                                                                       eventDate.ToDateTime(TimeOnly.MinValue),
                                                                       "Deleted",
                                                                       "West",
                                                                       3,
                                                                       null,
                                                                       null,
                                                                       DateTimeOffset.UtcNow,
                                                                       DateTimeOffset.UtcNow));
            await session.SaveChangesAsync();
        }
    }
}