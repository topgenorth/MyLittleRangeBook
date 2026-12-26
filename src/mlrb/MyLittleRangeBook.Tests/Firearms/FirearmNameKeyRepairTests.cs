using Dapper;
using Fisher;
using Fisher.Linq;
using FluentResults;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Tests.Firearms
{
    public sealed class FirearmNameKeyRepairTests : IAsyncLifetime
    {
        const string StateSql = """
                                SELECT group_concat(row, '|') FROM (
                                    SELECT id || data || revision || last_modified AS row FROM fi_doc_firearm
                                    UNION ALL SELECT natural_key_value || stream_id FROM fi_natural_key_firearm
                                    UNION ALL SELECT id || version FROM fi_events
                                    ORDER BY 1);
                                """;

        readonly string _connectionString;
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
        DocumentStore   _store        = null!;

        public FirearmNameKeyRepairTests() =>
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

        static CancellationToken Token => TestContext.Current.CancellationToken;

        public async ValueTask InitializeAsync()
        {
            _store = DocumentStore.For(options =>
            {
                options.Connection(_connectionString);
                options.Schema.For<Firearm>().UniqueIndex(firearm => firearm.NameKey).UseNumericRevisions();
                options.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
            });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync(Token);
        }

        public async ValueTask DisposeAsync()
        {
            await _store.DisposeAsync();
            SqliteConnection.ClearAllPools();
            File.Delete(_databasePath);
        }

        [Fact]
        public async Task RepairAsync_MakesOldFirearmsFindableByNameWithoutTouchingAnythingElse()
        {
            Guid armalite = await AddFirearmAsync("Armalite M15A4");
            Guid cz = await AddFirearmAsync("CZ-457");
            await ExecuteAsync("UPDATE fi_natural_key_firearm SET natural_key_value = 'Armalite M15A4' WHERE natural_key_value = 'armalite m15a4';");
            await ExecuteAsync("UPDATE fi_natural_key_firearm SET natural_key_value = 'CZ-457' WHERE natural_key_value = 'cz-457';");
            await ExecuteAsync("UPDATE fi_doc_firearm SET data = json_remove(data, '$.nameKey');");
            await ExecuteAsync("UPDATE fi_doc_firearm SET data = json_set(data, '$.nameKey', '') WHERE json_extract(data, '$.name') = 'Armalite M15A4';");
            (await FindAsync("CZ-457")).IsFailed.ShouldBeTrue();
            const string untouchedSql = """
                                        SELECT group_concat(row, '|') FROM (
                                            SELECT id || json_remove(data, '$.nameKey') || revision || last_modified AS row
                                            FROM fi_doc_firearm
                                            UNION ALL SELECT id || version FROM fi_events
                                            ORDER BY 1);
                                        """;
            string? before = await ScalarAsync(untouchedSql);

            Result<int> result = await CreateRepair().RepairAsync(Token);

            result.Value.ShouldBe(2);
            (await FindAsync("cz-457")).Value.ShouldBe(cz);
            (await FindAsync("ARMALITE M15A4")).Value.ShouldBe(armalite);
            await using IQuerySession query = _store.QuerySession();
            (await query.Query<Firearm>().Where(x => x.NameKey == "cz-457").ToListAsync(Token)).Count.ShouldBe(1);
            (await ScalarAsync(untouchedSql)).ShouldBe(before);
            (await CreateRepair().RepairAsync(Token)).Value.ShouldBe(0);
        }

        [Fact]
        public async Task RepairAsync_LeavesFirearmsWithClashingNamesAlone()
        {
            await AddFirearmAsync("Glock 19");
            await AddFirearmAsync("Other");
            await ExecuteAsync("UPDATE fi_natural_key_firearm SET natural_key_value = 'Glock 19' WHERE natural_key_value = 'glock 19';");
            await ExecuteAsync("UPDATE fi_natural_key_firearm SET natural_key_value = 'GLOCK 19' WHERE natural_key_value = 'other';");
            await ExecuteAsync("UPDATE fi_doc_firearm SET data = json_set(json_remove(data, '$.nameKey'), '$.name', 'GLOCK 19') WHERE json_extract(data, '$.name') = 'Other';");
            string? before = await ScalarAsync(StateSql);

            Result<int> result = await CreateRepair().RepairAsync(Token);

            result.Value.ShouldBe(0);
            (await ScalarAsync(StateSql)).ShouldBe(before);
        }

        [Fact]
        public async Task RepairAsync_RollsBackEverythingWhenAWriteFails()
        {
            await AddFirearmAsync("CZ-457");
            await ExecuteAsync("UPDATE fi_natural_key_firearm SET natural_key_value = 'CZ-457';");
            await ExecuteAsync("UPDATE fi_doc_firearm SET data = json_remove(data, '$.nameKey');");
            await ExecuteAsync("CREATE TRIGGER refuse BEFORE INSERT ON fi_natural_key_firearm BEGIN SELECT RAISE(FAIL, 'refused'); END;");
            string? before = await ScalarAsync(StateSql);

            Result<int> result = await CreateRepair().RepairAsync(Token);

            result.IsFailed.ShouldBeTrue();
            (await ScalarAsync(StateSql)).ShouldBe(before);
        }

        [Fact]
        public async Task RepairAsync_DoesNotCreateAMissingDatabase()
        {
            string missing = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");

            Result<int> result = await CreateRepair($"Data Source={missing}").RepairAsync(Token);

            result.Value.ShouldBe(0);
            File.Exists(missing).ShouldBeFalse();
        }

        [Fact]
        public async Task RepairAsync_IgnoresADatabaseWithoutFirearmTables()
        {
            await ExecuteAsync("DROP TABLE fi_natural_key_firearm;");

            (await CreateRepair().RepairAsync(Token)).Value.ShouldBe(0);
        }

        FirearmNameKeyRepair CreateRepair(string? connectionString = null)
        {
            ILogger logger = Substitute.For<ILogger>();

            return new FirearmNameKeyRepair(new SqliteHelper(logger, connectionString ?? _connectionString), logger);
        }

        async Task<Guid> AddFirearmAsync(string name)
        {
            await using IDocumentSession session = _store.IdentitySession();
            Result<Guid> result = await session.FetchOrStartFirearmAsync(
                name, new MlrbId(Guid.CreateVersion7()), FirearmType.Rifle, Token);
            await session.SaveChangesAsync(Token);

            return result.Value;
        }

        async Task<Result<Guid>> FindAsync(string name)
        {
            await using IDocumentSession session = _store.IdentitySession();

            return await session.FindFirearmAsync(name, Token);
        }

        async Task ExecuteAsync(string sql)
        {
            await using SqliteConnection connection = new(_connectionString);
            await connection.ExecuteAsync(sql);
        }

        async Task<string?> ScalarAsync(string sql)
        {
            await using SqliteConnection connection = new(_connectionString);

            return await connection.ExecuteScalarAsync<string>(sql);
        }
    }
}
