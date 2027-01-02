using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     A specific projectile. Its weight is part of its identity; its measured length is not.
    /// </summary>
    public sealed record ProjectileProduct(string Make, string Model, Measurement<WeightUnit> Weight);

    public sealed record PowderProduct(string Make, string Type);

    public sealed record PrimerProduct(string Make, string Type);

    /// <summary>
    ///     The component products of a recipe. Changing any of them makes a variant, not a revision.
    /// </summary>
    public sealed record RecipeComponents(ProjectileProduct Projectile, PowderProduct Powder, PrimerProduct Primer)
    {
        /// <summary>
        ///     True if these are the same products, even if the names are cased differently.
        /// </summary>
        internal bool IsSameAs(RecipeComponents other) =>
            Projectile.Weight == other.Projectile.Weight &&
            SameText(Projectile.Make, other.Projectile.Make) &&
            SameText(Projectile.Model, other.Projectile.Model) &&
            SameText(Powder.Make, other.Powder.Make) &&
            SameText(Powder.Type, other.Powder.Type) &&
            SameText(Primer.Make, other.Primer.Make) &&
            SameText(Primer.Type, other.Primer.Type);

        static bool SameText(string first, string second) =>
            string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The values of a recipe that a revision can change.
    /// </summary>
    public sealed record RecipeDetails(Measurement<WeightUnit> ChargeWeight)
    {
        /// <summary>
        ///     The setting of the UniqueTek powder bar on a Dillon powder measure.
        /// </summary>
        public int? UniqueTekSetting { get; init; }

        /// <summary>
        ///     Cartridge overall length.
        /// </summary>
        public Measurement<LengthUnit>? Coal { get; init; }

        /// <summary>
        ///     Cartridge base to ogive.
        /// </summary>
        public Measurement<LengthUnit>? Cbto { get; init; }

        public Measurement<LengthUnit>? ProjectileLength { get; init; }
        public string? CaseMake { get; init; }
        public string? Headstamp { get; init; }
        public Measurement<CaseCapacityUnit>? CaseCapacity { get; init; }
        public Measurement<LengthUnit>? CaseLength { get; init; }
    }

    /// <summary>
    ///     Everything that is recorded for one revision of a recipe.
    /// </summary>
    public sealed record RecipeValues(RecipeComponents Components, RecipeDetails Details)
    {
        /// <summary>
        ///     The same values with text trimmed, and blank optional text removed.
        /// </summary>
        public RecipeValues Normalize() => new(
            new RecipeComponents(
                Components.Projectile with
                {
                    Make = Trim(Components.Projectile.Make), Model = Trim(Components.Projectile.Model)
                },
                new PowderProduct(Trim(Components.Powder.Make), Trim(Components.Powder.Type)),
                new PrimerProduct(Trim(Components.Primer.Make), Trim(Components.Primer.Type))),
            Details with { CaseMake = TrimOptional(Details.CaseMake), Headstamp = TrimOptional(Details.Headstamp) });

        static string Trim(string? text) => text?.Trim() ?? string.Empty;

        static string? TrimOptional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
