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

        public static Result Validate(PredictedVelocity velocity) =>
            Result.Merge(Positive(velocity.Velocity, "velocity"),
                         Required(velocity.Source, "source"),
                         Positive(velocity.BarrelLength, "barrel length"));

        /// <param name="velocity">The velocity, with its date filled in.</param>
        /// <param name="today">The latest date that is allowed.</param>
        public static Result Validate(ActualVelocity velocity, DateOnly today) =>
            Result.Merge(Positive(velocity.Average, "velocity"),
                         Result.FailIf(velocity.ShotDate > today, "The date of an actual velocity can't be in the future."),
                         Result.FailIf(velocity.ShotCount < 1, "The shot count must be at least 1."),
                         Result.FailIf(velocity.StandardDeviation < 0, "The standard deviation can't be negative."),
                         Result.FailIf(velocity.ExtremeSpread < 0, "The extreme spread can't be negative."),
                         Result.FailIf(velocity.ShotCount == 1 &&
                                       (velocity.StandardDeviation is not null || velocity.ExtremeSpread is not null),
                                       "One shot has no standard deviation or extreme spread."),
                         Positive(velocity.BarrelLength, "barrel length"),
                         KnownUnit(velocity.Altitude, "altitude"),
                         KnownUnit(velocity.Temperature, "temperature"),
                         Result.FailIf(velocity.Temperature is { } temperature && temperature.Value < AbsoluteZero(temperature.Unit),
                                       "The temperature can't be below absolute zero."),
                         Result.FailIf(velocity.Humidity is < 0 or > 100, "The humidity must be from 0 to 100%."));

        static decimal AbsoluteZero(TemperatureUnit unit) =>
            unit == TemperatureUnit.Celsius ? -273.15m : -459.67m;

        static Result KnownUnit<TUnit>(Measurement<TUnit>? measurement, string name) where TUnit : struct, Enum =>
            Result.FailIf(measurement is not null && !Enum.IsDefined(measurement.Unit),
                          $"The {name} has an unknown unit.");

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
