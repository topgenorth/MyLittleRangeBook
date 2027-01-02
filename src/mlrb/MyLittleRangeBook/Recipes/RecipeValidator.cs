using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     The rules for recipes that need nothing from the database, so that a form or command can check them before it
    ///     saves. <see cref="IRecipeEventWriter" /> applies them to every change, and also checks what it has to read,
    ///     such as whether a name is taken. No rule judges whether a load is safe.
    /// </summary>
    public static class RecipeValidator
    {
        /// <summary>
        ///     The size of the largest file that can be attached.
        /// </summary>
        public const int MaxAttachmentBytes = 25 * 1024 * 1024;

        public static Result ValidateName(string? name) =>
            Result.FailIf(string.IsNullOrWhiteSpace(name), "A recipe name is required.");

        public static Result ValidateNote(string? text) =>
            Result.FailIf(string.IsNullOrWhiteSpace(text), "The text of the note is required.");

        /// <summary>
        ///     Checks a new recipe, apart from whether its name is free and its cartridge can be used.
        /// </summary>
        /// <param name="cartridgeId">The cartridge, or <see cref="MlrbId.Empty" /> if none was given.</param>
        public static Result ValidateNew(string? name, MlrbId cartridgeId, RecipeValues values) =>
            Result.Merge(ValidateName(name),
                         Result.FailIf(cartridgeId == MlrbId.Empty, "A cartridge is required."),
                         Validate(values));

        /// <summary>
        ///     Checks the values of a new revision. It can't use different component products.
        /// </summary>
        /// <param name="current">The values of the current revision.</param>
        /// <param name="values">The new values, normalized.</param>
        public static Result ValidateRevision(RecipeValues current, RecipeValues values) =>
            values.Components == current.Components
                ? Validate(values)
                : Result.Fail("A revision can't change the projectile, powder, or primer. If the load uses a " +
                              "different product, create a variant. If the product was recorded wrongly, correct " +
                              "the recipe.");

        /// <summary>
        ///     Checks that there is a new revision to record a velocity for.
        /// </summary>
        /// <param name="values">The new values, normalized.</param>
        /// <param name="velocity">The velocity to save with the revision, or null for none.</param>
        public static Result ValidateRevisionVelocity(RecipeRevision current, RecipeValues values, PredictedVelocity? velocity) =>
            Result.FailIf(velocity is not null && values.Details == current.Values.Details,
                          $"The load is the same as revision {current.Number}, so there is no new revision for the " +
                          $"velocity. Add the velocity to revision {current.Number} instead.");

        /// <summary>
        ///     Checks that a variant uses a different component product than the revision it is created from.
        /// </summary>
        /// <param name="components">The products of the variant, normalized.</param>
        public static Result ValidateVariantProducts(Recipe           parent,
                                                     RecipeRevision   parentRevision,
                                                     RecipeComponents components) =>
            Result.FailIf(components.IsSameAs(parentRevision.Values.Components),
                          $"A variant needs a different projectile, powder, or primer than revision " +
                          $"{parentRevision.Number} of '{parent.Name}'. To change anything else, revise the recipe.");

        /// <summary>
        ///     Checks that a new recipe can be for a cartridge.
        /// </summary>
        public static Result ValidateCartridge(CartridgeCatalogItem cartridge) =>
            Result.OkIf(cartridge.IsActive,
                        $"Cartridge '{cartridge.Name}' is retired, so it can't be used for a new recipe.");

        /// <summary>
        ///     Checks that a firearm is chambered in exactly the recipe's cartridge.
        /// </summary>
        public static Result ValidateFirearm(Firearm firearm, MlrbId cartridgeId)
        {
            if (firearm.CartridgeId == MlrbId.Empty)
            {
                return Result.Fail($"Firearm '{firearm.Name}' has no cartridge. Set its cartridge before you link it.");
            }

            return Result.OkIf(firearm.CartridgeId == cartridgeId,
                               $"Firearm '{firearm.Name}' is not chambered in exactly the same cartridge as the recipe.");
        }

        public static Result Validate(NewRecipeAttachment attachment)
        {
            bool isHeic = RecipeAttachmentKinds.IsHeic(attachment.FileName, attachment.Bytes);
            return Result.Merge(
                Result.FailIf(string.IsNullOrWhiteSpace(attachment.FileName), "A file name is required."),
                ValidateAttachmentSize(attachment.Bytes.LongLength),
                Result.FailIf(isHeic, "HEIC photos can't be attached yet. Convert the photo to JPEG first."),
                Result.FailIf(!isHeic && attachment.Kind == RecipeAttachmentKind.GroupImage &&
                              RecipeAttachmentKinds.FindImageMediaType(attachment.Bytes) is null,
                              "A group image must be a PNG, JPEG, BMP, or GIF file."));
        }

        /// <summary>
        ///     Checks the size of a file, so that a file that is too large doesn't have to be read.
        /// </summary>
        public static Result ValidateAttachmentSize(long byteLength) =>
            Result.Merge(Result.FailIf(byteLength == 0, "The file is empty."),
                         Result.FailIf(byteLength > MaxAttachmentBytes,
                                       $"The file is larger than {MaxAttachmentBytes / 1024 / 1024} MB."));

        /// <summary>
        ///     Checks that a velocity has the firearm and date of its range session. A velocity without a date fits any.
        /// </summary>
        /// <param name="firearm">The firearm of the velocity.</param>
        public static Result ValidateRangeSession(ActualVelocity velocity, SimpleRangeSession rangeSession, Firearm firearm)
        {
            if (!rangeSession.IsFor(firearm))
            {
                return Result.Fail($"Range session {rangeSession.Id} is for firearm '{rangeSession.FirearmName}', " +
                                   $"not '{firearm.Name}'.");
            }

            DateOnly sessionDate = DateOnly.FromDateTime(rangeSession.EventDate);
            return Result.FailIf(velocity.ShotDate is { } shotDate && shotDate != sessionDate,
                                 $"The date {velocity.ShotDate:yyyy-MM-dd} is not the date of the range session, which " +
                                 $"is {sessionDate:yyyy-MM-dd}.");
        }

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
