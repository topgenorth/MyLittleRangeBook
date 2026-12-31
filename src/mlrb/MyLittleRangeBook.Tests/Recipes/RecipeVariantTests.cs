using FluentResults;
using JasperFx.Events;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.Tests.Recipes
{
    public sealed class RecipeVariantTests : IAsyncDisposable
    {
        static readonly RecipeValues WithVarget = RecipeTestDatabase.Values with
        {
            Components = RecipeTestDatabase.Values.Components with { Powder = new PowderProduct("Hodgdon", "Varget") }
        };

        readonly RecipeTestDatabase _database = new();

        static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

        public ValueTask DisposeAsync() => _database.DisposeAsync();

        [Fact]
        public async Task A_variant_is_a_new_recipe_that_records_its_parent()
        {
            Recipe parent = await _database.CreateAsync("Parent", note: "The parent's note");

            Recipe variant = await CreateAsync(parent, " Varget ", note: " My note ");

            variant.Id.ShouldNotBe(parent.Id);
            variant.Name.ShouldBe("Varget");
            variant.CartridgeId.ShouldBe(parent.CartridgeId);
            variant.Parent.ShouldBe(new RecipeParent(parent.Id, 1));
            variant.Notes.ShouldHaveSingleItem().Content.ShouldBe("My note");
            RecipeRevision revision = variant.Revisions.ShouldHaveSingleItem();
            revision.Number.ShouldBe(1);
            revision.Values.ShouldBe(WithVarget);
            (await EventTypesAsync(variant)).ShouldBe([typeof(RecipeVariantCreated), typeof(RecipeNoteAdded)]);

            Recipe unchanged = await _database.LoadAsync(parent.Id);
            unchanged.Version.ShouldBe(parent.Version);
            unchanged.Parent.ShouldBeNull();
        }

        [Fact]
        public async Task A_variant_can_come_from_an_earlier_revision()
        {
            Recipe parent = await _database.CreateAsync("Parent");
            parent = await ReviseChargeAsync(parent, 24.6m);

            (await CreateAsync(parent, "Varget")).Parent.ShouldBe(new RecipeParent(parent.Id, 1));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public async Task An_unknown_revision_is_refused(int revisionNumber)
        {
            Recipe parent = await _database.CreateAsync("Parent");

            (await TryCreateAsync(parent, "Varget", revisionNumber)).Errors.ShouldHaveSingleItem().Message
                .ShouldBe($"Recipe 'Parent' has no revision {revisionNumber}. Its current revision is 1.");
        }

        [Fact]
        public async Task Each_component_product_can_make_a_variant()
        {
            Recipe           parent     = await _database.CreateAsync("Parent");
            RecipeComponents components = RecipeTestDatabase.Values.Components;
            RecipeComponents[] different =
            [
                components with { Projectile = components.Projectile with { Weight = new(58m, WeightUnit.Grain) } },
                components with { Powder = new PowderProduct("IMR", "4895") },
                components with { Primer = new PrimerProduct("CCI", "400") }
            ];

            foreach ((int index, RecipeComponents changed) in different.Index())
            {
                (await TryCreateAsync(parent, $"Variant {index}", values: WithVarget with { Components = changed }))
                   .IsSuccess.ShouldBeTrue();
            }
        }

        [Fact]
        public async Task A_variant_without_a_different_component_product_is_refused()
        {
            Recipe       parent = await _database.CreateAsync("Parent");
            RecipeValues values = RecipeTestDatabase.Values;
            RecipeValues[] refused =
            [
                values with { Details = values.Details with { ChargeWeight = new(24.6m, WeightUnit.Grain) } },
                values with { Components = values.Components with { Powder = new PowderProduct("imr", " 8208 xbr ") } }
            ];

            foreach (RecipeValues same in refused)
            {
                (await TryCreateAsync(parent, "Variant", values: same)).Errors.ShouldHaveSingleItem().Message
                    .ShouldContain("needs a different projectile, powder, or primer");
            }

            (await _database.ReadAsync(reader => reader.ListAsync(true, CancellationToken))).Value.Count.ShouldBe(1);
        }

        [Fact]
        public async Task The_component_products_are_compared_with_the_chosen_revision()
        {
            Recipe parent = await _database.CreateAsync("Parent");
            parent = await ReviseChargeAsync(parent, 24.6m);
            await _database.WriteAsync(writer => writer.CorrectAsync(parent.Id, parent.Version, WithVarget,
                                                                     CancellationToken));
            parent = await _database.LoadAsync(parent.Id);

            (await TryCreateAsync(parent, "From 2", 2)).IsFailed.ShouldBeTrue();
            (await TryCreateAsync(parent, "From 1", 1)).IsSuccess.ShouldBeTrue();
        }

        [Fact]
        public async Task A_blank_or_taken_name_and_impossible_values_are_refused()
        {
            Recipe parent = await _database.CreateAsync("Parent");
            RecipeValues impossible = WithVarget with
            {
                Details = WithVarget.Details with { ChargeWeight = new(0m, WeightUnit.Grain) }
            };

            (await TryCreateAsync(parent, " ")).Errors[0].Message.ShouldBe("A recipe name is required.");
            (await TryCreateAsync(parent, "PARENT")).Errors[0].Message.ShouldContain("already named 'Parent'");
            (await TryCreateAsync(parent, "Varget", values: impossible)).Errors[0].Message
                                                                        .ShouldContain("charge weight");
        }

        [Fact]
        public async Task A_variant_is_refused_if_its_cartridge_is_retired()
        {
            Recipe parent = await _database.CreateAsync("Parent");
            _database.Cartridges[0] = RecipeTestDatabase.SixByFortyFive with { IsActive = false };

            (await TryCreateAsync(parent, "Varget")).Errors.ShouldHaveSingleItem().Message.ShouldContain("retired");
        }

        [Fact]
        public async Task An_unknown_or_changed_parent_is_refused()
        {
            Recipe unknown = new() { Id = new MlrbId(), Version = 1 };
            (await TryCreateAsync(unknown, "Varget")).Errors.ShouldHaveSingleItem().Message
                                                     .ShouldContain("was not found");

            Recipe parent = await _database.CreateAsync("Parent");
            await ReviseChargeAsync(parent, 24.6m);
            (await TryCreateAsync(parent, "Varget")).Errors.ShouldHaveSingleItem().Message
                                                    .ShouldContain("Open it again");
        }

        [Fact]
        public async Task An_archived_recipe_can_be_a_parent()
        {
            Recipe parent = await _database.CreateAsync("Parent");
            await ArchiveAsync(parent);

            Recipe variant = await CreateAsync(await _database.LoadAsync(parent.Id), "Varget");

            variant.IsArchived.ShouldBeFalse();
        }

        [Fact]
        public async Task Changing_or_archiving_the_parent_does_not_change_the_variant()
        {
            Recipe parent  = await _database.CreateAsync("Parent");
            Recipe variant = await CreateAsync(parent, "Varget");

            parent = await ReviseChargeAsync(parent, 24.6m);
            await ArchiveAsync(parent);

            Recipe after = await _database.LoadAsync(variant.Id);
            after.Version.ShouldBe(variant.Version);
            after.IsArchived.ShouldBeFalse();
            after.CurrentRevision.ShouldBe(variant.CurrentRevision);
        }

        [Fact]
        public async Task A_variant_can_be_revised_and_can_have_its_own_variants()
        {
            Recipe variant = await CreateAsync(await _database.CreateAsync("Parent"), "Varget");
            variant = await ReviseChargeAsync(variant, 25m, WithVarget);
            variant.CurrentRevision.Number.ShouldBe(2);
            variant.Parent.ShouldNotBeNull();

            Recipe second = await CreateAsync(variant, "Second", 2, values: RecipeTestDatabase.Values);

            second.Parent.ShouldBe(new RecipeParent(variant.Id, 2));
        }

        [Fact]
        public async Task FindRelated_returns_the_parent_and_direct_variants_even_if_archived()
        {
            Recipe parent = await _database.CreateAsync("Parent");
            Recipe b      = await CreateAsync(parent, "b");
            Recipe a      = await CreateAsync(parent, "A");
            await CreateAsync(b, "Grandchild", values: RecipeTestDatabase.Values);
            await _database.CreateAsync("Unrelated");
            await ArchiveAsync(a);
            await ArchiveAsync(parent);

            RelatedRecipes ofParent = await RelatedAsync(parent);
            ofParent.Parent.ShouldBeNull();
            ofParent.Variants.Select(recipe => recipe.Name).ShouldBe(["A", "b"]);

            RelatedRecipes ofVariant = await RelatedAsync(b);
            ofVariant.Parent!.Id.ShouldBe(parent.Id);
            ofVariant.Variants.ShouldHaveSingleItem().Name.ShouldBe("Grandchild");
        }

        Task<Result<MlrbId>> TryCreateAsync(Recipe        parent,
                                            string        name,
                                            int           revisionNumber = 1,
                                            string?       note           = null,
                                            RecipeValues? values         = null) =>
            _database.WriteAsync(writer => writer.CreateVariantAsync(parent.Id, parent.Version, revisionNumber, name,
                                                                     values ?? WithVarget, note, CancellationToken));

        async Task<Recipe> CreateAsync(Recipe        parent,
                                       string        name,
                                       int           revisionNumber = 1,
                                       string?       note           = null,
                                       RecipeValues? values         = null)
        {
            Result<MlrbId> created = await TryCreateAsync(parent, name, revisionNumber, note, values);
            created.IsSuccess.ShouldBeTrue(string.Join("; ", created.Errors));
            return await _database.LoadAsync(created.Value);
        }

        async Task<Recipe> ReviseChargeAsync(Recipe recipe, decimal grains, RecipeValues? values = null)
        {
            values ??= RecipeTestDatabase.Values;
            Result<RecipeChange> revised = await _database.WriteAsync(writer => writer.ReviseAsync(
                recipe.Id, recipe.Version,
                values with { Details = values.Details with { ChargeWeight = new(grains, WeightUnit.Grain) } },
                cancellationToken: CancellationToken));
            revised.IsSuccess.ShouldBeTrue(string.Join("; ", revised.Errors));
            return await _database.LoadAsync(recipe.Id);
        }

        async Task ArchiveAsync(Recipe recipe) =>
            (await _database.WriteAsync(writer => writer.ArchiveAsync(recipe.Id, recipe.Version, CancellationToken)))
           .IsSuccess.ShouldBeTrue();

        async Task<RelatedRecipes> RelatedAsync(Recipe recipe) =>
            (await _database.ReadAsync(reader => reader.FindRelatedAsync(recipe, CancellationToken))).Value;

        async Task<IEnumerable<Type>> EventTypesAsync(Recipe recipe)
        {
            IReadOnlyList<IEvent> events = await _database.QueryAsync(session => session.Events.FetchStreamAsync(
                recipe.Id.ToGuid(), token: CancellationToken));
            return events.Select(recipeEvent => recipeEvent.Data.GetType());
        }
    }
}
