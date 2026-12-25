using System.Text.Json;
using FluentResults;
using Fisher;
using Fisher.Linq;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeCartridgeCatalogLinkerTests : IAsyncLifetime
    {
        readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mlrb-{Guid.NewGuid():N}.db");
        DocumentStore _store = null!;

        public async ValueTask InitializeAsync()
        {
            string connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = _databasePath,
                Pooling = false,
            }.ToString();

            _store = DocumentStore.For(options =>
            {
                options.Connection(connectionString);
                options.Schema.For<Recipe>()
                    .Index(recipe => recipe.Cartridge.Name)
                    .UseOptimisticConcurrency();
            });
            await _store.ApplyAllConfiguredChangesToDatabaseAsync(TestContext.Current.CancellationToken);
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
            }
        }

        [Fact]
        public async Task Backfill_links_only_exact_unique_names_and_is_repeatable()
        {
            MlrbId exactId = new();
            MlrbId ambiguousIdOne = new();
            MlrbId ambiguousIdTwo = new();
            MlrbId prelinkedId = new();
            Recipe[] recipes =
            [
                CreateRecipe("Exact SAAMI"),
            CreateRecipe("Alias Exact"),
            CreateRecipe("Ambiguous"),
            CreateRecipe("Unmatched cartridge"),
            CreateRecipe("exact saami"),
            CreateRecipe("Exact SAAMI", prelinkedId),
        ];
            await StoreRecipesAsync(recipes);

            IReadOnlyList<CartridgeCatalogItem> catalog =
            [
                CatalogItem(exactId, "Exact SAAMI", new CartridgeAlias { Name = "Alias Exact", Kind = CartridgeAliasKind.Common }),
            CatalogItem(ambiguousIdOne, "First designation", new CartridgeAlias { Name = "Ambiguous", Kind = CartridgeAliasKind.Common }),
            CatalogItem(ambiguousIdTwo, "Second designation", new CartridgeAlias { Name = "Ambiguous", Kind = CartridgeAliasKind.Common }),
        ];
            ICartridgeCatalogService catalogService = Substitute.For<ICartridgeCatalogService>();
            catalogService.GetAllAsync(true, Arg.Any<CancellationToken>())
                          .Returns(Task.FromResult(Result.Ok(catalog)));
            await using IDocumentSession session = _store.LightweightSession();
            RecipeCartridgeCatalogLinker linker = new(session, catalogService, Substitute.For<ILogger>());

            Result<RecipeCartridgeCatalogLinkResult> firstRun =
                await linker.BackfillAsync(TestContext.Current.CancellationToken);

            Assert.True(firstRun.IsSuccess, string.Join("; ", firstRun.Errors.Select(error => error.Message)));
            Assert.Equal(2, firstRun.Value.LinkedCount);
            Assert.Equal(1, firstRun.Value.AlreadyLinkedCount);
            Assert.Equal(1, firstRun.Value.AmbiguousCount);
            Assert.Equal(2, firstRun.Value.UnmatchedCount);

            IReadOnlyList<Recipe> storedRecipes = await LoadRecipesAsync();
            Assert.Equal<MlrbId?>(exactId, storedRecipes.Single(recipe => recipe.Id == recipes[0].Id).Cartridge.CatalogId);
            Assert.Equal<MlrbId?>(exactId, storedRecipes.Single(recipe => recipe.Id == recipes[1].Id).Cartridge.CatalogId);
            Assert.Null(storedRecipes.Single(recipe => recipe.Cartridge.Name == "Ambiguous").Cartridge.CatalogId);
            Assert.Null(storedRecipes.Single(recipe => recipe.Cartridge.Name == "Unmatched cartridge").Cartridge.CatalogId);
            Assert.Null(storedRecipes.Single(recipe => recipe.Cartridge.Name == "exact saami").Cartridge.CatalogId);
            Assert.Equal<MlrbId?>(prelinkedId,
                                storedRecipes.Single(recipe => recipe.Id == recipes[5].Id).Cartridge.CatalogId);

            Result<RecipeCartridgeCatalogLinkResult> secondRun =
                await linker.BackfillAsync(TestContext.Current.CancellationToken);

            Assert.True(secondRun.IsSuccess, string.Join("; ", secondRun.Errors.Select(error => error.Message)));
            Assert.Equal(0, secondRun.Value.LinkedCount);
            Assert.Equal(3, secondRun.Value.AlreadyLinkedCount);
            Assert.Equal(1, secondRun.Value.AmbiguousCount);
            Assert.Equal(2, secondRun.Value.UnmatchedCount);
        }

        [Fact]
        public void Cartridge_catalog_id_is_optional_for_legacy_json_and_uses_a_stable_json_name()
        {
            Recipe.CartridgeValues? legacy = JsonSerializer.Deserialize<Recipe.CartridgeValues>("{\"name\":\"Old name\"}");
            Assert.NotNull(legacy);
            Assert.Equal("Old name", legacy.Name);
            Assert.Null(legacy.CatalogId);

            MlrbId id = new();
            string json = JsonSerializer.Serialize(new Recipe.CartridgeValues { Name = "New name", CatalogId = id });
            using JsonDocument document = JsonDocument.Parse(json);

            Assert.Equal(id.ToGuid().ToString(), document.RootElement.GetProperty("catalog_id").GetString());
        }

        async Task StoreRecipesAsync(IEnumerable<Recipe> recipes)
        {
            await using IDocumentSession session = _store.LightweightSession();
            foreach (Recipe recipe in recipes)
            {
                session.Store(recipe);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        async Task<IReadOnlyList<Recipe>> LoadRecipesAsync()
        {
            await using IQuerySession query = _store.QuerySession();
            return await query.Query<Recipe>().ToListAsync(TestContext.Current.CancellationToken);
        }

        static Recipe CreateRecipe(string cartridgeName, MlrbId? catalogId = null)
        {
            MlrbId id = new();
            return new Recipe
            {
                Id = id,
                CorrelationId = id.ToGuid(),
                CausationId = id.ToGuid(),
                Headers = string.Empty,
                Cartridge = new Recipe.CartridgeValues { Name = cartridgeName, CatalogId = catalogId },
                Projectile = new Recipe.ProjecticleValues { Manufacturer = "Maker", Type = "FMJ", Weight = 150, Units = "gr" },
                Powder = new Recipe.PowderValues { Manufacturer = "Maker", Type = "Powder", Weight = 40, Units = "gr", UniqueTekValue = 0 },
                COAL = new Recipe.CoalValues { Value = 1.0m, Unit = "in" },
                CBTO = new Recipe.CbtoValues { Value = 0.8m, Unit = "in" },
                Case = new Recipe.CaseValues
                {
                    TrimLength = 1.0m,
                    TrimLengthUnits = "in",
                    Manufacturer = "Maker",
                    Primer = "Primer",
                },
                Comments = string.Empty,
                Metadata = new Recipe.MetadataValues { OriginalString = string.Empty, Model = "test", RequestTimeSeconds = 0 },
            };
        }

        static CartridgeCatalogItem CatalogItem(MlrbId id, string name, CartridgeAlias alias) =>
            new(id, name, null, [], [alias], [], null, 0, 0, false, true, true);
    }
}