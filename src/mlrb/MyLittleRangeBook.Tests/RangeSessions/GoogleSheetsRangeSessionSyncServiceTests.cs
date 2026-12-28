using System.Globalization;
using Fisher;
using FluentResults;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using Serilog.Core;
using Serilog.Events;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class GoogleSheetsRangeSessionSyncServiceTests
    {
        [Theory]
        [InlineData("https://docs.google.com/spreadsheets/d/abc-123_XYZ/edit#gid=0", "abc-123_XYZ")]
        [InlineData("abc-123_XYZ", "abc-123_XYZ")]
        public void TryNormalizeSpreadsheetId_AcceptsGoogleSheetUrlOrRawId(string input, string expected)
        {
            GoogleSheetsSyncConfiguration.TryNormalizeSpreadsheetId(input, out string spreadsheetId).ShouldBeTrue();
            spreadsheetId.ShouldBe(expected);
        }

        [Theory]
        [InlineData("https://example.com/spreadsheets/d/not-a-sheet")]
        [InlineData("https://docs.google.com/document/d/not-a-sheet")]
        [InlineData("https://docs.google.com/spreadsheets/d/")]
        [InlineData("not a valid id")]
        public void TryNormalizeSpreadsheetId_RejectsInvalidInput(string input)
        {
            GoogleSheetsSyncConfiguration.TryNormalizeSpreadsheetId(input, out _).ShouldBeFalse();
        }

        [Fact]
        public async Task SyncAsync_CreatesYearTabAndExportsOnlyActiveRecords()
        {
            Guid activeId = Guid.CreateVersion7();
            Guid deletedId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow[] records =
            [
                EventRow(activeId, new DateOnly(2025, 6, 12)),
                EventRow(deletedId, new DateOnly(2025, 6, 13), isActive: false)
            ];
            (GoogleSheetsRangeSessionSyncService service,
             InMemoryGoogleSheetsSyncClient client,
             IRangeSessionEventWriter writer) = CreateService(records, Workbook());

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.ExportedRangeSessions.ShouldBe(1);
            result.Value.ExportedRoundCountAdjustments.ShouldBe(0);
            client.AppliedUpdates.Count.ShouldBe(1);
            GoogleSheetsWorksheetUpdate update = client.AppliedUpdates[0].Single();
            update.Title.ShouldBe("2025");
            update.Create.ShouldBeTrue();
            update.Rows.Count.ShouldBe(2);
            update.Rows[0].ShouldBe(GoogleSheetsSyncSchema.Headers);
            update.Rows[1][10].ShouldBe(activeId.ToString("D"));
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_LogsStartResultsAndDebugCompletionOnSuccess()
        {
            CapturingLogSink sink = new();
            using Logger logger = new Serilog.LoggerConfiguration().MinimumLevel.Verbose()
                                                              .WriteTo.Sink(sink)
                                                              .CreateLogger();
            GoogleSheetsSyncEventRow record = EventRow(Guid.CreateVersion7(), new DateOnly(2025, 6, 12));
            (GoogleSheetsRangeSessionSyncService service, _, _) = CreateService([record], logger: logger);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            Assert.Contains(sink.Events, logEvent => logEvent.Level == LogEventLevel.Information &&
                                                      logEvent.RenderMessage().StartsWith(
                                                          "Starting Google Sheets range-session sync",
                                                          StringComparison.Ordinal) &&
                                                      logEvent.RenderMessage().Contains(
                                                          "spreadsheet-id", StringComparison.Ordinal));
            sink.Events.Select(logEvent => logEvent.Properties["GoogleSyncId"].ToString()).Distinct().Count()
                .ShouldBe(1);
            Assert.Contains(sink.Events, logEvent => logEvent.Level == LogEventLevel.Information &&
                                                      logEvent.RenderMessage().Contains(
                                                          "exported 1 range sessions",
                                                          StringComparison.Ordinal));
            Assert.Contains(sink.Events, logEvent => logEvent.Level == LogEventLevel.Debug &&
                                                      logEvent.RenderMessage().StartsWith(
                                                          "Finished Google Sheets range-session sync",
                                                          StringComparison.Ordinal));
        }

        [Fact]
        public async Task SyncAsync_LogsFailureResultAndDebugCompletion()
        {
            CapturingLogSink sink = new();
            using Logger logger = new Serilog.LoggerConfiguration().MinimumLevel.Verbose()
                                                              .WriteTo.Sink(sink)
                                                              .CreateLogger();
            string[] badHeader = Header();
            badHeader[5] = "Rounds";
            (GoogleSheetsRangeSessionSyncService service, _, _) = CreateService(
                [],
                Workbook(Sheet(1, "2025", badHeader)),
                logger);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsFailed.ShouldBeTrue();
            Assert.Contains(sink.Events, logEvent => logEvent.Level == LogEventLevel.Error &&
                                                      logEvent.RenderMessage().Contains(
                                                          "sync results: failed with 1 errors",
                                                          StringComparison.Ordinal));
            Assert.Contains(sink.Events, logEvent => logEvent.Level == LogEventLevel.Debug &&
                                                      logEvent.RenderMessage().StartsWith(
                                                          "Finished Google Sheets range-session sync",
                                                          StringComparison.Ordinal));
        }

        [Fact]
        public async Task SyncAsync_RejectsConflictingMatchedRowBeforeAnySheetWrite()
        {
            Guid eventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow record = EventRow(eventId, new DateOnly(2025, 6, 12));
            string[] conflict = Row(record);
            conflict[5] = "99";
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), conflict)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([record], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsFailed.ShouldBeTrue();
            result.Errors.Single().Message.ShouldContain("conflicts with local event");
            client.AppliedUpdates.ShouldBeEmpty();
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_RepairsMarkerWhenAllSessionDataMatches()
        {
            Guid eventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow record = EventRow(eventId, new DateOnly(2025, 6, 12));
            string[] row = Row(record);
            row[0] = string.Empty;
            row[10] = string.Empty;
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), row)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([record], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.ReconciledRows.ShouldBe(1);
            client.AppliedUpdates.Count.ShouldBe(1);
            client.AppliedUpdates[0].Single().Rows[1][10].ShouldBe(eventId.ToString("D"));
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_ReplacesEventIdInIdColumnWithSessionId()
        {
            // Not a version 7 GUID; it must still be written as an MLRB ID string.
            Guid sessionId = Guid.Parse("4d710441-6c24-4e8d-bcae-1cf658f3eed4");
            GoogleSheetsSyncEventRow record = EventRow(Guid.CreateVersion7(), new DateOnly(2025, 6, 12));
            string[] row = Row(record with { Id = record.EventId });
            record = record with { Id = sessionId };
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), row)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([record], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            IReadOnlyList<IReadOnlyList<string>> rows = client.AppliedUpdates.Single().Single().Rows;
            rows.Count.ShouldBe(2);
            rows[1][0].Length.ShouldBe(26);
            MlrbId.FromString(rows[1][0]).ToGuid().ShouldBe(sessionId);
            rows[1][10].ShouldBe(record.EventId.ToString("D"));
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SyncAsync_RepairsMarkerFromTheExportedUlid(bool idColumnHoldsEventId)
        {
            Guid eventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow record = EventRow(eventId, new DateOnly(2025, 6, 12));
            string[] row = Row(record);
            if (idColumnHoldsEventId)
            {
                row[0] = ((MlrbId)eventId).ToUlidString();
            }

            row[10] = string.Empty;
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), row)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([record], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.ReconciledRows.ShouldBe(1);
            client.AppliedUpdates[0].Single().Rows[1][10].ShouldBe(eventId.ToString("D"));
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_DoesNotLinkMultipleBlankIdRowsToOneLocalEvent()
        {
            Guid eventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow record = EventRow(eventId, new DateOnly(2025, 6, 12));
            string[] firstRow = Row(record);
            string[] duplicateRow = Row(record);
            firstRow[0] = string.Empty;
            firstRow[10] = string.Empty;
            duplicateRow[0] = string.Empty;
            duplicateRow[10] = string.Empty;
            InMemoryGoogleSheetsSyncClient client = new(
                Workbook(Sheet(1, "2025", Header(), firstRow, duplicateRow)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([record], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.IsComplete.ShouldBeFalse();
            result.Value.Warnings.Single().ShouldContain("already represented by another row");
            IReadOnlyList<IReadOnlyList<string>> rows = client.AppliedUpdates[0].Single().Rows;
            rows.Count.ShouldBe(3);
            rows[1][10].ShouldBe(eventId.ToString("D"));
            rows[2][10].ShouldBeEmpty();
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_ImportsNewRowThenWritesGeneratedIdsAndMetadata()
        {
            string[] newRow = [
                string.Empty,
                string.Empty,
                "2025-06-12",
                "Rifle",
                "North Range",
                "20",
                "Match",
                "Practice",
                string.Empty,
                string.Empty,
                string.Empty
            ];
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), newRow)));
            IGoogleSheetsRangeSessionExporter exporter = Substitute.For<IGoogleSheetsRangeSessionExporter>();
            Guid importedEventId = Guid.CreateVersion7();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            RangeSessionImportRequest[] observedRequests = [];
            writer.ImportFromCsvAsync(Arg.Do<IEnumerable<RangeSessionImportRequest>>(
                                         requests => observedRequests = requests.ToArray()),
                                     Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                    [new RangeSessionImportOutcome(importedEventId, true)])));
            GoogleSheetsSyncEventRow importedRow = EventRow(importedEventId, new DateOnly(2025, 6, 12));
            exporter.ExportAsync(Arg.Any<IDocumentSession>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(Result.Ok<IReadOnlyList<GoogleSheetsSyncEventRow>>([])),
                         _ => Task.FromResult(Result.Ok<IReadOnlyList<GoogleSheetsSyncEventRow>>([importedRow])));
            GoogleSheetsRangeSessionSyncService service = new(Substitute.For<IDocumentSession>(),
                                                               writer,
                                                               exporter,
                                                               client,
                                                               Substitute.For<ILogger>());

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.ImportedRangeSessions.ShouldBe(1);
            client.AppliedUpdates.Count.ShouldBe(1);
            IReadOnlyList<string> writtenRow = client.AppliedUpdates[0].Single().Rows[1];
            writtenRow[0].ShouldBe(((MlrbId)importedRow.Id).ToUlidString());
            writtenRow[9].ShouldBe(importedRow.Modified.ToString("O"));
            writtenRow[10].ShouldBe(importedEventId.ToString("D"));
            await writer.Received(1).ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                                                        Arg.Any<CancellationToken>());
            observedRequests.Length.ShouldBe(1);
            observedRequests[0].EventId.ShouldBeNull();
            observedRequests[0].RangeSessionEvent.CorrelationId.ShouldBe(
                observedRequests[0].RangeSessionEvent.CausationId);
        }

        [Fact]
        public async Task SyncAsync_MovesWrongYearAdjustmentRowAndImportsIt()
        {
            string[] adjustmentInput =
            [
                string.Empty,
                string.Empty,
                "2025-06-12",
                "Rifle",
                string.Empty,
                "-5",
                "Match",
                "Correction",
                string.Empty,
                string.Empty,
                string.Empty
            ];
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2024", Header(), adjustmentInput)));
            IGoogleSheetsRangeSessionExporter exporter = Substitute.For<IGoogleSheetsRangeSessionExporter>();
            Guid importedEventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow importedRow = EventRow(importedEventId,
                                                            new DateOnly(2025, 6, 12),
                                                            roundsFired: -5,
                                                            kind: GoogleSheetsSyncEventKind.RoundCountAdjustment)
                with { RangeName = string.Empty };
            int exportCalls = 0;
            exporter.ExportAsync(Arg.Any<IDocumentSession>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult(Result.Ok<IReadOnlyList<GoogleSheetsSyncEventRow>>(
                             exportCalls++ == 0 ? [] : [importedRow])));
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                    [new RangeSessionImportOutcome(importedEventId, true, RangeSessionImportKind.RoundCountAdjustment)])));
            GoogleSheetsRangeSessionSyncService service = new(Substitute.For<IDocumentSession>(),
                                                               writer,
                                                               exporter,
                                                               client,
                                                               Substitute.For<ILogger>());

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.ImportedRoundCountAdjustments.ShouldBe(1);
            client.AppliedUpdates.Count.ShouldBe(2);
            client.AppliedUpdates[0].Select(update => update.Title).Order().ShouldBe(["2024", "2025"]);
            GoogleSheetsWorksheetUpdate finalUpdate = client.AppliedUpdates[1].Single();
            finalUpdate.Title.ShouldBe("2025");
            finalUpdate.Rows[1][5].ShouldBe("-5");
            finalUpdate.Rows[1][10].ShouldBe(importedEventId.ToString("D"));
        }

        [Fact]
        public async Task SyncAsync_SkipsInvalidNewRowsAndReturnsIncompleteSummary()
        {
            string[] invalidRow =
            [
                string.Empty,
                string.Empty,
                "2025-06-12",
                string.Empty,
                "North Range",
                "20",
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty
            ];
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), invalidRow)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.IsComplete.ShouldBeFalse();
            result.Value.Warnings.Single().ShouldContain("'2025'!row 2");
            client.AppliedUpdates.ShouldBeEmpty();
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_StopsBeforeWritingWhenYearTabHeaderDoesNotMatch()
        {
            string[] badHeader = Header();
            badHeader[5] = "Rounds";
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", badHeader)));
            (GoogleSheetsRangeSessionSyncService service, _, _) = CreateService([], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsFailed.ShouldBeTrue();
            result.Errors.Single().Message.ShouldContain("headers that do not match");
            client.AppliedUpdates.ShouldBeEmpty();
        }

        [Fact]
        public async Task SyncAsync_SkipsDuplicateMarkersAndReturnsIncompleteSummary()
        {
            Guid eventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow record = EventRow(eventId, new DateOnly(2025, 6, 12));
            string[] firstRow = Row(record);
            string[] duplicateRow = Row(record);
            duplicateRow[5] = "99";
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), firstRow, duplicateRow)));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([record], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            result.Value.IsComplete.ShouldBeFalse();
            result.Value.Warnings.Single().ShouldContain("Duplicate ID rows were skipped");
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task SyncAsync_RemovesRowsForSessionsDeletedInTheApp()
        {
            Guid eventId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow deletedRecord = EventRow(eventId,
                                                              new DateOnly(2025, 6, 12),
                                                              isActive: false);
            InMemoryGoogleSheetsSyncClient client = new(Workbook(Sheet(1, "2025", Header(), Row(deletedRecord))));
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([deletedRecord], client);

            Result<GoogleSheetsSyncSummary> result = await service.SyncAsync("spreadsheet-id");

            result.IsSuccess.ShouldBeTrue();
            client.AppliedUpdates.Count.ShouldBe(1);
            client.AppliedUpdates[0].Single().Rows.Count.ShouldBe(1);
            await writer.DidNotReceive().ImportFromCsvAsync(
                Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                Arg.Any<CancellationToken>());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task SyncAsync_WhenImportFails_ShowsButDoesNotLogSheetContents(bool throws)
        {
            const string content = "PRIVATE-FIREARM";
            CapturedLog log = new();
            string[] row = Row(EventRow(Guid.CreateVersion7(), new DateOnly(2025, 6, 12)));
            row[0] = row[10] = string.Empty;
            (GoogleSheetsRangeSessionSyncService service, _, IRangeSessionEventWriter writer) =
                CreateService([], Workbook(Sheet(1, "2025", Header(), row)), log.Logger);
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(_ => throws
                                    ? throw new InvalidOperationException(content)
                                    : Task.FromResult(Result.Fail<IReadOnlyList<RangeSessionImportOutcome>>(content)));

            Result<GoogleSheetsSyncSummary> result =
                await service.SyncAsync("spreadsheet-id", TestContext.Current.CancellationToken);

            result.Errors.Single().Message.ShouldContain(content);
            log.Events.ShouldContain(logEvent => logEvent.Level == LogEventLevel.Error);
            log.Text.ShouldNotContain(content);
        }

        [Fact]
        public async Task SyncAsync_WhenCancelledAfterImport_StillWritesTheIdsBack()
        {
            Guid importedId = Guid.CreateVersion7();
            GoogleSheetsSyncEventRow imported = EventRow(importedId, new DateOnly(2025, 6, 12));
            string[] row = Row(imported);
            row[0] = row[10] = string.Empty;
            CancellationTokenCheckingClient client = new(Workbook(Sheet(1, "2025", Header(), row)));
            using CancellationTokenSource cancellation = new();
            IGoogleSheetsRangeSessionExporter exporter = Substitute.For<IGoogleSheetsRangeSessionExporter>();
            exporter.ExportAsync(Arg.Any<IDocumentSession>(), Arg.Any<CancellationToken>())
                    .Returns(call =>
                    {
                        call.Arg<CancellationToken>().ThrowIfCancellationRequested();
                        IReadOnlyList<GoogleSheetsSyncEventRow> rows = cancellation.IsCancellationRequested ? [imported] : [];
                        return Task.FromResult(Result.Ok(rows));
                    });
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(_ =>
                  {
                      cancellation.Cancel();
                      return Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                          [new RangeSessionImportOutcome(importedId, true)]));
                  });
            GoogleSheetsRangeSessionSyncService service = new(Substitute.For<IDocumentSession>(), writer, exporter,
                                                              client, Substitute.For<ILogger>());

            (await service.SyncAsync("spreadsheet-id", cancellation.Token)).IsSuccess.ShouldBeTrue();

            client.LastUpdate!.Single().Rows[1][10].ShouldBe(importedId.ToString("D"));
        }

        sealed class CancellationTokenCheckingClient(GoogleSheetsWorkbook workbook) : IGoogleSheetsSyncClient
        {
            public IReadOnlyList<GoogleSheetsWorksheetUpdate>? LastUpdate { get; private set; }

            public Task<Result<GoogleSheetsWorkbook>> ReadWorkbookAsync(string spreadsheetId,
                                                                        CancellationToken cancellationToken = default) =>
                Task.FromResult(Result.Ok(workbook));

            public Task<Result> ApplyUpdatesAsync(string spreadsheetId,
                                                  IReadOnlyList<GoogleSheetsWorksheetUpdate> updates,
                                                  CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                LastUpdate = updates;
                return Task.FromResult(Result.Ok());
            }
        }

        static (GoogleSheetsRangeSessionSyncService Service,
                InMemoryGoogleSheetsSyncClient Client,
                IRangeSessionEventWriter Writer) CreateService(
            IReadOnlyList<GoogleSheetsSyncEventRow> eventRows,
            GoogleSheetsWorkbook? workbook = null,
            Serilog.ILogger? logger = null)
        {
            InMemoryGoogleSheetsSyncClient client = new(workbook ?? Workbook());
            return CreateService(eventRows, client, logger);
        }

        static (GoogleSheetsRangeSessionSyncService Service,
                InMemoryGoogleSheetsSyncClient Client,
                IRangeSessionEventWriter Writer) CreateService(
            IReadOnlyList<GoogleSheetsSyncEventRow> eventRows,
            InMemoryGoogleSheetsSyncClient client,
            Serilog.ILogger? logger = null)
        {
            IGoogleSheetsRangeSessionExporter exporter = Substitute.For<IGoogleSheetsRangeSessionExporter>();
            exporter.ExportAsync(Arg.Any<IDocumentSession>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(Result.Ok(eventRows)));
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            GoogleSheetsRangeSessionSyncService service = new(Substitute.For<IDocumentSession>(),
                                                               writer,
                                                               exporter,
                                                               client,
                                                               logger ?? Substitute.For<ILogger>());
            return (service, client, writer);
        }

        sealed class CapturingLogSink : ILogEventSink
        {
            public List<LogEvent> Events { get; } = [];

            public void Emit(LogEvent logEvent) => Events.Add(logEvent);
        }

        static GoogleSheetsSyncEventRow EventRow(Guid eventId,
                                                 DateOnly eventDate,
                                                 int roundsFired = 20,
                                                 bool isActive = true,
                                                 GoogleSheetsSyncEventKind kind = GoogleSheetsSyncEventKind.RangeSession) =>
            new(kind == GoogleSheetsSyncEventKind.RangeSession ? Guid.CreateVersion7() : eventId,
                eventId,
                1,
                eventDate,
                "Rifle",
                "North Range",
                roundsFired,
                "Match",
                "Practice",
                new DateTimeOffset(eventDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                new DateTimeOffset(eventDate.ToDateTime(TimeOnly.MinValue).AddHours(1), TimeSpan.Zero),
                isActive,
                kind);

        static string[] Header() => GoogleSheetsSyncSchema.Headers.ToArray();

        static string[] Row(GoogleSheetsSyncEventRow record) =>
        [
            ((MlrbId)record.Id).ToUlidString(),
            record.RowId.ToString(CultureInfo.InvariantCulture),
            record.EventDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            record.FirearmName,
            record.RangeName,
            record.RoundsFired.ToString(CultureInfo.InvariantCulture),
            record.AmmoDescription ?? string.Empty,
            record.Notes ?? string.Empty,
            record.Created.ToString("O", CultureInfo.InvariantCulture),
            record.Modified.ToString("O", CultureInfo.InvariantCulture),
            record.EventId.ToString("D")
        ];

        static GoogleSheetsWorkbook Workbook(params GoogleSheetsWorksheet[] worksheets) => new(worksheets);

        static GoogleSheetsWorksheet Sheet(int id, string title, params string[][] rows) =>
            new(id, title, rows.Select(row => (IReadOnlyList<string>)row).ToArray());

        sealed class InMemoryGoogleSheetsSyncClient(GoogleSheetsWorkbook workbook) : IGoogleSheetsSyncClient
        {
            public GoogleSheetsWorkbook CurrentWorkbook { get; } = workbook;
            public List<IReadOnlyList<GoogleSheetsWorksheetUpdate>> AppliedUpdates { get; } = [];

            public Task<Result<GoogleSheetsWorkbook>> ReadWorkbookAsync(string spreadsheetId,
                                                                        CancellationToken cancellationToken = default) =>
                Task.FromResult(Result.Ok(CurrentWorkbook));

            public Task<Result> ApplyUpdatesAsync(string spreadsheetId,
                                                  IReadOnlyList<GoogleSheetsWorksheetUpdate> updates,
                                                  CancellationToken cancellationToken = default)
            {
                AppliedUpdates.Add(updates);
                return Task.FromResult(Result.Ok());
            }
        }
    }
}