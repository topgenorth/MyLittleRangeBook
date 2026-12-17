using FluentResults;
using Fisher;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeSessions;
using NSubstitute;

namespace MyLittleRangeBook.Tests.CLI.RangeSessions
{
    public sealed class ImportRangeSessionsFromCsvCommandTests
    {
        const string CsvHeader =
            "Id,RowId,EventDate,FirearmName,RangeName,RoundsFired,AmmoDescription,Notes,Created,Modified,Extra";

        [Fact]
        public async Task ImportFromCsvFile_AddsEventIdColumnAndPreservesExistingValues()
        {
            string file = CreateCsvFile(
                CsvHeader + Environment.NewLine +
                "source-id,17,2025-01-02,Rifle,North,15,Ammo,keep note,created,modified,extra value" +
                Environment.NewLine);
            Guid creationEventId = Guid.CreateVersion7();
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                      [new RangeSessionImportOutcome(creationEventId, true)])));
            ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

            try
            {
                int result = await command.ImportFromCsvFile(file);

                result.ShouldBe(ReturnCodes.SUCCESS);
                await writer.Received(1).ImportFromCsvAsync(
                    Arg.Is<IEnumerable<RangeSessionImportRequest>>(requests =>
                        requests.Count() == 1 &&
                        requests.Single().EventId == null &&
                        requests.Single().RangeSessionEvent.Id == Guid.Empty &&
                        requests.Single().RangeSessionEvent.EventDate == new DateOnly(2025, 1, 2)),
                    Arg.Any<CancellationToken>());
                string updatedCsv = await File.ReadAllTextAsync(file);
                updatedCsv.ShouldContain(CsvHeader + ",mlrb_event_id");
                updatedCsv.ShouldContain(
                    $"source-id,17,2025-01-02,Rifle,North,15,Ammo,keep note,created,modified,extra value,{creationEventId:D}");
            }
            finally
            {
                DeleteFileOrDirectory(file);
            }
        }

        [Fact]
        public async Task ImportFromCsvFile_ImportsNegativeRoundsAsAdjustmentAndWritesItsEventId()
        {
            string file = CreateCsvFile(
                CsvHeader + Environment.NewLine +
                "transfer,17,2025-01-02,Rifle,North,-20,Ammo,barrel transfer,created,modified,extra value" +
                Environment.NewLine);
            Guid adjustmentEventId = Guid.CreateVersion7();
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                      [new RangeSessionImportOutcome(
                          adjustmentEventId,
                          true,
                          RangeSessionImportKind.RoundCountAdjustment)])));
            ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

            try
            {
                int result = await command.ImportFromCsvFile(file);

                result.ShouldBe(ReturnCodes.SUCCESS);
                await writer.Received(1).ImportFromCsvAsync(
                    Arg.Is<IEnumerable<RangeSessionImportRequest>>(requests =>
                        requests.Count() == 1 &&
                        requests.Single().EventId == null &&
                        requests.Single().RangeSessionEvent.Id == Guid.Empty &&
                        requests.Single().RangeSessionEvent.RoundsFired == -20),
                    Arg.Any<CancellationToken>());
                (await File.ReadAllTextAsync(file)).ShouldContain($"extra value,{adjustmentEventId:D}");
                display.Received(1).PrintSuccess(Arg.Is<string>(message =>
                    message.Contains("Imported 0 range sessions and 1 round-count adjustments; skipped 0",
                                     StringComparison.Ordinal)));
            }
            finally
            {
                DeleteFileOrDirectory(file);
            }
        }

        [Fact]
        public async Task ImportFromCsvFile_ReplacesStaleEventIdsWhenWriterImportsIntoAnEmptyDatabase()
        {
            Guid staleSessionEventId = Guid.CreateVersion7();
            Guid staleAdjustmentEventId = Guid.CreateVersion7();
            string file = CreateCsvFile(
                CsvHeader + ",mlrb_event_id" + Environment.NewLine +
                $"session,1,2025-01-02,Rifle,North,15,Ammo,session,created,modified,extra,{staleSessionEventId:D}" +
                Environment.NewLine +
                $"adjustment,2,2025-01-03,Pistol,South,-5,Ammo,adjustment,created,modified,extra,{staleAdjustmentEventId:D}" +
                Environment.NewLine);
            Guid newSessionEventId = Guid.CreateVersion7();
            Guid newAdjustmentEventId = Guid.CreateVersion7();
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                      [
                          new RangeSessionImportOutcome(newSessionEventId, true),
                          new RangeSessionImportOutcome(
                              newAdjustmentEventId,
                              true,
                              RangeSessionImportKind.RoundCountAdjustment)
                      ])));
            ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

            try
            {
                int result = await command.ImportFromCsvFile(file);

                result.ShouldBe(ReturnCodes.SUCCESS);
                await writer.Received(1).ImportFromCsvAsync(
                    Arg.Is<IEnumerable<RangeSessionImportRequest>>(requests =>
                        requests.Count() == 2 &&
                        requests.First().EventId == staleSessionEventId &&
                        requests.Last().EventId == staleAdjustmentEventId),
                    Arg.Any<CancellationToken>());
                string updatedCsv = await File.ReadAllTextAsync(file);
                updatedCsv.ShouldContain($"extra,{newSessionEventId:D}");
                updatedCsv.ShouldContain($"extra,{newAdjustmentEventId:D}");
                updatedCsv.ShouldNotContain(staleSessionEventId.ToString("D"));
                updatedCsv.ShouldNotContain(staleAdjustmentEventId.ToString("D"));
                display.Received(1).PrintSuccess(Arg.Is<string>(message =>
                    message.Contains("Imported 1 range sessions and 1 round-count adjustments; skipped 0",
                                     StringComparison.Ordinal)));
            }
            finally
            {
                DeleteFileOrDirectory(file);
            }
        }

        [Fact]
        public async Task ImportFromCsvFile_UsesExistingEventIdsAndWritesOnlyNewIds()
        {
            Guid existingEventId = Guid.CreateVersion7();
            string existingEventIdValue = existingEventId.ToString("N");
            string file = CreateCsvFile(
                CsvHeader + ",mlrb_event_id" + Environment.NewLine +
                $"old-source,1,2025-01-02,Rifle,North,10,Ammo,old,created,modified,keep-old,{existingEventIdValue}" +
                Environment.NewLine +
                "new-source,2,2025-01-03,Pistol,South,5,Ammo,new,created,modified,keep-new," +
                Environment.NewLine);
            Guid importedEventId = Guid.CreateVersion7();
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            int importCallCount = 0;
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(_ =>
                  {
                      IReadOnlyList<RangeSessionImportOutcome> outcomes = importCallCount++ == 0
                          ? [
                              new RangeSessionImportOutcome(existingEventId, false),
                              new RangeSessionImportOutcome(importedEventId, true)
                          ]
                          : [
                              new RangeSessionImportOutcome(existingEventId, false),
                              new RangeSessionImportOutcome(importedEventId, false)
                          ];
                      return Task.FromResult(Result.Ok(outcomes));
                  });
            ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

            try
            {
                int result = await command.ImportFromCsvFile(file);

                result.ShouldBe(ReturnCodes.SUCCESS);
                await writer.Received(1).ImportFromCsvAsync(
                    Arg.Is<IEnumerable<RangeSessionImportRequest>>(requests =>
                        requests.Count() == 2 &&
                        requests.First().EventId == existingEventId &&
                        requests.Last().EventId == null &&
                        requests.All(request => request.RangeSessionEvent.Id == Guid.Empty)),
                    Arg.Any<CancellationToken>());
                string updatedCsv = await File.ReadAllTextAsync(file);
                updatedCsv.ShouldContain($"keep-old,{existingEventIdValue}");
                updatedCsv.ShouldContain($"keep-new,{importedEventId:D}");
                updatedCsv.ShouldContain("old-source,1");
                updatedCsv.ShouldContain("new-source,2");
                display.Received(1).PrintSuccess(Arg.Is<string>(message =>
                    message.Contains("Imported 1 range sessions and 0 round-count adjustments; skipped 1",
                                     StringComparison.Ordinal)));

                byte[] savedCsv = await File.ReadAllBytesAsync(file);
                int rerunResult = await command.ImportFromCsvFile(file);

                rerunResult.ShouldBe(ReturnCodes.SUCCESS);
                display.Received(1).PrintSuccess(Arg.Is<string>(message =>
                    message.Contains("Imported 0 range sessions and 0 round-count adjustments; skipped 2",
                                     StringComparison.Ordinal)));
                (await File.ReadAllBytesAsync(file)).ShouldBe(savedCsv);
                await writer.Received(2).ImportFromCsvAsync(
                    Arg.Any<IEnumerable<RangeSessionImportRequest>>(),
                    Arg.Any<CancellationToken>());
            }
            finally
            {
                DeleteFileOrDirectory(file);
            }
        }

        [Fact]
        public async Task ImportFromCsvFile_ImportsBlankRowsAppendedAfterPreviousImport()
        {
            string file = CreateCsvFile(
                CsvHeader + Environment.NewLine +
                "first-source,1,2025-01-02,Rifle,North,10,Ammo,first,created,modified,keep-first" +
                Environment.NewLine);
            Guid firstEventId = Guid.CreateVersion7();
            Guid appendedEventId = Guid.CreateVersion7();
            List<RangeSessionImportRequest[]> capturedBatches = [];
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(call =>
                  {
                      RangeSessionImportRequest[] requests =
                          call.Arg<IEnumerable<RangeSessionImportRequest>>().ToArray();
                      capturedBatches.Add(requests);
                      IReadOnlyList<RangeSessionImportOutcome> outcomes = capturedBatches.Count == 1
                          ? [new RangeSessionImportOutcome(firstEventId, true)]
                          : [
                              new RangeSessionImportOutcome(firstEventId, false),
                              new RangeSessionImportOutcome(appendedEventId, true)
                          ];
                      return Task.FromResult(Result.Ok(outcomes));
                  });
            ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

            try
            {
                int firstImportResult = await command.ImportFromCsvFile(file);
                firstImportResult.ShouldBe(ReturnCodes.SUCCESS);

                await File.AppendAllTextAsync(
                    file,
                    "appended-source,2,2025-01-03,Pistol,South,5,Ammo,appended,created,modified,keep-appended," +
                    Environment.NewLine);
                int secondImportResult = await command.ImportFromCsvFile(file);

                secondImportResult.ShouldBe(ReturnCodes.SUCCESS);
                capturedBatches.Count.ShouldBe(2);
                capturedBatches[1].Select(request => request.EventId)
                    .ShouldBe([firstEventId, null]);
                capturedBatches[1].All(request => request.RangeSessionEvent.Id == Guid.Empty).ShouldBeTrue();
                string updatedCsv = await File.ReadAllTextAsync(file);
                updatedCsv.ShouldContain($"keep-first,{firstEventId:D}");
                updatedCsv.ShouldContain($"keep-appended,{appendedEventId:D}");
                display.Received(1).PrintSuccess(Arg.Is<string>(message =>
                    message.Contains("Imported 1 range sessions and 0 round-count adjustments; skipped 1",
                                     StringComparison.Ordinal)));
            }
            finally
            {
                DeleteFileOrDirectory(file);
            }
        }

        [Fact]
        public async Task ImportFromCsvFile_RejectsMalformedOrRepeatedEventIdsWithoutWriting()
        {
            Guid repeatedEventId = Guid.CreateVersion7();
            string[] invalidCsvFiles =
            [
                CreateCsvFile(CsvHeader + ",mlrb_event_id" + Environment.NewLine +
                              $"source,1,2025-01-02,Rifle,North,10,Ammo,notes,created,modified,extra,not-a-guid" +
                              Environment.NewLine),
                CreateCsvFile(CsvHeader + ",mlrb_event_id" + Environment.NewLine +
                              $"source-1,1,2025-01-02,Rifle,North,10,Ammo,notes,created,modified,extra,{repeatedEventId:D}" +
                              Environment.NewLine +
                              $"source-2,2,2025-01-03,Pistol,South,5,Ammo,notes,created,modified,extra,{repeatedEventId:D}" +
                              Environment.NewLine)
            ];

            foreach (string file in invalidCsvFiles)
            {
                string originalCsv = await File.ReadAllTextAsync(file);
                ICliDisplay display = Substitute.For<ICliDisplay>();
                ILogger logger = Substitute.For<ILogger>();
                IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
                ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

                try
                {
                    int result = await command.ImportFromCsvFile(file);

                    result.ShouldBe(ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE);
                    writer.ReceivedCalls().ShouldBeEmpty();
                    (await File.ReadAllTextAsync(file)).ShouldBe(originalCsv);
                }
                finally
                {
                    DeleteFileOrDirectory(file);
                }
            }
        }

        [Fact]
        public async Task ImportFromCsvFile_ReportsCsvReplacementFailureAfterSuccessfulImport()
        {
            string file = CreateCsvFile(
                CsvHeader + Environment.NewLine +
                "source,1,2025-01-02,Rifle,North,10,Ammo,notes,created,modified,extra" + Environment.NewLine);
            Guid creationEventId = Guid.CreateVersion7();
            ICliDisplay display = Substitute.For<ICliDisplay>();
            ILogger logger = Substitute.For<ILogger>();
            IRangeSessionEventWriter writer = Substitute.For<IRangeSessionEventWriter>();
            writer.ImportFromCsvAsync(Arg.Any<IEnumerable<RangeSessionImportRequest>>(), Arg.Any<CancellationToken>())
                  .Returns(_ =>
                  {
                      File.Delete(file);
                      Directory.CreateDirectory(file);
                      return Task.FromResult(Result.Ok<IReadOnlyList<RangeSessionImportOutcome>>(
                          [new RangeSessionImportOutcome(creationEventId, true)]));
                  });
            ImportRangeSessionsFromCsvCommand command = new(logger, display, writer);

            try
            {
                int result = await command.ImportFromCsvFile(file);

                result.ShouldBe(ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE);
                display.Received(1).PrintFailure(Arg.Is<string>(message =>
                    message.Contains("could not be updated", StringComparison.OrdinalIgnoreCase)));
            }
            finally
            {
                DeleteFileOrDirectory(file);
            }
        }

        static string CreateCsvFile(string contents)
        {
            string file = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.csv");
            File.WriteAllText(file, contents);
            return file;
        }

        static void DeleteFileOrDirectory(string path)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}