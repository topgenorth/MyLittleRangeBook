using FluentResults;
using JasperFx.Events;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeFirearmLinkTests : IAsyncDisposable
    {
        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task A_recipe_can_have_many_firearms_and_a_firearm_many_recipes()
        {
            Recipe first  = await _database.CreateAsync("First");
            Recipe second = await _database.CreateAsync("Second");
            Guid   tikka  = await _database.CreateFirearmAsync("tikka");
            Guid   cz     = await _database.CreateFirearmAsync("CZ");

            (await LinkAsync(first, tikka)).Value.ShouldBe(new RecipeChange(true, 1));
            (await LinkAsync(await _database.LoadAsync(first.Id), cz)).Value.Changed.ShouldBeTrue();
            (await LinkAsync(second, tikka)).Value.Changed.ShouldBeTrue();

            (await LinksAsync(first.Id)).Select(link => (link.Firearm.Name, link.CartridgeName, link.IsMismatched))
                                        .ShouldBe([("CZ", "6x45mm", false), ("tikka", "6x45mm", false)]);
            (await LinksAsync(second.Id)).ShouldHaveSingleItem().Firearm.Id.ShouldBe(tikka);
        }

        [Fact]
        public async Task A_link_stays_when_the_recipe_is_revised()
        {
            Recipe recipe = await _database.CreateAsync();
            await LinkAsync(recipe, await _database.CreateFirearmAsync());
            recipe = await _database.LoadAsync(recipe.Id);
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Details = RecipeTestDatabase.Values.Details with { ChargeWeight = new(24.6m, WeightUnit.Grain) }
            };

            (await _database.WriteAsync(writer => writer.ReviseAsync(recipe.Id, recipe.Version, values,
                                                                     cancellationToken: CancellationToken)))
               .Value.RevisionNumber.ShouldBe(2);

            (await LinksAsync(recipe.Id)).Count.ShouldBe(1);
        }

        [Fact]
        public async Task A_variant_does_not_copy_the_links()
        {
            Recipe parent = await _database.CreateAsync();
            await LinkAsync(parent, await _database.CreateFirearmAsync());
            parent = await _database.LoadAsync(parent.Id);
            RecipeValues values = RecipeTestDatabase.Values with
            {
                Components = RecipeTestDatabase.Values.Components with { Powder = new PowderProduct("IMR", "4895") }
            };

            Result<MlrbId> variant = await _database.WriteAsync(writer => writer.CreateVariantAsync(
                parent.Id, parent.Version, 1, "Variant", values, cancellationToken: CancellationToken));

            (await LinksAsync(variant.Value)).ShouldBeEmpty();
        }

        [Fact]
        public async Task An_inactive_firearm_can_be_linked()
        {
            Recipe recipe    = await _database.CreateAsync();
            Guid   firearmId = await _database.CreateFirearmAsync("Tikka");
            await _database.WriteFirearmAsync(writer => writer.DeactivateAsync("Tikka", null, CancellationToken));

            (await LinkAsync(recipe, firearmId)).Value.Changed.ShouldBeTrue();

            (await LinksAsync(recipe.Id)).ShouldHaveSingleItem().Firearm.IsActive.ShouldBeFalse();
        }

        [Fact]
        public async Task A_firearm_that_is_unknown_or_has_another_or_no_cartridge_is_refused()
        {
            Recipe recipe = await _database.CreateAsync();
            Guid   other  = await _database.CreateFirearmAsync("AR-15", RecipeTestDatabase.TwoTwoThree.Id);
            Guid   none   = await _database.CreateFirearmWithoutCartridgeAsync("Old");

            await ShouldRefuseAsync(Guid.CreateVersion7(), "was not found");
            await ShouldRefuseAsync(other, "'AR-15' is not chambered in exactly the same cartridge");
            await ShouldRefuseAsync(none, "'Old' has no cartridge");
            (await EventTypesAsync(recipe)).ShouldBe([typeof(RecipeCreated)]);

            async Task ShouldRefuseAsync(Guid firearmId, string expected) =>
                (await LinkAsync(recipe, firearmId)).Errors.ShouldHaveSingleItem().Message.ShouldContain(expected);
        }

        [Fact]
        public async Task Linking_twice_or_unlinking_a_firearm_that_is_not_linked_records_nothing()
        {
            Recipe recipe    = await _database.CreateAsync();
            Guid   firearmId = await _database.CreateFirearmAsync();

            (await UnlinkAsync(recipe, firearmId)).Value.ShouldBe(new RecipeChange(false, 1));
            await LinkAsync(recipe, firearmId);
            recipe = await _database.LoadAsync(recipe.Id);
            (await LinkAsync(recipe, firearmId)).Value.ShouldBe(new RecipeChange(false, 1));

            (await EventTypesAsync(recipe)).ShouldBe([typeof(RecipeCreated), typeof(RecipeLinkedToFirearm)]);
        }

        [Fact]
        public async Task An_unlinked_firearm_can_be_linked_again()
        {
            Recipe recipe    = await _database.CreateAsync();
            Guid   firearmId = await _database.CreateFirearmAsync();
            await LinkAsync(recipe, firearmId);

            (await UnlinkAsync(await _database.LoadAsync(recipe.Id), firearmId)).Value.Changed.ShouldBeTrue();
            (await LinksAsync(recipe.Id)).ShouldBeEmpty();

            (await LinkAsync(await _database.LoadAsync(recipe.Id), firearmId)).Value.Changed.ShouldBeTrue();
            (await LinksAsync(recipe.Id)).Count.ShouldBe(1);
        }

        [Fact]
        public async Task A_link_is_kept_and_mismatched_after_the_firearms_cartridge_changes()
        {
            Recipe recipe    = await _database.CreateAsync();
            Guid   firearmId = await _database.CreateFirearmAsync();
            await LinkAsync(recipe, firearmId);

            await _database.ChangeCartridgeAsync(firearmId, RecipeTestDatabase.TwoTwoThree.Id);

            FirearmLink link = (await LinksAsync(recipe.Id)).ShouldHaveSingleItem();
            link.IsMismatched.ShouldBeTrue();
            link.CartridgeName.ShouldBe("223 Remington");
            recipe = await _database.LoadAsync(recipe.Id);
            recipe.Version.ShouldBe(2);
            (await LinkAsync(recipe, firearmId)).Value.Changed.ShouldBeFalse();

            await _database.ChangeCartridgeAsync(firearmId, RecipeTestDatabase.SixByFortyFive.Id);
            (await LinksAsync(recipe.Id)).ShouldHaveSingleItem().IsMismatched.ShouldBeFalse();

            await _database.ChangeCartridgeAsync(firearmId, RecipeTestDatabase.TwoTwoThree.Id);
            (await UnlinkAsync(recipe, firearmId)).Value.Changed.ShouldBeTrue();
        }

        [Fact]
        public async Task An_archived_or_changed_recipe_refuses_linking_and_unlinking()
        {
            Recipe created = await _database.CreateAsync();
            Guid   linked  = await _database.CreateFirearmAsync("Linked");
            Guid   other   = await _database.CreateFirearmAsync("Other");
            await LinkAsync(created, linked);

            await ShouldRefuseAsync(created, "Open it again");

            Recipe recipe = await _database.LoadAsync(created.Id);
            await _database.WriteAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version, CancellationToken));
            await ShouldRefuseAsync(await _database.LoadAsync(created.Id), "archived");

            (await LinksAsync(created.Id)).ShouldHaveSingleItem().Firearm.Id.ShouldBe(linked);

            async Task ShouldRefuseAsync(Recipe target, string expected)
            {
                (await LinkAsync(target, other)).Errors.ShouldHaveSingleItem().Message.ShouldContain(expected);
                (await UnlinkAsync(target, linked)).Errors.ShouldHaveSingleItem().Message.ShouldContain(expected);
            }
        }

        [Fact]
        public async Task FindFirearm_uses_the_name_or_id()
        {
            Guid firearmId = await _database.CreateFirearmAsync("Tikka");

            (await FindAsync(" TIKKA ")).Value.Id.ShouldBe(firearmId);
            (await FindAsync(firearmId.ToString())).Value.Id.ShouldBe(firearmId);
            (await FindAsync("Other")).Errors.ShouldHaveSingleItem().Message.ShouldBe("Firearm 'Other' was not found.");
            (await FindAsync(" ")).Errors.ShouldHaveSingleItem().Message.ShouldContain("required");

            Task<Result<Firearm>> FindAsync(string firearm) =>
                _database.ReadAsync(reader => reader.FindFirearmAsync(firearm, CancellationToken));
        }

        [Fact]
        public async Task FindFirearm_prefers_an_id_over_another_firearms_name()
        {
            Guid a = await _database.CreateFirearmAsync("A");
            await _database.CreateFirearmAsync(a.ToString());

            Result<Firearm> found =
                await _database.ReadAsync(reader => reader.FindFirearmAsync(a.ToString(), CancellationToken));

            found.Value.Id.ShouldBe(a);
        }

        [Fact]
        public async Task FindFirearm_finds_a_name_that_only_looks_like_an_id()
        {
            string name      = Guid.CreateVersion7().ToString();
            Guid   firearmId = await _database.CreateFirearmAsync(name);

            Result<Firearm> found =
                await _database.ReadAsync(reader => reader.FindFirearmAsync(name, CancellationToken));

            found.Value.Id.ShouldBe(firearmId);
        }

        Task<Result<RecipeChange>> LinkAsync(Recipe recipe, Guid firearmId) =>
            _database.WriteAsync(writer => writer.LinkFirearmAsync(recipe.Id, recipe.Version, firearmId,
                                                                   CancellationToken));

        Task<Result<RecipeChange>> UnlinkAsync(Recipe recipe, Guid firearmId) =>
            _database.WriteAsync(writer => writer.UnlinkFirearmAsync(recipe.Id, recipe.Version, firearmId,
                                                                     CancellationToken));

        async Task<IReadOnlyList<FirearmLink>> LinksAsync(MlrbId recipeId)
        {
            Recipe recipe = await _database.LoadAsync(recipeId);
            Result<IReadOnlyList<FirearmLink>> links =
                await _database.ReadAsync(reader => reader.FindFirearmLinksAsync(recipe, CancellationToken));
            links.IsSuccess.ShouldBeTrue(string.Join("; ", links.Errors));
            return links.Value;
        }

        async Task<IEnumerable<Type>> EventTypesAsync(Recipe recipe)
        {
            IReadOnlyList<IEvent> events = await _database.QueryAsync(session => session.Events.FetchStreamAsync(
                recipe.Id.ToGuid(), token: CancellationToken));
            return events.Select(recipeEvent => recipeEvent.Data.GetType());
        }
    }
}
