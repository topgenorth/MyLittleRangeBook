namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     Refuses missing and impossible values. It makes no judgement about whether a load is safe.
    /// </summary>
    static class RecipeValidator
    {
        public static Result Validate(RecipeValues values)
        {
            RecipeComponents components = values.Components;
            RecipeDetails    details    = values.Details;

            return Result.Merge(Required(components.Projectile.Make, "projectile make"),
                                Required(components.Projectile.Model, "projectile model"),
                                Required(components.Powder.Make, "powder make"),
                                Required(components.Powder.Type, "powder type"),
                                Required(components.Primer.Make, "primer make"),
                                Required(components.Primer.Type, "primer type"),
                                Positive(components.Projectile.Weight, "projectile weight"),
                                Positive(details.ChargeWeight, "charge weight"),
                                Positive(details.Coal, "COAL"),
                                Positive(details.Cbto, "CBTO"),
                                Positive(details.ProjectileLength, "projectile length"),
                                Positive(details.CaseCapacity, "case capacity"),
                                Positive(details.CaseLength, "case length"),
                                Result.FailIf(details.UniqueTekSetting < 0, "The UniqueTek setting can't be negative."),
                                CbtoIsShorterThanCoal(details));
        }

        static Result Required(string text, string name) =>
            Result.FailIf(string.IsNullOrWhiteSpace(text), $"A {name} is required.");

        static Result Positive<TUnit>(Measurement<TUnit>? measurement, string name) where TUnit : struct, Enum
        {
            if (measurement is null)
            {
                return Result.Ok();
            }

            return Enum.IsDefined(measurement.Unit)
                ? Result.FailIf(measurement.Value <= 0, $"The {name} must be greater than zero.")
                : Result.Fail($"The {name} has an unknown unit.");
        }

        static Result CbtoIsShorterThanCoal(RecipeDetails details) =>
            Result.FailIf(details is { Coal: { } coal, Cbto: { } cbto } && cbto.ToInches() >= coal.ToInches(),
                          "The CBTO must be shorter than the COAL.");
    }
}
