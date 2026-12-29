using Dapper;
using Fisher;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Tests.Firearms
{
    /// <summary>
    ///     Recalculating the round counts from the events gives the counts the inline projections would have kept.
    /// </summary>
    public sealed class RecalculateRoundCountTests : IAsyncLifetime
    {
        static readonly DateOnly EventDate = new(2026, 12, 15);

        readonly string _connectionString;
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
        SqliteFirearmRoundCountService _service = null!;
        DocumentStore                  _store   = null!;

        public RecalculateRoundCountTests() =>
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

        public async ValueTask InitializeAsync()
        {
            ILogger logger = Substitute.For<ILogger>();
            SqliteHelper sqliteHelper = new(logger, _connectionString);
            (await sqliteHelper.ApplyDbupMigrationsAsync()).IsSuccess.ShouldBeTrue();

            _store = DocumentStore.For(opts =>
                                       {
                                           opts.Connection(_connectionString);
                                           opts.Projections.Add(new FirearmRoundCountProjection(),
                                                                ProjectionLifecycle.Inline);
                                       });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync();
            _service = new SqliteFirearmRoundCountService(sqliteHelper, _store, logger);
        }

        public async ValueTask DisposeAsync()
        {
            await _store.DisposeAsync();
            await SqliteTestDatabase.DeleteAsync(_databasePath);
        }

        [Fact]
        public async Task WrongCounts_AreCorrectedForEveryFirearmWithoutAddingEvents()
        {
            await AppendAsync(Created("Rifle", 500), Altered("Rifle", -20), Created("Pistol", 50), Created("Shotgun", 5));
            await ExecuteAsync("UPDATE firearm_round_counts SET round_count = 999 WHERE firearm_name <> 'Shotgun';");
            long eventCount = await EventCountAsync();

            (await RecalculateAsync()).ShouldBe([new("Pistol", 999, 50), new("Rifle", 999, 480)]);

            (await RoundCountsAsync()).ShouldBe(["Pistol=50", "Rifle=480", "Shotgun=5"]);
            (await EventCountAsync()).ShouldBe(eventCount);
        }

        [Fact]
        public async Task AMissingCount_IsRestored()
        {
            await AppendAsync(CreatedFromCli(" Rifle ", 30));
            await ExecuteAsync("DELETE FROM firearm_round_counts;");

            (await RecalculateAsync()).ShouldBe([new("Rifle", 0, 30)]);

            (await RoundCountsAsync()).ShouldBe(["Rifle=30"]);
        }

        [Fact]
        public async Task ACountWithoutEvents_IsRemoved()
        {
            await ExecuteAsync("INSERT INTO firearm_round_counts (firearm_name, round_count) VALUES ('Rifle', 12);");

            (await RecalculateAsync()).ShouldBe([new("Rifle", 12, 0)]);

            (await RoundCountsAsync()).ShouldBeEmpty();
        }

        [Fact]
        public async Task Recalculating_AgreesWithTheProjections()
        {
            await AppendAsync(
                Created("Rifle", 100),
                CreatedFromCli(" RIFLE ", 40),
                Created("Pistol", 50),
                Modified("Rifle", 100, "rifle", 80),
                Modified("Rifle", 40, "Pistol", 45),
                Deleted("pistol", 50),
                Altered("Rifle", -7),
                Created("Sold", 60),
                new FirearmDeactivated("sold", DateTimeOffset.UtcNow),
                Deleted("Sold", 20),
                Created("Repaired", 10),
                new FirearmDeactivated("Repaired", DateTimeOffset.UtcNow),
                new FirearmActivated("Repaired", DateTimeOffset.UtcNow),
                Created("Repaired", 3));
            string[] projected = await RoundCountsAsync();
            projected.ShouldBe(["Pistol=45", "Repaired=13", "Rifle=73", "Sold=40"]);

            (await RecalculateAsync()).ShouldBeEmpty();
            (await RoundCountsAsync()).ShouldBe(projected);

            // Rebuilding from nothing gives the same rows, including the spelling of the names.
            await ExecuteAsync("DELETE FROM firearm_round_counts;");
            await RecalculateAsync();
            (await RoundCountsAsync()).ShouldBe(projected);
        }

        [Fact]
        public async Task EventsSavedTogether_AreCountedInTheOrderRecorded()
        {
            // The firearm has no count yet when its session is deleted, so only the new session counts.
            await AppendAsync(Deleted("Rifle", 5), Created("Rifle", 10));

            (await RoundCountsAsync()).ShouldBe(["Rifle=10"]);
            (await RecalculateAsync()).ShouldBeEmpty();
        }

        [Fact]
        public async Task MoreThanOnePageOfEvents_AreAllCounted()
        {
            await AppendAsync(Enumerable.Range(0, 501).Select(_ => Created("Rifle", 1)).ToArray());

            (await RecalculateAsync()).ShouldBeEmpty();

            (await RoundCountsAsync()).ShouldBe(["Rifle=501"]);
        }

        [Fact]
        public async Task WhenStoringFails_NoStoredCountIsChanged()
        {
            await AppendAsync(Created("Pistol", 10), Created("Rifle", 30));
            await ExecuteAsync("""
                               UPDATE firearm_round_counts SET round_count = 99;
                               CREATE TRIGGER fail_insert BEFORE INSERT ON firearm_round_counts
                               WHEN NEW.firearm_name = 'Rifle'
                               BEGIN SELECT RAISE(ABORT, 'nope'); END;
                               """);

            (await _service.RecalculateRoundCountsAsync()).IsFailed.ShouldBeTrue();

            (await RoundCountsAsync()).ShouldBe(["Pistol=99", "Rifle=99"]);
        }

        [Fact]
        public async Task SessionsSavedWhileRecalculating_AreNotLost()
        {
            await AppendAsync(Created("Rifle", 1));

            await Task.WhenAll(
                Task.Run(async () =>
                {
                    for (int i = 0; i < 20; i++)
                    {
                        await AppendAsync(Created("Rifle", 1));
                    }
                }),
                Task.Run(async () =>
                {
                    for (int i = 0; i < 20; i++)
                    {
                        (await RecalculateAsync()).ShouldBeEmpty();
                    }
                }));

            (await RoundCountsAsync()).ShouldBe(["Rifle=21"]);
        }

        async Task<IReadOnlyList<FirearmRoundCountCorrection>> RecalculateAsync() =>
            (await _service.RecalculateRoundCountsAsync()).Value;

        static object Created(string firearmName, int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionCreatedFromGui(id, id, id, EventDate, firearmName, "", rounds, null, null,
                                                        DateTimeOffset.UtcNow);
        }

        static object CreatedFromCli(string firearmName, int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionCreatedFromCli(id, id, id, EventDate, firearmName, "", rounds, null, null,
                                                        DateTimeOffset.UtcNow);
        }

        static object Modified(string previousFirearmName, int previousRounds, string firearmName, int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionModifiedFromGui(id, id, id, EventDate, previousFirearmName, "",
                                                         previousRounds, firearmName, "", rounds, null, null,
                                                         DateTimeOffset.UtcNow);
        }

        static object Deleted(string firearmName, int rounds)
        {
            Guid id = Guid.CreateVersion7();
            return new SimpleRangeSessionDeletedFromGui(id, id, id, EventDate.ToDateTime(TimeOnly.MinValue),
                                                        firearmName, "", rounds, null, null, DateTimeOffset.UtcNow,
                                                        DateTimeOffset.UtcNow);
        }

        static object Altered(string firearmName, int delta)
        {
            Guid id = Guid.CreateVersion7();
            return new FirearmRoundCountAltered(firearmName, id, id, delta, DateTimeOffset.UtcNow, EventDate);
        }

        // One stream, so that the events are recorded in the order given.
        async Task AppendAsync(params object[] events)
        {
            await using IDocumentSession session = _store.LightweightSession();
            session.Events.StartStream(Guid.CreateVersion7(), events);
            await session.SaveChangesAsync();
        }

        async Task<long> EventCountAsync()
        {
            await using IQuerySession session = _store.QuerySession();
            return (await session.Events.QueryEventsAsync(new EventQuery { PageSize = 1 }, CancellationToken.None))
               .TotalCount;
        }

        async Task ExecuteAsync(string sql)
        {
            await using SqliteConnection connection = new(_connectionString);
            await connection.ExecuteAsync(sql);
        }

        async Task<string[]> RoundCountsAsync()
        {
            await using SqliteConnection connection = new(_connectionString);
            return (await connection.QueryAsync<string>(
                "SELECT firearm_name || '=' || round_count FROM firearm_round_counts ORDER BY firearm_name;")).ToArray();
        }
    }
}
