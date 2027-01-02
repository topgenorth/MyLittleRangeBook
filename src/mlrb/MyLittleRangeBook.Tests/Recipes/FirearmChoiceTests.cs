using FluentResults;
using MyLittleRangeBook.Recipes;
using Shouldly;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class FirearmChoiceTests : IAsyncDisposable
    {
        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task Linked_firearms_come_first_and_then_those_with_the_same_cartridge()
        {
            await _database.CreateFirearmAsync("Anschutz");
            await _database.CreateFirearmAsync("Zastava");
            await _database.CreateFirearmAsync("Other cartridge", RecipeTestDatabase.TwoTwoThree.Id);
            await _database.CreateFirearmWithoutCartridgeAsync("No cartridge");
            Guid mismatched = await _database.CreateFirearmAsync("Savage");
            await _database.WriteFirearmAsync(writer => writer.DeactivateAsync("Anschutz", null, CancellationToken));
            Recipe recipe = await _database.CreateAsync();
            (await _database.WriteAsync(writer => writer.LinkFirearmAsync(recipe.Id, recipe.Version, mismatched,
                                                                          CancellationToken))).IsSuccess.ShouldBeTrue();
            await _database.ChangeCartridgeAsync(mismatched, RecipeTestDatabase.TwoTwoThree.Id);

            IReadOnlyList<FirearmChoice> choices = await FindAsync(await _database.LoadAsync(recipe.Id));

            choices.Select(RecipeText.Describe).ShouldBe(
            [
                "Savage - MISMATCHED: now chambered in 223 Remington", "Anschutz (inactive) - not linked",
                "Zastava - not linked"
            ]);
        }

        [Fact]
        public async Task Each_firearm_has_its_own_range_sessions_newest_first()
        {
            await _database.CreateFirearmAsync();
            await _database.CreateFirearmAsync("Zastava");
            Guid older   = await _database.CreateRangeSessionAsync(new DateOnly(2026, 5, 1));
            Guid newer   = await _database.CreateRangeSessionAsync(new DateOnly(2026, 6, 1));
            Guid deleted = await _database.CreateRangeSessionAsync(new DateOnly(2026, 7, 1));
            await _database.WriteRangeSessionAsync(writer => writer.DeleteAsync(deleted, CancellationToken));

            IReadOnlyList<FirearmChoice> choices = await FindAsync(await _database.CreateAsync());

            choices[0].RangeSessions.Select(rangeSession => rangeSession.Id).ShouldBe([newer, older]);
            RecipeText.Describe(choices[0].RangeSessions[0]).ShouldBe("2026-06-01, North Range, 5 rounds");
            choices[1].RangeSessions.ShouldBeEmpty();
        }

        async Task<IReadOnlyList<FirearmChoice>> FindAsync(Recipe recipe)
        {
            Result<IReadOnlyList<FirearmChoice>> choices =
                await _database.ReadAsync(reader => reader.FindFirearmChoicesAsync(recipe, CancellationToken));
            choices.IsSuccess.ShouldBeTrue(string.Join("; ", choices.Errors));
            return choices.Value;
        }
    }
}
