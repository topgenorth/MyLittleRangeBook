using Dapper;
using Fisher;
using Fisher.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    ///     Neither app starts a .NET host, so nothing updates Fisher's tables at startup. Fisher updates each table the
    ///     first time a session uses it.
    /// </summary>
    public sealed class FisherSchemaTests : IAsyncLifetime
    {
        const string IndexName = "idx_fi_doc_firearm_name_key";

        readonly string _connectionString;
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");

        public FisherSchemaTests() =>
            _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Pooling = false }
               .ToString();

        static CancellationToken Token => TestContext.Current.CancellationToken;

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync() => await SqliteTestDatabase.DeleteAsync(_databasePath);

        [Fact]
        public async Task AnOutdatedTable_IsUpdatedWhenItIsFirstRead()
        {
            await ReadFirearmsAsync();
            await ExecuteAsync($"DROP INDEX {IndexName}; ALTER TABLE fi_doc_firearm DROP COLUMN correlation_id;");

            await ReadFirearmsAsync();

            (await CountAsync($"SELECT COUNT(*) FROM sqlite_master WHERE name = '{IndexName}';")).ShouldBe(1);
            (await CountAsync("SELECT COUNT(*) FROM pragma_table_info('fi_doc_firearm') WHERE name = 'correlation_id';"))
               .ShouldBe(1);
        }

        [Fact]
        public async Task RawSql_DoesNotUpdateAnOutdatedTable()
        {
            await ReadFirearmsAsync();
            await ExecuteAsync($"DROP INDEX {IndexName};");

            await using (ServiceProvider services = CreateServices())
            {
                await using IQuerySession session = services.GetRequiredService<IDocumentStore>().QuerySession();
                await session.AdvancedSql.QueryAsync<string>("SELECT id FROM fi_doc_firearm;", Token);
            }

            (await CountAsync($"SELECT COUNT(*) FROM sqlite_master WHERE name = '{IndexName}';")).ShouldBe(0);
        }

        // A new store each time, like restarting the app.
        async Task ReadFirearmsAsync()
        {
            await using ServiceProvider services = CreateServices();
            await using IQuerySession session = services.GetRequiredService<IDocumentStore>().QuerySession();
            await session.Query<Firearm>().ToListAsync(Token);
        }

        ServiceProvider CreateServices()
        {
            IConfiguration configuration = new ConfigurationBuilder()
                                          .AddInMemoryCollection(new Dictionary<string, string?>
                                                                 {
                                                                     ["ConnectionStrings:SqliteConnection"] =
                                                                         _connectionString,
                                                                 })
                                          .Build();

            return new ServiceCollection()
                  .AddSingleton(Substitute.For<ILogger>())
                  .RegisterMyLittleRangeBookSqlite(configuration)
                  .RegisterFisherForMyLittleRangeBook(configuration)
                  .BuildServiceProvider();
        }

        async Task ExecuteAsync(string sql)
        {
            await using SqliteConnection connection = new(_connectionString);
            await connection.ExecuteAsync(new CommandDefinition(sql, cancellationToken: Token));
        }

        async Task<int> CountAsync(string sql)
        {
            await using SqliteConnection connection = new(_connectionString);
            return await connection.ExecuteScalarAsync<int>(new CommandDefinition(sql, cancellationToken: Token));
        }
    }
}
