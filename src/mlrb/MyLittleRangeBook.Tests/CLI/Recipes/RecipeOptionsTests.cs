using FluentResults;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.Recipes;
using MyLittleRangeBook.Tests.Recipes;

namespace MyLittleRangeBook.Tests.CLI.Recipes
{
    public sealed class RecipeOptionsTests
    {
        static readonly RecipeValues Current = RecipeTestDatabase.Values with
        {
            Details = RecipeTestDatabase.Values.Details with
            {
                Coal         = new(57.40m, LengthUnit.Millimeter),
                CaseMake     = "Federal",
                Headstamp    = "FC",
                CaseCapacity = new(31.5m, CaseCapacityUnit.GrainsOfWater)
            }
        };

        [Fact]
        public void Options_left_out_keep_the_current_values() =>
            new RecipeOptions().ApplyTo(Current).Value.ShouldBe(Current);

        [Fact]
        public void A_value_without_a_unit_keeps_the_recorded_unit_or_uses_the_default()
        {
            RecipeDetails details = new RecipeOptions { Coal = 57.5m, Cbto = 1.8m }.ApplyTo(Current).Value.Details;

            details.Coal.ShouldBe(new(57.5m, LengthUnit.Millimeter));
            details.Cbto.ShouldBe(new(1.8m, LengthUnit.Inch));
        }

        [Theory]
        [InlineData("gr", CaseCapacityUnit.GrainsOfWater)]
        [InlineData(" GRH2O ", CaseCapacityUnit.GrainsOfWater)]
        [InlineData("cm3", CaseCapacityUnit.CubicCentimeter)]
        [InlineData("cc", CaseCapacityUnit.CubicCentimeter)]
        public void Units_are_read_by_name(string unit, CaseCapacityUnit expected) =>
            new RecipeOptions { CaseCapacity = 2m, CaseCapacityUnit = unit }
               .ApplyTo(Current).Value.Details.CaseCapacity.ShouldBe(new(2m, expected));

        [Fact]
        public void Grains_of_water_are_shown_as_grH2O() =>
            Current.Details.CaseCapacity!.ToString().ShouldBe("31.5 grH2O");

        [Fact]
        public void Clear_removes_optional_values()
        {
            RecipeDetails details = new RecipeOptions { Clear = ["COAL", " headstamp "] }.ApplyTo(Current).Value.Details;

            details.Coal.ShouldBeNull();
            details.Headstamp.ShouldBeNull();
            details.CaseMake.ShouldBe("Federal");
        }

        [Fact]
        public void Every_optional_value_can_be_cleared()
        {
            RecipeValues full = Current with
            {
                Details = Current.Details with
                {
                    UniqueTekSetting = 42,
                    Cbto             = new(1.8m, LengthUnit.Inch),
                    ProjectileLength = new(0.9m, LengthUnit.Inch),
                    CaseLength       = new(1.7m, LengthUnit.Inch)
                }
            };

            new RecipeOptions
            {
                Clear = ["uniquetek", "coal", "cbto", "projectile-length", "case-make", "headstamp", "case-capacity", "case-length"]
            }.ApplyTo(full).Value.Details.ShouldBe(new RecipeDetails(full.Details.ChargeWeight));
        }

        [Fact]
        public void Mistakes_are_reported_together()
        {
            Result<RecipeValues> result = new RecipeOptions
            {
                CbtoUnit   = "mm",
                CaseLength = 1m, CaseLengthUnit = "furlong",
                Coal       = 2m,
                Clear      = ["charge-weight", "coal"]
            }.ApplyTo(Current);

            result.Errors.Select(error => error.Message).ShouldBe(
            [
                "'charge-weight' can't be cleared. Choose from: uniquetek, coal, cbto, projectile-length, case-make, headstamp, case-capacity, case-length.",
                "--coal can't be both set and cleared.",
                "--cbto-unit needs a value: also give --cbto.",
                "'furlong' is not a unit for --case-length. Choose from: in, mm."
            ]);
        }
    }
}
