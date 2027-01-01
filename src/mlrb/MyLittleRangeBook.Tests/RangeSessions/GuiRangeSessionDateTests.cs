using System.Text;
using Dapper;
using Fisher;
using FluentResults;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.RangeSessions.GoogleSheets;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    /// <summary>
    ///     Range sessions created in the GUI used to get the date they were recorded, not the date the user entered.
    /// </summary>
    public sealed class GuiRangeSessionDateTests : IAsyncLifetime
    {
        static readonly DateOnly s_eventDate = new(2025, 6, 12);

        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
        readonly string _connectionString;
        readonly ServiceProvider _services;

        public GuiRangeSessionDateTests()
        {
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();
            IConfiguration configuration = new ConfigurationBuilder()
               .AddInMemoryCollection([new("ConnectionStrings:SqliteConnection", _connectionString)])
               .Build();
            _services = new ServiceCollection()
                       .AddSingleton(Substitute.For<ILogger>())
                       .AddSingleton<ISqliteHelper>(new SqliteHelper(Substitute.For<ILogger>(), _connectionString))
                       .RegisterMyLittleRangeBookSqlite(configuration)
                       .RegisterFisherForMyLittleRangeBook(configuration)
                       .BuildServiceProvider();
        }

        static CancellationToken Token => TestContext.Current.CancellationToken;

        public async ValueTask InitializeAsync()
        {
            (await _services.GetRequiredService<ISqliteHelper>().ApplyDbupMigrationsAsync(Token))
               .IsSuccess.ShouldBeTrue();
            await RunAsync<IDocumentSession, bool>(async session =>
            {
                session.Events.StartStream<Firearm>(
                    Guid.CreateVersion7(), new FirearmCreated("Rifle", DateTimeOffset.UtcNow, Guid.CreateVersion7()));
                await session.SaveChangesAsync(Token);
                return true;
            });
        }

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            await SqliteTestDatabase.DeleteAsync(_databasePath);
        }

        [Fact]
        public async Task ASessionCreatedInTheGui_HasTheDateTheUserEntered()
        {
            Guid id = await CreateAsync();

            DateOnly.FromDateTime((await LoadAsync(id)).EventDate).ShouldBe(s_eventDate);
        }

        [Fact]
        public async Task TheCsvExport_HasTheDateTheUserEntered()
        {
            await CreateAsync();
            using MemoryStream output = new();

            await RunAsync<IDocumentSession, int>(
                session => SimpleRangeSessionCsvExporter.ExportAsync(session, output, Token));

            Encoding.UTF8.GetString(output.ToArray()).ShouldContain(",2025-06-12,Rifle,");
        }

        [Fact]
        public async Task TheGoogleSheetsExport_HasTheDateTheUserEntered()
        {
            await CreateAsync();

            Result<IReadOnlyList<GoogleSheetsSyncEventRow>> rows =
                await RunAsync<IDocumentSession, Result<IReadOnlyList<GoogleSheetsSyncEventRow>>>(
                    session => new GoogleSheetsRangeSessionExporter().ExportAsync(session, Token));

            rows.Value.ShouldHaveSingleItem().EventDate.ShouldBe(s_eventDate);
        }

        [Fact]
        public async Task RepairAsync_CorrectsTheDateAndNothingElse()
        {
            Guid id      = await CreateAsync();
            Guid another = await CreateAsync();
            await AddImageAsync(id);
            await StoreWrongDateAsync(id);
            string before        = await ReadRowAsync(id);
            string anotherBefore = await ReadRowAsync(another);
            long   eventsBefore  = await CountEventsAsync();

            Result<int> result = await RepairAsync();

            result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
            result.Value.ShouldBe(1);
            SimpleRangeSession repaired = await LoadAsync(id);
            DateOnly.FromDateTime(repaired.EventDate).ShouldBe(s_eventDate);
            repaired.Images.Count.ShouldBe(1);
            (await ReadRowAsync(id)).ShouldBe(before);
            (await ReadRowAsync(another)).ShouldBe(anotherBefore);
            (await CountEventsAsync()).ShouldBe(eventsBefore);
            (await RepairAsync()).Value.ShouldBe(0);
        }

        [Fact]
        public async Task RepairAsync_KeepsADateTheUserChangedLater()
        {
            Guid id = await CreateAsync();
            Result updated = await RunAsync<IRangeSessionEventWriter, Result>(writer => writer.UpdateAsync(
                new SimpleRangeSessionModifiedFromGui(id, id, id, new DateOnly(2025, 6, 20), "Rifle", "North Range", 10,
                                                      "Rifle", "North Range", 10, null, null, DateTimeOffset.UtcNow),
                Token));
            updated.IsSuccess.ShouldBeTrue(string.Join("; ", updated.Errors));

            (await RepairAsync()).Value.ShouldBe(0);

            DateOnly.FromDateTime((await LoadAsync(id)).EventDate).ShouldBe(new DateOnly(2025, 6, 20));
        }

        [Fact]
        public async Task RepairAsync_DoesNotCreateAMissingDatabase()
        {
            string missing = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
            ILogger logger = Substitute.For<ILogger>();
            GuiRangeSessionDateRepair repair = new(new SqliteHelper(logger, $"Data Source={missing}"), logger);

            (await repair.RepairAsync(Token)).Value.ShouldBe(0);

            File.Exists(missing).ShouldBeFalse();
        }

        [Fact]
        public async Task RepairAsync_IgnoresADatabaseWithoutRangeSessionTables()
        {
            await ExecuteAsync("DROP TABLE IF EXISTS fi_doc_simplerangesession;");

            Result<int> result = await RepairAsync();

            result.IsSuccess.ShouldBeTrue(string.Join("; ", result.Errors));
            result.Value.ShouldBe(0);
        }

        [Fact]
        public async Task RepairAsync_ReturnsAFailureAndChangesNothingWhenTheWriteFails()
        {
            Guid id = await CreateAsync();
            await StoreWrongDateAsync(id);
            await ExecuteAsync("CREATE TRIGGER refuse BEFORE UPDATE ON fi_doc_simplerangesession BEGIN SELECT RAISE(FAIL, 'refused'); END;");

            (await RepairAsync()).IsFailed.ShouldBeTrue();

            (await LoadAsync(id)).EventDate.Year.ShouldBe(2026);
        }

        async Task<Guid> CreateAsync()
        {
            Guid id = Guid.CreateVersion7();
            Result created = await RunAsync<IRangeSessionEventWriter, Result>(writer => writer.CreateAsync(
                new SimpleRangeSessionCreatedFromGui(id, id, id, s_eventDate, "Rifle", "North Range", 10, null, null,
                                                     DateTimeOffset.UtcNow), Token));
            created.IsSuccess.ShouldBeTrue(string.Join("; ", created.Errors));
            return id;
        }

        async Task AddImageAsync(Guid id)
        {
            Result<SimpleRangeSessionImageAdded> added =
                await RunAsync<IRangeSessionEventWriter, Result<SimpleRangeSessionImageAdded>>(
                    writer => writer.AddImageAsync(id, "target.jpg", "image/jpeg", [1, 2, 3], Token));
            added.IsSuccess.ShouldBeTrue(string.Join("; ", added.Errors));
        }

        Task<Result<int>> RepairAsync() =>
            _services.GetRequiredService<IGuiRangeSessionDateRepair>().RepairAsync(Token);

        Task<SimpleRangeSession> LoadAsync(Guid id) =>
            RunAsync<IQuerySession, SimpleRangeSession>(async session =>
                (await session.LoadAsync<SimpleRangeSession>(id, Token)).ShouldNotBeNull());

        /// <summary>
        ///     Stores the kind of date that older versions stored: the time the session was recorded.
        /// </summary>
        Task StoreWrongDateAsync(Guid id) => ExecuteAsync(
            $"UPDATE fi_doc_simplerangesession SET data = json_set(data, '$.eventDate', '2026-12-28T09:59:47.1320076') WHERE id = '{id}';");

        async Task<string> ReadRowAsync(Guid id)
        {
            await using SqliteConnection connection = new(_connectionString);
            return (await connection.ExecuteScalarAsync<string>(
                $"SELECT json_remove(data, '$.eventDate') || revision || last_modified || created_at FROM fi_doc_simplerangesession WHERE id = '{id}';"))
               .ShouldNotBeNull();
        }

        async Task<long> CountEventsAsync()
        {
            await using SqliteConnection connection = new(_connectionString);
            return await connection.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM fi_events;");
        }

        async Task ExecuteAsync(string sql)
        {
            await using SqliteConnection connection = new(_connectionString);
            await connection.ExecuteAsync(sql);
        }

        async Task<T> RunAsync<TService, T>(Func<TService, Task<T>> action) where TService : notnull
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<TService>());
        }
    }
}
