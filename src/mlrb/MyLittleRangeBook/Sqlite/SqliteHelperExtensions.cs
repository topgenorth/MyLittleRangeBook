using System.Text.Json.Nodes;
using Dapper;
using Fisher;
using JasperFx.Events.Projections;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;
using MyLittleRangeBook.Recipes;
using SQLitePCL;
using ConfigurationExtensions = MyLittleRangeBook.Config.ConfigurationExtensions;

namespace MyLittleRangeBook.Sqlite
{
    /// <summary>
    ///     Extension methods for setting up SQLite and registering <see cref="ISqliteHelper" /> in the dependency injection
    ///     container.
    /// </summary>
    public static class SqliteHelperExtensions
    {
        /// <summary>
        ///     The name of the default database.
        /// </summary>
        public const string SQLITE_DATABASE_NAME = "mlrb.db";

        /// <summary>
        ///     A function that initializes and ensures the presence of a valid SQLite connection string
        ///     within a JSON-based application settings structure. Operates on a <see cref="JsonNode" />
        ///     root node and updates or creates the necessary connection string entries, ensuring
        ///     readiness for database operations.
        /// </summary>
        public static readonly Func<JsonNode?, Result> SqliteConnectionStringBootStrapper = rootNode =>
                                                                                            {
                                                                                                if (rootNode is not JsonObject rootObject)
                                                                                                {
                                                                                                    return Result.Fail("Root appsettings JSON must be a JSON object.");
                                                                                                }

                                                                                                JsonNode? n1 = rootObject["ConnectionStrings"];
                                                                                                if (n1 == null)
                                                                                                {
                                                                                                    rootObject["ConnectionStrings"] = new JsonObject();
                                                                                                    n1                              = rootObject["ConnectionStrings"];
                                                                                                }

                                                                                                JsonNode? n2 = n1!["SqliteConnection"];
                                                                                                if (n2 is null)
                                                                                                {
                                                                                                    SqliteConnectionStringBuilder builder = new()
                                                                                                                                            {
                                                                                                                                                DataSource = DefaultSqliteDatabaseName(),
                                                                                                                                                Mode       = SqliteOpenMode.ReadWriteCreate,
                                                                                                                                            };

                                                                                                    n1["SqliteConnection"] = $"{builder.ConnectionString}";
                                                                                                }

                                                                                                return Result.Ok();
                                                                                            };


        /// <summary>
        ///     Sets the SQLite3 provider and initializes the SQLite environment.
        ///     This should be called at application startup before any database operations.
        /// </summary>
        // ReSharper disable once MemberCanBePrivate.Global
        public static void SetSqlite3ProviderAndInit()
        {
            raw.SetProvider(new SQLite3Provider_e_sqlite3());
            Batteries.Init();
        }

        /// <summary>
        ///     Determines the full file path for the SQLite database based on the current environment.
        ///     Suffixes the database name with the environment name (e.g., Development) if not in Production.
        /// </summary>
        /// <param name="inferFromEnvironment">
        ///     If set to true, then the database name will be suffixed with the current environment
        ///     name (e.g., Development). Defaults to true.
        /// </param>
        /// <returns>The full path to the SQLite database file.</returns>
        public static string DefaultSqliteDatabaseName(bool inferFromEnvironment = true)
        {
            string fullPath = Path.Combine(ConfigurationExtensions.DefaultUserSettingsDirectory.FullName,
                                           SQLITE_DATABASE_NAME);
            if (inferFromEnvironment)
            {
                fullPath = new FileInfo(fullPath).InjectEnvironmentIntoFileName().FullName;
            }

            if (!OperatingSystem.IsWindows())
            {
                fullPath = fullPath.ToLowerInvariant();
            }

            return fullPath;
        }

        /// <summary>
        ///     Add some custom functions to the SQLite connection.
        /// </summary>
        /// <param name="connection"></param>
        /// <returns></returns>
        public static SqliteConnection AddFunctions(this SqliteConnection connection)
        {
            connection.CreateFunction("nanoid", Guid.CreateVersion7);
            connection.CreateFunction("utcnow", () => DateTimeOffset.UtcNow.ToString("O"));

            return connection;
        }

        public static IServiceCollection RegisterFisherForMyLittleRangeBook(
            this IServiceCollection services, IConfiguration configuration)
        {
            //ConnectionStrings:SqliteConnection
            string connectionString = configuration.GetConnectionString("SqliteConnection")!;

            services.AddFisher(opts =>
                               {
                                   // [TO20260820] https://fisher.jasperfx.net/configuration/hostbuilder#registration-overloads
                                   opts.Connection(connectionString);
                                   opts.Policies.AllDocumentsSoftDeleted();

                                   opts.Schema.For<Cartridge>()
                                       .Metadata(m =>
                                                 {
                                                     m.CreatedAt.Enabled = true;
                                                     m.CreatedAt.MapTo(x => x.Created);
                                                     m.LastModified.MapTo(x => x.Modified);
                                                 })
                                       .Identity(x => x.Id)
                                       .Index(x => x.CommonName)
                                       .UniqueIndex(x => x.Name)
                                       .UseNumericRevisions();

                                   opts.Schema.For<CartridgeCatalogEntry>()
                                       .Identity(x => x.Id)
                                       .UseNumericRevisions();

                                   opts.Schema.For<SimpleRangeSession>()
                                       .Metadata(m =>
                                                 {
                                                     m.CreatedAt.Enabled = true;
                                                     m.CreatedAt.MapTo(x => x.Created);
                                                     m.LastModified.MapTo(x => x.Modified);
                                                     m.CorrelationId.Enabled = true;
                                                     m.CausationId.Enabled   = true;
                                                     m.Headers.Enabled       = true;
                                                 })
                                       .UniqueIndex(x => x.Id)
                                       .Index(x => x.EventDate)
                                       .Index(x => x.FirearmName)
                                       .UseNumericRevisions();

                                   opts.Schema.For<Firearm>()
                                       .Metadata(m =>
                                                 {
                                                     m.CreatedAt.Enabled      = true;
                                                     m.LastModifiedBy.Enabled = true;
                                                     m.CreatedAt.MapTo(x => x.Created);
                                                     m.LastModified.MapTo(x => x.Modified);
                                                     m.CorrelationId.Enabled = true;
                                                     m.CausationId.Enabled   = true;
                                                 })
                                       .UniqueIndex(x => x.NameKey)
                                       .UseNumericRevisions()
                                       ;

                                   opts.Schema.For<RoundCountAdjustmentImportIdentity>().UseNumericRevisions();

                                   opts.Schema.For<Recipe>()
                                       .Metadata(m =>
                                                 {
                                                     m.CreatedAt.Enabled      = true;
                                                     m.LastModifiedBy.Enabled = true;
                                                     m.CreatedAt.MapTo(x => x.Created);
                                                     m.LastModified.MapTo(x => x.Modified);
                                                     m.CorrelationId.Enabled = true;
                                                     m.CausationId.Enabled   = true;
                                                     m.Headers.Enabled       = true;
                                                 })
                                       .Index(x => x.Cartridge.Name)
                                       .Index(x => x.Cartridge.CatalogId)
                                       .UseOptimisticConcurrency();

                                   opts.Schema.For<AmmoDescriptionSentence>()
                                       .Metadata(m =>
                                                 {
                                                     m.CreatedAt.Enabled      = false;
                                                     m.LastModifiedBy.Enabled = false;
                                                     m.CorrelationId.Enabled  = true;
                                                     m.CausationId.Enabled    = true;
                                                 })
                                       .Identity(x => x.Id)
                                       .Index(x => x.AmmoDescription)
                                       .IdStrategy(new AmmoDescriptionIdGenerator())
                                       .UseNumericRevisions();

                                   opts.Projections.Snapshot<SimpleRangeSession>(SnapshotLifecycle.Inline);
                                   opts.Projections.Add<AmmoDescriptionProjection>(ProjectionLifecycle.Inline);

                                   opts.Projections.Snapshot<Firearm>(SnapshotLifecycle.Inline);
                                   opts.Projections.Snapshot<CartridgeCatalogEntry>(SnapshotLifecycle.Inline);
                                   opts.Projections.Add(new FirearmRoundCountProjection(), ProjectionLifecycle.Inline);
                                   opts.Projections.Add<RoundCountAdjustmentImportIdentityProjection>(
                                       ProjectionLifecycle.Inline);
                                   opts.Projections.Add<RangeVisitProjection>(ProjectionLifecycle.Inline);
                                   opts.Projections.Add<RangeSessionModificationProjection>(ProjectionLifecycle.Inline);
                                   opts.Projections.Add<RangeSessionDeletionProjection>(ProjectionLifecycle.Inline);
                               })
                    .ApplyAllDatabaseChangesOnStartup();

            services.TryAddScoped<IRangeSessionEventWriter, RangeSessionEventWriter>();
            services.TryAddScoped<IFirearmEventWriter, FirearmEventWriter>();
            services.TryAddScoped<ICartridgeLegacyMigrationService, CartridgeLegacyMigrationService>();
            services.TryAddSingleton<ICartridgeReferenceCatalogProvider, EmbeddedCartridgeReferenceCatalogProvider>();
            services.TryAddScoped<ICartridgeCatalogService, CartridgeCatalogService>();
            services.TryAddScoped<IRecipeCartridgeCatalogLinker, RecipeCartridgeCatalogLinker>();
            services.TryAddScoped<IImageAssetStore, SqliteImageAssetStore>();
            return services;
        }

        /// <summary>
        ///     Register the necessary things in DI as keyed services.
        /// </summary>
        /// <param name="services">The <see cref="IServiceCollection" /> to add the service to.</param>
        /// <param name="configuration"></param>
        /// <returns>The original <see cref="IServiceCollection" /> for chaining.</returns>
        public static IServiceCollection RegisterMyLittleRangeBookSqlite(this IServiceCollection services,
                                                                         IConfiguration          configuration)
        {
            SetSqlite3ProviderAndInit();

            SqlMapper.AddTypeHandler(typeof(DateTimeOffset),  new SqliteDateTimeOffsetHandler());
            SqlMapper.AddTypeHandler(typeof(DateTimeOffset?), new SqliteDateTimeOffsetHandler());
            SqlMapper.AddTypeHandler(typeof(MlrbId),          new SqliteMlrbIdHandler());

            services.TryAddSingleton(configuration);

            services.TryAddSingleton<ISqliteHelper, SqliteHelper>();
            services.TryAddScoped<IFirearmRoundCountService, SqliteFirearmRoundCountService>();
            services.TryAddSingleton<IFirearmNameKeyRepair, FirearmNameKeyRepair>();


            return services;
        }

        /// <summary>
        ///     Ensures that the given JSON node contains a default SQLite connection string in the "ConnectionStrings" section. If
        ///     the "ConnectionStrings" section or the "SqliteConnection" entry does not exist, they will be created with a default
        ///     connection string that points to a SQLite database file in the user's local application data folder. The method
        ///     returns true if the JSON node was modified (i.e., if the connection string was added), and false if it already
        ///     contained a SQLite connection string. This is useful for bootstrapping an appsettings.json file with a default
        ///     SQLite connection string if one does not already exist.
        /// </summary>
        /// <param name="rootNode"></param>
        /// <returns></returns>
        public static bool EnsureDefaultSqliteConnectionString(this JsonNode? rootNode)
        {
            bool wasUpdated = false;
            rootNode ??= new JsonObject();

            JsonNode? n1 = rootNode["ConnectionStrings"];
            if (n1 == null)
            {
                rootNode["ConnectionStrings"] = new JsonObject();
                n1                            = rootNode["ConnectionStrings"];
            }

            JsonNode? n2 = n1!["SqliteConnection"];
            if (n2 is not null)
            {
                return wasUpdated;
            }

            SqliteConnectionStringBuilder builder = new()
                                                    {
                                                        DataSource = DefaultSqliteDatabaseName(),
                                                        Mode       = SqliteOpenMode.ReadWriteCreate,
                                                    };

            n1["SqliteConnection"] = $"{builder.ConnectionString}";
            wasUpdated             = true;

            return wasUpdated;
        }
    }
}