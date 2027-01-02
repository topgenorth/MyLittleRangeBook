using FluentResults;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Sqlite;
using NSubstitute;
using Serilog;
using Shouldly;

namespace MyLittleRangeBook.Tests.Recipes
{
    /// <summary>
    ///     A temporary database that uses the application's own Fisher registration, with a small cartridge catalog.
    /// </summary>
    sealed class RecipeTestDatabase : IAsyncDisposable
    {
        readonly string          _path = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.CreateVersion7():N}.db");
        readonly ServiceProvider _services;

        public RecipeTestDatabase()
        {
            SqliteHelperExtensions.SetSqlite3ProviderAndInit();
            ConnectionString = new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString();

            ICartridgeCatalogService catalog = Substitute.For<ICartridgeCatalogService>();
            catalog.GetAllAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>())
                   .Returns(_ => Task.FromResult(Result.Ok<IReadOnlyList<CartridgeCatalogItem>>(Cartridges)));

            IConfiguration configuration = new ConfigurationBuilder()
               .AddInMemoryCollection([new("ConnectionStrings:SqliteConnection", ConnectionString)])
               .Build();
            _services = new ServiceCollection()
                       .AddSingleton(Substitute.For<ILogger>())
                       .AddSingleton(catalog)
                       .RegisterFisherForMyLittleRangeBook(configuration)
                       .BuildServiceProvider();
        }

        public string ConnectionString { get; }

        public IServiceScopeFactory Scopes => _services.GetRequiredService<IServiceScopeFactory>();

        public static ILoadDataFileReader LoadDataReader { get; } =
            new LoadDataFileReader(new MyLittleRangeBook.FIT.XeroCsvShotSessionParser(Substitute.For<ILogger>()));

        public static CartridgeCatalogItem SixByFortyFive { get; } = Cartridge("6x45mm");
        public static CartridgeCatalogItem TwoTwoThree { get; } = Cartridge("223 Remington");
        public static CartridgeCatalogItem Retired { get; } = Cartridge("Retired cartridge", false);

        /// <summary>
        ///     The catalog. Replace an item to change it, for example to retire a cartridge.
        /// </summary>
        public List<CartridgeCatalogItem> Cartridges { get; } = [SixByFortyFive, TwoTwoThree, Retired];

        public static RecipeValues Values { get; } = new(
            new RecipeComponents(new ProjectileProduct("Hornady", "V-MAX", new(75m, WeightUnit.Grain)),
                                 new PowderProduct("IMR", "8208 XBR"),
                                 new PrimerProduct("CCI", "BR-4")),
            new RecipeDetails(new(24.3m, WeightUnit.Grain)) { Coal = new(2.260m, LengthUnit.Inch) });

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            await SqliteTestDatabase.DeleteAsync(_path);
        }

        /// <summary>
        ///     Runs with a writer that has its own session, as each command does.
        /// </summary>
        public async Task<T> WriteAsync<T>(Func<IRecipeEventWriter, Task<T>> action)
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<IRecipeEventWriter>());
        }

        public async Task<T> ReadAsync<T>(Func<IRecipeReader, Task<T>> action)
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<IRecipeReader>());
        }

        public async Task<T> WriteFirearmAsync<T>(Func<IFirearmEventWriter, Task<T>> action)
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<IFirearmEventWriter>());
        }

        public async Task<Guid> CreateFirearmAsync(string name = "Tikka", MlrbId? cartridgeId = null)
        {
            Result<Guid> created = await WriteFirearmAsync(writer => writer.CreateAsync(
                name, cartridgeId ?? SixByFortyFive.Id, FirearmType.Rifle, TestContext.Current.CancellationToken));
            created.IsSuccess.ShouldBeTrue(string.Join("; ", created.Errors));
            return created.Value;
        }

        /// <summary>
        ///     Adds a range session for a firearm that already exists.
        /// </summary>
        public async Task<Guid> CreateRangeSessionAsync(DateOnly date, string firearmName = "Tikka")
        {
            // A migration creates this table, and these tests don't run the migrations.
            await ExecuteAsync("CREATE TABLE IF NOT EXISTS firearm_round_counts (firearm_name TEXT PRIMARY KEY NOT NULL, round_count INTEGER DEFAULT 0 NOT NULL);");

            Guid id = Guid.CreateVersion7();
            Result created = await WriteRangeSessionAsync(writer => writer.CreateAsync(
                new SimpleRangeSessionCreatedFromCli(id, id, id, date, firearmName, "North Range", 5, null, null,
                                                     DateTimeOffset.UtcNow), TestContext.Current.CancellationToken));
            created.IsSuccess.ShouldBeTrue(string.Join("; ", created.Errors));
            return id;
        }

        public async Task<Result> WriteRangeSessionAsync(Func<IRangeSessionEventWriter, Task<Result>> action)
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<IRangeSessionEventWriter>());
        }

        public async Task ChangeCartridgeAsync(Guid firearmId, MlrbId cartridgeId)
        {
            Result<DateTimeOffset> updated = await WriteFirearmAsync(writer => writer.UpdateDetailsAsync(
                firearmId, cartridgeId, FirearmType.Rifle, cancellationToken: TestContext.Current.CancellationToken));
            updated.IsSuccess.ShouldBeTrue(string.Join("; ", updated.Errors));
        }

        /// <summary>
        ///     Adds a firearm the way it was recorded before firearms had cartridges.
        /// </summary>
        public async Task<Guid> CreateFirearmWithoutCartridgeAsync(string name)
        {
            Guid firearmId = Guid.CreateVersion7();
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            Fisher.IDocumentSession session = scope.ServiceProvider.GetRequiredService<Fisher.IDocumentSession>();
            session.Events.StartStream<Firearm>(firearmId,
                                                new FirearmCreated(name, DateTimeOffset.UtcNow, Guid.CreateVersion7()));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            return firearmId;
        }

        /// <summary>
        ///     Creates the table that holds attached files, as the migrations do.
        /// </summary>
        public Task CreateMediaAssetsTableAsync() => ExecuteAsync(
            "CREATE TABLE media_assets (image_id TEXT NOT NULL PRIMARY KEY, image_data BLOB NOT NULL);");

        public async Task ExecuteAsync(string sql)
        {
            await using SqliteConnection connection = new(ConnectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        public async Task<T> QueryAsync<T>(Func<Fisher.IQuerySession, Task<T>> action)
        {
            await using AsyncServiceScope scope = _services.CreateAsyncScope();
            return await action(scope.ServiceProvider.GetRequiredService<Fisher.IQuerySession>());
        }

        public async Task<Recipe> CreateAsync(string name = "75gr V-MAX", MlrbId? cartridgeId = null, string? note = null)
        {
            Result<MlrbId> created = await WriteAsync(writer => writer.CreateAsync(
                name, cartridgeId ?? SixByFortyFive.Id, Values, note, TestContext.Current.CancellationToken));
            created.IsSuccess.ShouldBeTrue(string.Join("; ", created.Errors));
            return await LoadAsync(created.Value);
        }

        public async Task<Recipe> LoadAsync(MlrbId id)
        {
            Result<RecipeWithCartridge> found = await ReadAsync(reader => reader.FindAsync(
                id.ToString(), cancellationToken: TestContext.Current.CancellationToken));
            found.IsSuccess.ShouldBeTrue(string.Join("; ", found.Errors));
            return found.Value.Recipe;
        }

        static CartridgeCatalogItem Cartridge(string name, bool isActive = true) =>
            new(new MlrbId(), name, null, [], [], [], null, 0, 0, false, true, isActive);
    }
}
