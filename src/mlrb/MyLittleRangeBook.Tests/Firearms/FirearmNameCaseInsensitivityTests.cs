using Dapper;
using Fisher;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Firearms
{
    /// <summary>
    ///     The read models keyed by firearm name treat names that differ only in case or surrounding whitespace as the
    ///     same firearm.
    /// </summary>
    public sealed class FirearmNameCaseInsensitivityTests : IAsyncLifetime
    {
        static readonly DateOnly EventDate = new(2026, 12, 15);

        readonly string _connectionString;
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
        DocumentStore   _store        = null!;

        public FirearmNameCaseInsensitivityTests() =>
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

        public async ValueTask InitializeAsync()
        {
            _store = DocumentStore.For(opts =>
                                       {
                                           opts.Connection(_connectionString);
                                           opts.Schema.For<AmmoDescriptionSentence>()
                                               .Identity(x => x.Id)
                                               .IdStrategy(new AmmoDescriptionIdGenerator())
                                               .UseNumericRevisions();
                                           opts.Projections.Add(new FirearmRoundCountProjection(),
                                                                ProjectionLifecycle.Inline);
                                           opts.Projections.Add<RangeSessionModificationProjection>(
                                               ProjectionLifecycle.Inline);
                                           opts.Projections.Add<RangeSessionDeletionProjection>(
                                               ProjectionLifecycle.Inline);
                                           opts.Projections.Add<AmmoDescriptionProjection>(ProjectionLifecycle.Inline);
                                       });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync();

            // These tables are created by the DBUp scripts in production.
            await using SqliteConnection connection = new(_connectionString);
            await connection.ExecuteAsync(
                """
                CREATE TABLE firearm_round_counts
                (
                    firearm_name TEXT PRIMARY KEY NOT NULL,
                    round_count INTEGER DEFAULT 0 NOT NULL
                );
                CREATE TABLE range_visit_counts
                (
                    range_name TEXT PRIMARY KEY NOT NULL,
                    visit_count INTEGER DEFAULT 0 NOT NULL
                );
                CREATE TABLE firearm_ammo_descriptions
                (
                    id TEXT NOT NULL PRIMARY KEY,
                    firearm_name TEXT NOT NULL,
                    ammo_description TEXT NOT NULL
                );
                """);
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

        [Fact]
        public async Task SessionsForDifferentSpellings_AreCountedOnTheFirstSpellingsRow()
        {
            await AppendAsync(Created("Glock 19", 10));
            await AppendAsync(Created("  glock 19 ", 5));
            await AppendAsync(CreatedFromCli("GLOCK 19", 3));

            (await RoundCountsAsync()).ShouldBe(["Glock 19=18"]);
        }

        [Fact]
        public async Task ModifyingASessionWithADifferentSpelling_AdjustsTheSameRow()
        {
            await AppendAsync(Created("Glock 19", 10));

            await AppendAsync(Modified("Glock 19", 10, "glock 19 ", 4));

            (await RoundCountsAsync()).ShouldBe(["Glock 19=4"]);
        }

        [Fact]
        public async Task MovingASessionToAnotherFirearm_MatchesBothNamesIgnoringCase()
        {
            await AppendAsync(Created("Glock 19", 10));
            await AppendAsync(Created("Rifle", 20));

            await AppendAsync(Modified("GLOCK 19", 10, "rifle", 10));

            (await RoundCountsAsync()).ShouldBe(["Glock 19=0", "Rifle=30"]);
        }

        [Fact]
        public async Task DeletingASessionWithADifferentSpelling_DecrementsTheSameRow()
        {
            await AppendAsync(Created("Glock 19", 10));

            await AppendAsync(Deleted(" GLOCK 19", 4));

            (await RoundCountsAsync()).ShouldBe(["Glock 19=6"]);
        }

        [Fact]
        public async Task DeactivatingAFirearm_RemovesEverySpellingsRow()
        {
            await InsertRoundCountRowsAsync(("Glock 19", 10), ("glock 19", 3), ("Rifle", 20));

            await AppendAsync(new FirearmDeactivated("GLOCK 19 ", DateTimeOffset.UtcNow));

            (await RoundCountsAsync()).ShouldBe(["Rifle=20"]);
        }

        [Fact]
        public async Task WhenOlderDataHasSeveralSpellings_OnlyTheOldestRowIsAdjusted()
        {
            await InsertRoundCountRowsAsync(("Glock 19", 10), ("glock 19", 3));

            await AppendAsync(Created("GLOCK 19", 5));

            (await RoundCountsAsync()).ShouldBe(["Glock 19=15", "glock 19=3"]);
        }

        [Fact]
        public async Task AmmoDescriptionsForDifferentSpellings_ShareOneRowAndMatchIgnoringCase()
        {
            await AppendAsync(Created("Glock 19", 10, "115gr FMJ"));
            await AppendAsync(Created(" glock 19 ", 10, "115gr FMJ"));

            await using SqliteConnection connection = new(_connectionString);
            (await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM firearm_ammo_descriptions;")).ShouldBe(1);
            IEnumerable<string> descriptions = await connection.QueryAsync<string>(
                "SELECT ammo_description FROM firearm_ammo_descriptions WHERE firearm_name = @name COLLATE NOCASE;",
                new { name = "GLOCK 19" });
            descriptions.ShouldBe(["115gr FMJ"]);
        }

        static SimpleRangeSessionCreatedFromGui Created(string firearmName, int rounds, string? ammo = null)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionCreatedFromGui(id, id, id, EventDate, firearmName, "", rounds, ammo, null,
                                                        DateTimeOffset.UtcNow);
        }

        static SimpleRangeSessionCreatedFromCli CreatedFromCli(string firearmName, int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionCreatedFromCli(id, id, id, EventDate, firearmName, "", rounds, null, null,
                                                        DateTimeOffset.UtcNow);
        }

        static SimpleRangeSessionModifiedFromGui Modified(string previousFirearmName, int previousRounds,
                                                          string firearmName,         int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionModifiedFromGui(id, id, id, EventDate, previousFirearmName, "",
                                                         previousRounds, firearmName, "", rounds, null, null,
                                                         DateTimeOffset.UtcNow);
        }

        static SimpleRangeSessionDeletedFromGui Deleted(string firearmName, int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionDeletedFromGui(id, id, id, EventDate.ToDateTime(TimeOnly.MinValue),
                                                        firearmName, "", rounds, null, null, DateTimeOffset.UtcNow,
                                                        DateTimeOffset.UtcNow);
        }

        async Task AppendAsync(object @event)
        {
            await using IDocumentSession session = _store.LightweightSession();
            session.Events.StartStream(Guid.CreateVersion7(), @event);
            await session.SaveChangesAsync();
        }

        async Task InsertRoundCountRowsAsync(params (string Name, int Rounds)[] rows)
        {
            await using SqliteConnection connection = new(_connectionString);
            foreach ((string name, int rounds) in rows)
            {
                await connection.ExecuteAsync(
                    "INSERT INTO firearm_round_counts (firearm_name, round_count) VALUES (@name, @rounds);",
                    new { name, rounds });
            }
        }

        async Task<string[]> RoundCountsAsync()
        {
            await using SqliteConnection connection = new(_connectionString);
            IEnumerable<string> rows = await connection.QueryAsync<string>(
                "SELECT firearm_name || '=' || round_count FROM firearm_round_counts ORDER BY rowid;");
            return rows.ToArray();
        }
    }
}
