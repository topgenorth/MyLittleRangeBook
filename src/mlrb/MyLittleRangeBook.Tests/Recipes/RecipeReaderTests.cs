using FluentResults;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeReaderTests : IAsyncDisposable
    {
        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task List_hides_archived_recipes_by_default_and_sorts_by_cartridge_then_name()
        {
            await _database.CreateAsync("b");
            await _database.CreateAsync("A");
            await _database.CreateAsync("Z", RecipeTestDatabase.TwoTwoThree.Id);
            Recipe archived = await _database.CreateAsync("Archived");
            await _database.WriteAsync(writer => writer.ArchiveAsync(archived.Id, archived.Version, CancellationToken));

            (await NamesAsync(false)).ShouldBe(["223 Remington: Z", "6x45mm: A", "6x45mm: b"]);
            (await NamesAsync(true)).ShouldBe(["223 Remington: Z", "6x45mm: A", "6x45mm: Archived", "6x45mm: b"]);

            async Task<IEnumerable<string>> NamesAsync(bool includeArchived)
            {
                Result<IReadOnlyList<RecipeWithCartridge>> result =
                    await _database.ReadAsync(reader => reader.ListAsync(includeArchived, CancellationToken));
                return result.Value.Select(item => $"{item.CartridgeName}: {item.Recipe.Name}");
            }
        }

        [Fact]
        public async Task Find_uses_the_id_or_the_name_with_its_cartridge()
        {
            Recipe recipe = await _database.CreateAsync("Varmint");
            await _database.CreateAsync("Varmint", RecipeTestDatabase.TwoTwoThree.Id);

            (await FindAsync(recipe.Id.ToString())).Value.Recipe.Id.ShouldBe(recipe.Id);
            (await FindAsync(recipe.Id.ToGuid().ToString())).Value.Recipe.Id.ShouldBe(recipe.Id);
            (await FindAsync(" VARMINT ", " 6X45MM ")).Value.Recipe.Id.ShouldBe(recipe.Id);
            (await FindAsync("Varmint", RecipeTestDatabase.SixByFortyFive.Id.ToString())).Value.Recipe.Id
                                                                                         .ShouldBe(recipe.Id);
        }

        [Theory]
        [InlineData(null, null, "required")]
        [InlineData("Varmint", null, "also give its cartridge")]
        [InlineData("Varmint", "6x45mm", "No recipe for 6x45mm is named 'Varmint'")]
        [InlineData("Varmint", "9mm", "Cartridge '9mm' was not found")]
        [InlineData("Varmint", "remington", "Similar cartridges: '223 Remington'.")]
        public async Task Find_explains_why_nothing_was_found(string? recipe, string? cartridge, string expected) =>
            (await FindAsync(recipe, cartridge)).Errors.ShouldHaveSingleItem().Message.ShouldContain(expected);

        [Fact]
        public async Task FindCartridge_asks_for_an_id_when_a_name_is_ambiguous()
        {
            CartridgeCatalogItem twin = RecipeTestDatabase.SixByFortyFive with { Id = new MlrbId() };
            _database.Cartridges.Add(twin);

            Result<CartridgeCatalogItem> result =
                await _database.ReadAsync(reader => reader.FindCartridgeAsync("6x45mm", CancellationToken));

            result.Errors.ShouldHaveSingleItem().Message.ShouldContain(twin.Id.ToString());
        }

        [Fact]
        public async Task FindCartridge_prefers_an_id_over_another_cartridges_name()
        {
            MlrbId id = RecipeTestDatabase.SixByFortyFive.Id;
            _database.Cartridges.Add(RecipeTestDatabase.TwoTwoThree with { Id = new MlrbId(), Name = id.ToString() });
            _database.Cartridges.Add(
                RecipeTestDatabase.TwoTwoThree with { Id = new MlrbId(), Name = id.ToGuid().ToString() });

            foreach (string text in new[] { id.ToString(), id.ToGuid().ToString() })
            {
                Result<CartridgeCatalogItem> found =
                    await _database.ReadAsync(reader => reader.FindCartridgeAsync(text, CancellationToken));

                found.Value.Id.ShouldBe(id);
            }
        }

        [Fact]
        public async Task FindCartridge_finds_a_name_that_only_looks_like_an_id()
        {
            CartridgeCatalogItem cartridge =
                RecipeTestDatabase.TwoTwoThree with { Id = new MlrbId(), Name = new MlrbId().ToString() };
            _database.Cartridges.Add(cartridge);

            Result<CartridgeCatalogItem> found =
                await _database.ReadAsync(reader => reader.FindCartridgeAsync(cartridge.Name, CancellationToken));

            found.Value.Id.ShouldBe(cartridge.Id);
        }

        Task<Result<RecipeWithCartridge>> FindAsync(string? recipe, string? cartridge = null) =>
            _database.ReadAsync(reader => reader.FindAsync(recipe, cartridge, CancellationToken));
    }
}
