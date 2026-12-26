using Dapper;
using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.RangeSessions;
using Weasel.Core.Identity;
using Weasel.Core.Sequences;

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
        public async Task CreateAsync_UsesAssignedFirearmsWithTrimmedNames()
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
                                                                        opts.Projections.Add<RangeSessionDeletionProjection>(
                                                                            ProjectionLifecycle.Inline);
                                                                        opts.Schema.For<AmmoDescriptionSentence>()
                                                                            .Metadata(m =>
                                                                                      {
                                                                                          m.CreatedAt.Enabled = false;
                                                                                          m.LastModifiedBy.Enabled = false;
                                                                                          m.CorrelationId.Enabled = true;
                                                                                          m.CausationId.Enabled = true;
                                                                                      })
                                                                            .Identity(x => x.Id)
                                                                            .Index(x => x.AmmoDescription)
                                                                            .IdStrategy(new AmmoDescriptionIdGenerator())
                                                                            .UseNumericRevisions();
                                                                        opts.Projections.Add<AmmoDescriptionProjection>(
                                                                            ProjectionLifecycle.Inline);
                                                                        opts.Schema.For<Firearm>()
                                                                            .UniqueIndex(firearm => firearm.Name)
                                                                            .UseNumericRevisions();
                                                                        opts.Projections.Snapshot<Firearm>(
                                                                         SnapshotLifecycle.Inline);
                                                                    });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                IReadOnlyDictionary<string, Guid> firearmCausationIds;
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    firearmCausationIds = await SeedFirearmsAsync(seedSession, "rIfLe", "Shotgun", "Carbine");
                }

                await using (SqliteConnection schemaConnection = new(connectionString))
                {
                    await schemaConnection.ExecuteAsync(
                        """
                        CREATE TABLE range_visit_counts
                        (
                            range_name TEXT PRIMARY KEY NOT NULL,
                            visit_count INTEGER DEFAULT 0 NOT NULL
                        );
                        CREATE TABLE firearm_round_counts
                        (
                            firearm_name TEXT PRIMARY KEY NOT NULL,
                            round_count INTEGER DEFAULT 0 NOT NULL
                        );
                        CREATE TABLE firearm_ammo_descriptions
                        (
                            id TEXT NOT NULL PRIMARY KEY,
                            firearm_name TEXT NOT NULL,
                            ammo_description TEXT NOT NULL
                        );
                        """);
                }

                SimpleRangeSessionCreatedFromCli rangeSessionEvent = new(
                                                                         Guid.CreateVersion7(),
                                                                         Guid.CreateVersion7(),
                                                                         Guid.CreateVersion7(),
                                                                         new DateOnly(2026, 12, 13),
                                                                         "  rIfLe  ",
                                                                         "",
                                                                         12,
                                                                         "match load",
                                                                         null,
                                                                         DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromGui guiRangeSessionEvent = new(
                                                                            Guid.CreateVersion7(),
                                                                            Guid.CreateVersion7(),
                                                                            Guid.Empty,
                                                                            new DateOnly(2026, 12, 13),
                                                                            "  rIfLe  ",
                                                                            "",
                                                                            8,
                                                                            "match load",
                                                                            "",
                                                                            DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromCli zeroRoundSessionEvent = new(
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             Guid.Empty,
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
                                                                          "match load",
                                                                          null,
                                                                          DateTimeOffset.UtcNow);

                SimpleRangeSessionCreatedFromGui guiRangedSessionEvent = new(
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             Guid.CreateVersion7(),
                                                                             new DateOnly(2026, 12, 13),
                                                                             "Carbine",
                                                                             "North Range",
                                                                             15,
                                                                             "match load",
                                                                             "",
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
                                                                                Guid.CreateVersion7(),
                                                                                Guid.CreateVersion7(),
                                                                                Guid.CreateVersion7(),
                                                                                new DateOnly(2026, 12, 13),
                                                                                "Carbine",
                                                                                "   ",
                                                                                7,
                                                                                "",
                                                                                "",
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

                    result.IsSuccess.ShouldBeTrue(
                        string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)));
                    guiResult.IsSuccess.ShouldBeTrue();
                    zeroRoundResult.IsSuccess.ShouldBeTrue();
                    rangedResult.IsSuccess.ShouldBeTrue();
                    guiRangedResult.IsSuccess.ShouldBeTrue();
                    zeroRoundRangedResult.IsSuccess.ShouldBeTrue();
                    unnamedRangeResult.IsSuccess.ShouldBeTrue();
                }

                await using IQuerySession query = store.QuerySession();
                IReadOnlyList<SimpleRangeSession> sessions =
                    await query.Query<SimpleRangeSession>().ToListAsync();
                sessions.Count.ShouldBe(7);
                SimpleRangeSession projectedGuiSession =
                    sessions.Single(x => x.Id == guiRangeSessionEvent.Id);
                projectedGuiSession.Created.ShouldBe(guiRangeSessionEvent.OccurredUtc);
                projectedGuiSession.Modified.ShouldBe(guiRangeSessionEvent.OccurredUtc);
                projectedGuiSession.CausationId.ShouldBe(guiRangeSessionEvent.Id);
                SimpleRangeSession projectedCliSession = sessions.Single(x => x.Id == rangeSessionEvent.Id);
                projectedCliSession.Modified.ShouldBe(rangeSessionEvent.OccurredUtc);
                sessions.Single(x => x.Id == zeroRoundSessionEvent.Id)
                    .CausationId.ShouldBe(zeroRoundSessionEvent.Id);
                IReadOnlyList<Firearm> firearms = await query.Query<Firearm>().ToListAsync();
                firearms.Count.ShouldBe(3);
                Firearm rifle = firearms.Single(firearm => firearm.Name == "rIfLe");
                rifle.CausationId.ShouldBe(firearmCausationIds[Firearm.NormalizeName("rIfLe")]);

                await using SqliteConnection connection = new(connectionString);
                IReadOnlyList<FirearmRoundCount> roundCounts =
                    (await connection.QueryAsync<FirearmRoundCount>(
                                                                    """
                                                                    SELECT firearm_name AS Name, round_count AS RoundCount
                                                                    FROM firearm_round_counts
                                                                    ORDER BY firearm_name;
                                                                    """)).AsList();
                roundCounts.Select(roundCount => (roundCount.Name, roundCount.RoundCount))
                           .ShouldBe([("Carbine", 32), ("Shotgun", 0), ("rIfLe", 20)]);

                IReadOnlyList<AmmoDescriptionRow> ammoDescriptions =
                    (await connection.QueryAsync<AmmoDescriptionRow>(
                                                                    """
                                                                    SELECT firearm_name AS FirearmName,
                                                                           ammo_description AS AmmoDescription
                                                                    FROM firearm_ammo_descriptions
                                                                    ORDER BY firearm_name;
                                                                    """)).AsList();
                ammoDescriptions.Select(x => (x.FirearmName, x.AmmoDescription))
                                .ShouldBe([("Carbine", "match load"), ("rIfLe", "match load")]);

                int rangeVisitCount = await connection.ExecuteScalarAsync<int>(
                    "SELECT visit_count FROM range_visit_counts WHERE range_name = @RangeName;",
                    new { RangeName = "North Range" });
                int rangeVisitRows = await connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM range_visit_counts;");
                rangeVisitCount.ShouldBe(2);
                rangeVisitRows.ShouldBe(1);

                await using (IDocumentSession deleteSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(deleteSession, Substitute.For<ILogger>());
                    Result result = await writer.DeleteAsync(guiRangedSessionEvent.Id);
                    result.IsSuccess.ShouldBeTrue();

                    Result duplicateDeleteResult = await writer.DeleteAsync(guiRangedSessionEvent.Id);
                    duplicateDeleteResult.IsFailed.ShouldBeTrue();
                }

                await using IQuerySession queryAfterDelete = store.QuerySession();
                SimpleRangeSession deletedSession = (await queryAfterDelete.Query<SimpleRangeSession>()
                    .Where(x => x.Id == guiRangedSessionEvent.Id)
                    .ToListAsync()).Single();
                deletedSession.IsActive.ShouldBeFalse();

                await using SqliteConnection connectionAfterDelete = new(connectionString);
                FirearmRoundCount carbineRoundCount = await connectionAfterDelete.QuerySingleAsync<FirearmRoundCount>(
                    """
                    SELECT firearm_name AS Name, round_count AS RoundCount
                    FROM firearm_round_counts
                    WHERE firearm_name = @FirearmName;
                    """,
                    new { FirearmName = "Carbine" });
                carbineRoundCount.RoundCount.ShouldBe(17);

                int remainingRangeVisitCount = await connectionAfterDelete.ExecuteScalarAsync<int>(
                    "SELECT visit_count FROM range_visit_counts WHERE range_name = @RangeName;",
                    new { RangeName = "North Range" });
                remainingRangeVisitCount.ShouldBe(1);

                IReadOnlyList<AmmoDescriptionRow> ammoDescriptionsAfterDelete =
                    (await connectionAfterDelete.QueryAsync<AmmoDescriptionRow>(
                        """
                        SELECT firearm_name AS FirearmName,
                               ammo_description AS AmmoDescription
                        FROM firearm_ammo_descriptions
                        ORDER BY firearm_name;
                        """)).AsList();
                ammoDescriptionsAfterDelete.Select(x => (x.FirearmName, x.AmmoDescription))
                    .ShouldBe([("Carbine", "match load"), ("rIfLe", "match load")]);

                SimpleRangeSession legacyRangeSession = new(new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero))
                {
                    FirearmName = "Legacy Rifle",
                    RangeName = string.Empty,
                    RoundsFired = 0,
                    AmmoDescription = "legacy load",
                    Notes = "legacy notes"
                };
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    seedSession.Store(legacyRangeSession);
                    await seedSession.SaveChangesAsync();
                }

                await using (IDocumentSession deleteLegacySession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(deleteLegacySession, Substitute.For<ILogger>());
                    Result result = await writer.DeleteAsync(legacyRangeSession.Id);
                    result.IsSuccess.ShouldBeTrue();
                }

                await using IQuerySession queryAfterLegacyDelete = store.QuerySession();
                SimpleRangeSession deletedLegacySession = (await queryAfterLegacyDelete
                    .Query<SimpleRangeSession>()
                    .Where(x => x.Id == legacyRangeSession.Id)
                    .ToListAsync()).Single();
                deletedLegacySession.IsActive.ShouldBeFalse();
                deletedLegacySession.EventDate.ShouldBe(legacyRangeSession.EventDate);
                deletedLegacySession.FirearmName.ShouldBe("Legacy Rifle");
                deletedLegacySession.AmmoDescription.ShouldBe("legacy load");
                deletedLegacySession.Notes.ShouldBe("legacy notes");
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

        [Fact]
        public async Task CreateAsync_ForRangeSessionBatch_UsesOnePreexistingCaseInsensitiveFirearm()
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
                    opts.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                    opts.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                    opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    await SeedFirearmsAsync(seedSession, "rIfLe");
                }

                Guid firstSessionId = Guid.CreateVersion7();
                SimpleRangeSessionCreatedFromCli[] events =
                [
                    new(firstSessionId,
                        firstSessionId,
                        Guid.Empty,
                        new DateOnly(2026, 12, 13),
                        "  rIfLe  ",
                        string.Empty,
                        10,
                        null,
                        null,
                        DateTimeOffset.UtcNow),
                    new(Guid.CreateVersion7(),
                        Guid.CreateVersion7(),
                        Guid.CreateVersion7(),
                        new DateOnly(2026, 12, 13),
                        "RIFLE",
                        string.Empty,
                        5,
                        null,
                        null,
                        DateTimeOffset.UtcNow)
                ];

                await using (IDocumentSession session = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(session, Substitute.For<ILogger>());
                    (await writer.CreateAsync(events)).IsSuccess.ShouldBeTrue();
                }

                await using IQuerySession query = store.QuerySession();
                Firearm firearm = (await query.Query<Firearm>().ToListAsync()).Single();
                firearm.Name.ShouldBe("rIfLe");
                firearm.CartridgeId.ShouldNotBe(MlrbId.Empty);
                firearm.Type.ShouldBe(FirearmType.Rifle);
                SimpleRangeSession rangeSession = (await query.Query<SimpleRangeSession>()
                    .Where(x => x.Id == firstSessionId)
                    .ToListAsync()).Single();
                rangeSession.CausationId.ShouldBe(firstSessionId);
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

        [Fact]
        public async Task ImportFromCsvAsync_ImportsNegativeRoundsAsASignedAdjustment()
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
                    opts.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                    opts.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                    opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                    opts.Projections.Add(new FirearmRoundCountProjection(), ProjectionLifecycle.Inline);
                    opts.Schema.For<RoundCountAdjustmentImportIdentity>().UseNumericRevisions();
                    opts.Projections.Add<RoundCountAdjustmentImportIdentityProjection>(ProjectionLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.ExecuteAsync(
                        "CREATE TABLE firearm_round_counts (firearm_name TEXT PRIMARY KEY NOT NULL, round_count INTEGER DEFAULT 0 NOT NULL);");
                }

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    await SeedFirearmsAsync(seedSession, "Rifle");
                }

                SimpleRangeSessionCreatedFromCli adjustmentRow = new(
                    Guid.Empty,
                    Guid.CreateVersion7(),
                    Guid.Empty,
                    new DateOnly(2026, 12, 16),
                    "Rifle",
                    string.Empty,
                    -20,
                    null,
                    "Transferred rounds with the barrel.",
                    DateTimeOffset.UtcNow);
                Guid adjustmentEventId;
                await using (IDocumentSession importSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(importSession, Substitute.For<ILogger>());
                    Result<IReadOnlyList<RangeSessionImportOutcome>> importResult =
                        await writer.ImportFromCsvAsync(
                            [
                                new(null, CreateRangeSessionEvent(Guid.Empty, "Rifle", 30)),
                                new(null, adjustmentRow)
                            ]);

                    importResult.IsSuccess.ShouldBeTrue();
                    importResult.Value.Select(outcome => outcome.Imported).ShouldBe([true, true]);
                    importResult.Value[0].Kind.ShouldBe(RangeSessionImportKind.RangeSession);
                    importResult.Value[1].Kind.ShouldBe(RangeSessionImportKind.RoundCountAdjustment);
                    adjustmentEventId = importResult.Value[1].EventId;
                    adjustmentEventId.ShouldNotBe(Guid.Empty);
                }

                Guid firearmId;
                await using (IQuerySession query = store.QuerySession())
                {
                    (await query.Query<SimpleRangeSession>().ToListAsync()).Count.ShouldBe(1);
                    Firearm firearm = (await query.Query<Firearm>().ToListAsync()).Single();
                    firearmId = firearm.Id;

                    RoundCountAdjustmentImportIdentity identity = (await query
                        .Query<RoundCountAdjustmentImportIdentity>()
                        .Where(item => item.Id == adjustmentEventId)
                        .ToListAsync()).Single();
                    identity.Id.ShouldBe(adjustmentEventId);

                    Firearm? replayedFirearm = await query.Events.AggregateStreamAsync<Firearm>(firearmId);
                    replayedFirearm.ShouldNotBeNull();
                    (await query.Events.FetchStreamAsync(firearmId)).Count.ShouldBe(2);
                }

                await using (SqliteConnection connection = new(connectionString))
                {
                    int roundCount = await connection.ExecuteScalarAsync<int>(
                        "SELECT round_count FROM firearm_round_counts WHERE firearm_name = 'Rifle';");
                    roundCount.ShouldBe(10);
                }

                await using (IDocumentSession rerunSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(rerunSession, Substitute.For<ILogger>());
                    Result<IReadOnlyList<RangeSessionImportOutcome>> rerunResult =
                        await writer.ImportFromCsvAsync([new(adjustmentEventId, adjustmentRow)]);

                    rerunResult.IsSuccess.ShouldBeTrue();
                    rerunResult.Value.Single().Imported.ShouldBeFalse();
                    rerunResult.Value.Single().Kind.ShouldBe(RangeSessionImportKind.RoundCountAdjustment);
                }

                await using SqliteConnection verifyConnection = new(connectionString);
                int roundCountAfterRerun = await verifyConnection.ExecuteScalarAsync<int>(
                    "SELECT round_count FROM firearm_round_counts WHERE firearm_name = 'Rifle';");
                roundCountAfterRerun.ShouldBe(10);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }

            static SimpleRangeSessionCreatedFromCli CreateRangeSessionEvent(Guid id,
                                                                            string firearmName,
                                                                            int roundsFired) =>
                new(id,
                    id,
                    Guid.Empty,
                    new DateOnly(2026, 12, 16),
                    firearmName,
                    string.Empty,
                    roundsFired,
                    null,
                    null,
                    DateTimeOffset.UtcNow);
        }

        [Fact]
        public async Task ImportFromCsvAsync_UsesEventEnvelopeIdsAndSkipsExistingSessions()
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
                    opts.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                    opts.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                    opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    await SeedFirearmsAsync(seedSession, "Rifle", "Pistol", "Shotgun");
                }

                Guid activeSessionId = Guid.CreateVersion7();
                Guid inactiveSessionId = Guid.CreateVersion7();
                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(seedSession, Substitute.For<ILogger>());
                    (await writer.CreateAsync(CreateRangeSessionEvent(activeSessionId, "Rifle"))).IsSuccess
                        .ShouldBeTrue();
                    (await writer.CreateAsync(CreateRangeSessionEvent(inactiveSessionId, "Pistol"))).IsSuccess
                        .ShouldBeTrue();
                }

                await using (IDocumentSession deleteSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(deleteSession, Substitute.For<ILogger>());
                    (await writer.DeleteAsync(inactiveSessionId)).IsSuccess.ShouldBeTrue();
                }

                Guid activeCreationEventId;
                Guid inactiveCreationEventId;
                await using (IQuerySession seedQuery = store.QuerySession())
                {
                    IReadOnlyList<SimpleRangeSession> seededSessions =
                        await seedQuery.Query<SimpleRangeSession>().ToListAsync();
                    activeCreationEventId = seededSessions.Single(session => session.Id == activeSessionId)
                        .CreationEventId;
                    inactiveCreationEventId = seededSessions.Single(session => session.Id == inactiveSessionId)
                        .CreationEventId;
                    activeCreationEventId.ShouldNotBe(Guid.Empty);
                    inactiveCreationEventId.ShouldNotBe(Guid.Empty);
                }

                Guid fisherAssignedEventId;
                await using (IDocumentSession importSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(importSession, Substitute.For<ILogger>());
                    Result<IReadOnlyList<RangeSessionImportOutcome>> importResult =
                        await writer.ImportFromCsvAsync(
                            [
                                new(activeCreationEventId, CreateRangeSessionEvent(Guid.Empty, "Rifle")),
                                new(inactiveCreationEventId, CreateRangeSessionEvent(Guid.Empty, "Pistol")),
                                new(null, CreateRangeSessionEvent(Guid.Empty, "Shotgun"))
                            ]);
                    importResult.IsSuccess.ShouldBeTrue();
                    importResult.Value.Select(outcome => outcome.Imported).ShouldBe([false, false, true]);
                    fisherAssignedEventId = importResult.Value[2].EventId;
                    fisherAssignedEventId.ShouldNotBe(Guid.Empty);

                    Result<IReadOnlyList<RangeSessionImportOutcome>> duplicateResult =
                        await writer.ImportFromCsvAsync(
                            [
                                new(activeCreationEventId, CreateRangeSessionEvent(Guid.Empty, "Rifle")),
                                new(activeCreationEventId, CreateRangeSessionEvent(Guid.Empty, "Rifle"))
                            ]);
                    duplicateResult.IsFailed.ShouldBeTrue();

                    Guid unknownEventId = Guid.CreateVersion7();
                    Result<IReadOnlyList<RangeSessionImportOutcome>> unknownResult =
                        await writer.ImportFromCsvAsync(
                            [new(unknownEventId, CreateRangeSessionEvent(Guid.Empty, "Unknown"))]);
                    unknownResult.IsFailed.ShouldBeTrue();
                }

                await using IQuerySession query = store.QuerySession();
                IReadOnlyList<SimpleRangeSession> sessions = await query.Query<SimpleRangeSession>().ToListAsync();
                sessions.Count.ShouldBe(3);
                SimpleRangeSession createdSession = sessions.Single(session =>
                    session.CreationEventId == fisherAssignedEventId);
                createdSession.Id.ShouldNotBe(Guid.Empty);
                createdSession.Id.ShouldNotBe(fisherAssignedEventId);
                createdSession.IsActive.ShouldBeTrue();
                createdSession.EventDate.Date.ShouldBe(new DateTime(2026, 12, 13));
                sessions.Single(session => session.Id == inactiveSessionId).IsActive.ShouldBeFalse();

                SimpleRangeSession? replayedSession =
                    await query.Events.AggregateStreamAsync<SimpleRangeSession>(createdSession.Id);
                replayedSession.ShouldNotBeNull();
                replayedSession.Id.ShouldBe(createdSession.Id);
                replayedSession.CreationEventId.ShouldBe(fisherAssignedEventId);
                replayedSession.EventDate.Date.ShouldBe(new DateTime(2026, 12, 13));

                int eventCountBeforeRerun;
                await using (IQuerySession beforeRerunQuery = store.QuerySession())
                {
                    eventCountBeforeRerun = await CountRangeSessionEventsAsync(beforeRerunQuery, sessions);
                }

                await using (IDocumentSession rerunSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(rerunSession, Substitute.For<ILogger>());
                    Result<IReadOnlyList<RangeSessionImportOutcome>> rerunResult =
                        await writer.ImportFromCsvAsync(
                            sessions.Select(session => new RangeSessionImportRequest(
                                session.CreationEventId,
                                CreateRangeSessionEvent(Guid.Empty, session.FirearmName))));
                    rerunResult.IsSuccess.ShouldBeTrue();
                    rerunResult.Value.ShouldAllBe(outcome => !outcome.Imported);
                }

                await using IQuerySession afterRerunQuery = store.QuerySession();
                int eventCountAfterRerun = await CountRangeSessionEventsAsync(afterRerunQuery, sessions);
                eventCountAfterRerun.ShouldBe(eventCountBeforeRerun);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }

            static SimpleRangeSessionCreatedFromCli CreateRangeSessionEvent(Guid id, string firearmName) =>
                new(id,
                    id == Guid.Empty ? Guid.Empty : id,
                    Guid.Empty,
                    new DateOnly(2026, 12, 13),
                    firearmName,
                    string.Empty,
                    10,
                    null,
                    null,
                    DateTimeOffset.UtcNow);

            static async Task<int> CountRangeSessionEventsAsync(IQuerySession query,
                                                                 IEnumerable<SimpleRangeSession> sessions)
            {
                int eventCount = 0;
                foreach (SimpleRangeSession session in sessions)
                {
                    eventCount += (await query.Events.FetchStreamAsync(session.Id)).Count;
                }

                return eventCount;
            }
        }

        [Fact]
        public async Task ImportFromCsvAsync_WhenEventStoreIsEmpty_ReimportsRowsWithStaleEventIds()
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
                    opts.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                    opts.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                    opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                    opts.Projections.Add(new FirearmRoundCountProjection(), ProjectionLifecycle.Inline);
                    opts.Schema.For<RoundCountAdjustmentImportIdentity>().UseNumericRevisions();
                    opts.Projections.Add<RoundCountAdjustmentImportIdentityProjection>(ProjectionLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.ExecuteAsync(
                        "CREATE TABLE firearm_round_counts (firearm_name TEXT PRIMARY KEY NOT NULL, round_count INTEGER DEFAULT 0 NOT NULL);");
                }

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    await SeedFirearmsAsync(seedSession, "Rifle", "Pistol");
                }

                Guid staleSessionEventId = Guid.CreateVersion7();
                Guid staleAdjustmentEventId = Guid.CreateVersion7();
                await using (IDocumentSession importSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(importSession, Substitute.For<ILogger>());
                    Result<IReadOnlyList<RangeSessionImportOutcome>> result = await writer.ImportFromCsvAsync(
                        [
                            new(staleSessionEventId, CreateRangeSessionEvent(Guid.Empty, "Rifle", 10)),
                            new(staleAdjustmentEventId, CreateRangeSessionEvent(Guid.Empty, "Pistol", -5))
                        ]);

                    result.IsSuccess.ShouldBeTrue(
                        string.Join(Environment.NewLine, result.Errors.Select(error => error.Message)));
                    result.Value.Select(outcome => outcome.Imported).ShouldBe([true, true]);
                    result.Value.Select(outcome => outcome.Kind).ShouldBe(
                        [RangeSessionImportKind.RangeSession, RangeSessionImportKind.RoundCountAdjustment]);
                    result.Value[0].EventId.ShouldNotBe(staleSessionEventId);
                    result.Value[1].EventId.ShouldNotBe(staleAdjustmentEventId);
                }

                await using IQuerySession query = store.QuerySession();
                (await query.Query<SimpleRangeSession>().ToListAsync()).Count.ShouldBe(1);
                (await query.Query<RoundCountAdjustmentImportIdentity>().ToListAsync()).Count.ShouldBe(1);
                (await query.Events.QueryEventsAsync(new EventQuery { PageSize = 1 })).TotalCount
                    .ShouldBeGreaterThan(0);
            }
            finally
            {
                await DeleteSqliteDatabaseWithRetryAsync(databasePath);
            }

            static SimpleRangeSessionCreatedFromCli CreateRangeSessionEvent(Guid id,
                                                                             string firearmName,
                                                                             int roundsFired) =>
                new(id,
                    Guid.Empty,
                    Guid.Empty,
                    new DateOnly(2026, 12, 16),
                    firearmName,
                    string.Empty,
                    roundsFired,
                    null,
                    null,
                    DateTimeOffset.UtcNow);
        }

        [Fact]
        public async Task DeleteSqliteDatabaseWithRetryAsync_WhenFileRemainsLocked_RethrowsOnWindows()
        {
            if (!OperatingSystem.IsWindows())
            {
                return;
            }

            string databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
            await File.WriteAllTextAsync(databasePath, string.Empty);
            try
            {
                await using (FileStream databaseLock = new(databasePath, FileMode.Open, FileAccess.ReadWrite,
                                 FileShare.None))
                {
                    await Should.ThrowAsync<IOException>(() => DeleteSqliteDatabaseWithRetryAsync(databasePath));
                }
            }
            finally
            {
                if (File.Exists(databasePath))
                {
                    File.Delete(databasePath);
                }
            }
        }

        private static async Task DeleteSqliteDatabaseWithRetryAsync(string databasePath)
        {
            SqliteConnection.ClearAllPools();

            const int maxAttempts = 5;
            TimeSpan retryDelay = TimeSpan.FromMilliseconds(100);
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                try
                {
                    File.Delete(databasePath);
                    return;
                }
                catch (IOException exception) when (IsSqliteFileLock(exception) && attempt < maxAttempts - 1)
                {
                    await Task.Delay(retryDelay);
                }
            }
        }

        private static bool IsSqliteFileLock(IOException exception)
        {
            if (!OperatingSystem.IsWindows())
            {
                return false;
            }

            int errorCode = exception.HResult & 0xFFFF;
            return errorCode is 32 or 33;
        }

        [Fact]
        public async Task UpdateAsync_UpdatesSessionAndRoundAndRangeVisitCounts()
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
                    opts.Schema.For<SimpleRangeSession>().UseNumericRevisions();
                    opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                    opts.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                    opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                    opts.Projections.Add(new FirearmRoundCountProjection(), ProjectionLifecycle.Inline);
                    opts.Projections.Add<RangeVisitProjection>(ProjectionLifecycle.Inline);
                    opts.Projections.Add<RangeSessionModificationProjection>(ProjectionLifecycle.Inline);
                });
                await store.ApplyAllConfiguredChangesToDatabaseAsync();

                await using (SqliteConnection connection = new(connectionString))
                {
                    await connection.ExecuteAsync(
                        """
                        CREATE TABLE range_visit_counts
                        (
                            range_name TEXT PRIMARY KEY NOT NULL,
                            visit_count INTEGER DEFAULT 0 NOT NULL
                        );
                        CREATE TABLE firearm_round_counts
                        (
                            firearm_name TEXT PRIMARY KEY NOT NULL,
                            round_count INTEGER DEFAULT 0 NOT NULL
                        );
                        """);
                }

                await using (IDocumentSession seedSession = store.IdentitySession())
                {
                    await SeedFirearmsAsync(seedSession, "Rifle");
                }

                Guid rangeSessionId = Guid.CreateVersion7();
                DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
                SimpleRangeSessionCreatedFromGui createdEvent = new(
                    rangeSessionId,
                    rangeSessionId,
                    rangeSessionId,
                    new DateOnly(2026, 12, 13),
                    "Rifle",
                    "North Range",
                    12,
                    null,
                    null,
                    occurredUtc);
                await using (IDocumentSession createSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(createSession, Substitute.For<ILogger>());
                    (await writer.CreateAsync(createdEvent)).IsSuccess.ShouldBeTrue();
                }

                SimpleRangeSessionModifiedFromGui modifiedEvent = new(
                    rangeSessionId,
                    rangeSessionId,
                    Guid.Empty,
                    new DateOnly(2026, 12, 13),
                    "Rifle",
                    "North Range",
                    12,
                    "Rifle",
                    "South Range",
                    18,
                    null,
                    null,
                    DateTimeOffset.UtcNow);
                await using (IDocumentSession updateSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(updateSession, Substitute.For<ILogger>());
                    (await writer.UpdateAsync(modifiedEvent)).IsSuccess.ShouldBeTrue();
                }

                SimpleRangeSessionModifiedFromGui retryEvent = modifiedEvent with
                {
                    CausationId = Guid.Empty,
                    OccurredUtc = modifiedEvent.OccurredUtc.AddTicks(1)
                };
                await using (IDocumentSession staleUpdateSession = store.IdentitySession())
                {
                    RangeSessionEventWriter writer = new(staleUpdateSession, Substitute.For<ILogger>());
                    Result staleUpdateResult = await writer.UpdateAsync(retryEvent);
                    staleUpdateResult.IsSuccess.ShouldBeTrue(
                        string.Join(Environment.NewLine, staleUpdateResult.Errors.Select(error => error.Message)));
                }

                await using IQuerySession query = store.QuerySession();
                SimpleRangeSession updatedSession = (await query.Query<SimpleRangeSession>()
                    .Where(x => x.Id == rangeSessionId)
                    .ToListAsync()).Single();
                updatedSession.RangeName.ShouldBe("South Range");
                updatedSession.RoundsFired.ShouldBe(18);
                updatedSession.Modified.ShouldBe(retryEvent.OccurredUtc);
                updatedSession.CausationId.ShouldBe(rangeSessionId);

                await using SqliteConnection countsConnection = new(connectionString);
                int rifleRoundCount = await countsConnection.ExecuteScalarAsync<int>(
                    "SELECT round_count FROM firearm_round_counts WHERE firearm_name = 'Rifle';");
                rifleRoundCount.ShouldBe(18);

                IReadOnlyList<(string RangeName, int VisitCount)> visitCounts =
                    (await countsConnection.QueryAsync<(string RangeName, int VisitCount)>(
                        "SELECT range_name AS RangeName, visit_count AS VisitCount FROM range_visit_counts ORDER BY range_name;"))
                    .AsList();
                visitCounts.ShouldBe([("North Range", 0), ("South Range", 1)]);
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

        [Fact]
        public void GuiEventDateConverter_ReadsLegacyDateTimePayload()
        {
            DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
            string json = System.Text.Json.JsonSerializer.Serialize(new
            {
                Id = Guid.CreateVersion7(),
                CorrelationId = Guid.CreateVersion7(),
                CausationId = Guid.CreateVersion7(),
                EventDate = new DateTime(2026, 12, 13),
                FirearmName = "Rifle",
                RangeName = "",
                RoundsFired = 0,
                AmmoDescription = "",
                Notes = "",
                OccurredUtc = occurredUtc,
                Created = occurredUtc,
                Modified = occurredUtc
            });

            SimpleRangeSessionCreatedFromGui? deserialized =
                System.Text.Json.JsonSerializer.Deserialize<SimpleRangeSessionCreatedFromGui>(json);

            deserialized.ShouldNotBeNull();
            deserialized.Value.EventDate.ShouldBe(new DateOnly(2026, 12, 13));
            deserialized.Value.OccurredUtc.ShouldBe(occurredUtc);
        }

        static async Task<IReadOnlyDictionary<string, Guid>> SeedFirearmsAsync(IDocumentSession session,
                                                                               params string[] names)
        {
            Dictionary<string, Guid> causationIds = new(StringComparer.Ordinal);
            foreach (string name in names)
            {
                Guid causationId = Guid.CreateVersion7();
                FirearmType type = name.StartsWith("shotgun", StringComparison.OrdinalIgnoreCase)
                    ? FirearmType.Shotgun
                    : name.StartsWith("pistol", StringComparison.OrdinalIgnoreCase)
                        ? FirearmType.Pistol
                        : FirearmType.Rifle;
                session.Events.StartStream<Firearm>(Guid.CreateVersion7(),
                    new FirearmCreated(name,
                                       DateTimeOffset.UtcNow,
                                       causationId,
                                       new MlrbId(Guid.CreateVersion7()),
                                       type));
                causationIds.Add(Firearm.NormalizeName(name), causationId);
            }

            await session.SaveChangesAsync();
            return causationIds;
        }

        sealed class AmmoDescriptionRow
        {
            public string FirearmName { get; set; } = string.Empty;
            public string AmmoDescription { get; set; } = string.Empty;
        }
    }
}