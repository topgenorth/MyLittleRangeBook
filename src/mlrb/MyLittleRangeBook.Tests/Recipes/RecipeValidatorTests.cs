using FluentResults;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using Shouldly;

namespace MyLittleRangeBook.Tests.Recipes
{
    /// <summary>
    ///     The rules as a form or command uses them, without a database.
    /// </summary>
    public sealed class RecipeValidatorTests
    {
        static RecipeValues Values => RecipeTestDatabase.Values;

        [Fact]
        public void A_new_recipe_reports_everything_that_is_missing_together()
        {
            Result result = RecipeValidator.ValidateNew(
                " ", MlrbId.Empty, Values with { Details = new RecipeDetails(new(0m, WeightUnit.Grain)) });

            result.Errors.Select(error => error.Message).ShouldBe(
            [
                "A recipe name is required.", "A cartridge is required.", "The charge weight must be greater than zero."
            ]);
            RecipeValidator.ValidateNew("Varmint", new MlrbId(), Values).IsSuccess.ShouldBeTrue();
        }

        [Fact]
        public void A_revision_keeps_the_products_and_a_variant_changes_one()
        {
            RecipeValues other = Values with
            {
                Components = Values.Components with { Primer = new PrimerProduct("CCI", "450") }
            };
            RecipeRevision revision = new(1, Values, null, DateTimeOffset.UtcNow);
            Recipe         parent   = new() { Name = "Varmint", Revisions = [revision] };

            RecipeValidator.ValidateRevision(Values, Values).IsSuccess.ShouldBeTrue();
            RecipeValidator.ValidateRevision(Values, other).IsFailed.ShouldBeTrue();
            RecipeValidator.ValidateVariantProducts(parent, revision, other.Components).IsSuccess.ShouldBeTrue();
            RecipeValidator.ValidateVariantProducts(parent, revision, Values.Components).IsFailed.ShouldBeTrue();
        }

        [Fact]
        public void A_cartridge_must_be_active_and_a_firearm_must_match_it()
        {
            MlrbId  cartridgeId = RecipeTestDatabase.SixByFortyFive.Id;
            Firearm firearm     = new() { Name = "Tikka", CartridgeId = cartridgeId };

            RecipeValidator.ValidateCartridge(RecipeTestDatabase.SixByFortyFive).IsSuccess.ShouldBeTrue();
            RecipeValidator.ValidateCartridge(RecipeTestDatabase.Retired).IsFailed.ShouldBeTrue();
            RecipeValidator.ValidateFirearm(firearm, cartridgeId).IsSuccess.ShouldBeTrue();
            RecipeValidator.ValidateFirearm(firearm, RecipeTestDatabase.TwoTwoThree.Id).IsFailed.ShouldBeTrue();
        }
    }
}
