using FluentResults;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     The recipe values that were given on the command line. Null means that the option was left out.
    /// </summary>
    public sealed record RecipeOptions
    {
        static readonly Dictionary<string, Func<RecipeDetails, RecipeDetails>> Clearable =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["uniquetek"]         = details => details with { UniqueTekSetting = null },
                ["coal"]              = details => details with { Coal = null },
                ["cbto"]              = details => details with { Cbto = null },
                ["projectile-length"] = details => details with { ProjectileLength = null },
                ["case-make"]         = details => details with { CaseMake = null },
                ["headstamp"]         = details => details with { Headstamp = null },
                ["case-capacity"]     = details => details with { CaseCapacity = null },
                ["case-length"]       = details => details with { CaseLength = null }
            };

        /// <summary>
        ///     The starting point of a new recipe. The required values are blank or zero, which are refused unless an
        ///     option replaces them.
        /// </summary>
        public static RecipeValues Blank { get; } = new(
            new RecipeComponents(new ProjectileProduct(string.Empty, string.Empty, new(0, WeightUnit.Grain)),
                                 new PowderProduct(string.Empty, string.Empty),
                                 new PrimerProduct(string.Empty, string.Empty)),
            new RecipeDetails(new(0, WeightUnit.Grain)));

        public string?  ProjectileMake       { get; init; }
        public string?  ProjectileModel      { get; init; }
        public decimal? ProjectileWeight     { get; init; }
        public string?  ProjectileWeightUnit { get; init; }
        public string?  PowderMake           { get; init; }
        public string?  PowderType           { get; init; }
        public string?  PrimerMake           { get; init; }
        public string?  PrimerType           { get; init; }
        public decimal? ChargeWeight         { get; init; }
        public string?  ChargeWeightUnit     { get; init; }
        public int?     UniqueTek            { get; init; }
        public decimal? Coal                 { get; init; }
        public string?  CoalUnit             { get; init; }
        public decimal? Cbto                 { get; init; }
        public string?  CbtoUnit             { get; init; }
        public decimal? ProjectileLength     { get; init; }
        public string?  ProjectileLengthUnit { get; init; }
        public string?  CaseMake             { get; init; }
        public string?  Headstamp            { get; init; }
        public decimal? CaseCapacity         { get; init; }
        public string?  CaseCapacityUnit     { get; init; }
        public decimal? CaseLength           { get; init; }
        public string?  CaseLengthUnit       { get; init; }

        /// <summary>
        ///     The options whose values are removed.
        /// </summary>
        public IReadOnlyList<string> Clear { get; init; } = [];

        /// <summary>
        ///     Replaces the values that were given, and keeps the rest. A value given without a unit keeps the unit that
        ///     is already recorded, or uses the default unit if there is none.
        /// </summary>
        public Result<RecipeValues> ApplyTo(RecipeValues current)
        {
            List<string>  errors  = [];
            RecipeDetails details = current.Details;
            foreach (string name in Clear.Select(name => name.Trim()))
            {
                if (!Clearable.TryGetValue(name, out Func<RecipeDetails, RecipeDetails>? clear))
                {
                    errors.Add($"'{name}' can't be cleared. Choose from: {string.Join(", ", Clearable.Keys)}.");
                }
                else if (IsGiven(name))
                {
                    errors.Add($"--{name} can't be both set and cleared.");
                }
                else
                {
                    details = clear(details);
                }
            }

            ProjectileProduct projectile = current.Components.Projectile;
            RecipeComponents components = new(
                new ProjectileProduct(ProjectileMake ?? projectile.Make,
                                      ProjectileModel ?? projectile.Model,
                                      Measure("projectile-weight", ProjectileWeight, ProjectileWeightUnit,
                                              projectile.Weight, errors)!),
                new PowderProduct(PowderMake ?? current.Components.Powder.Make,
                                  PowderType ?? current.Components.Powder.Type),
                new PrimerProduct(PrimerMake ?? current.Components.Primer.Make,
                                  PrimerType ?? current.Components.Primer.Type));
            details = new RecipeDetails(Measure("charge-weight", ChargeWeight, ChargeWeightUnit, details.ChargeWeight,
                                                errors)!)
            {
                UniqueTekSetting = UniqueTek ?? details.UniqueTekSetting,
                Coal             = Measure("coal", Coal, CoalUnit, details.Coal, errors),
                Cbto             = Measure("cbto", Cbto, CbtoUnit, details.Cbto, errors),
                ProjectileLength = Measure("projectile-length", ProjectileLength, ProjectileLengthUnit,
                                           details.ProjectileLength, errors),
                CaseMake         = CaseMake ?? details.CaseMake,
                Headstamp        = Headstamp ?? details.Headstamp,
                CaseCapacity     = Measure("case-capacity", CaseCapacity, CaseCapacityUnit, details.CaseCapacity, errors),
                CaseLength       = Measure("case-length", CaseLength, CaseLengthUnit, details.CaseLength, errors)
            };

            return errors.Count > 0
                ? Result.Fail<RecipeValues>(errors)
                : new RecipeValues(components, details);
        }

        /// <summary>
        ///     Describes the charge weight, COAL, and CBTO that a variant copied from its parent. These affect how much
        ///     pressure the load produces, so a value that was safe in the parent may be unsafe with a different
        ///     projectile, powder, or primer. Values that were given or cleared are left out, because the user chose them.
        /// </summary>
        /// <param name="applied">The result of <see cref="ApplyTo" />.</param>
        public IReadOnlyList<string> CopiedLoadValues(RecipeDetails applied)
        {
            List<string> copied = [];
            if (ChargeWeight is null)
            {
                copied.Add($"charge weight ({applied.ChargeWeight})");
            }

            if (Coal is null && applied.Coal is { } coal)
            {
                copied.Add($"COAL ({coal})");
            }

            if (Cbto is null && applied.Cbto is { } cbto)
            {
                copied.Add($"CBTO ({cbto})");
            }

            return copied;
        }

        bool IsGiven(string name) => name.ToLowerInvariant() switch
        {
            "uniquetek"         => UniqueTek is not null,
            "coal"              => Coal is not null,
            "cbto"              => Cbto is not null,
            "projectile-length" => ProjectileLength is not null,
            "case-make"         => CaseMake is not null,
            "headstamp"         => Headstamp is not null,
            "case-capacity"     => CaseCapacity is not null,
            "case-length"       => CaseLength is not null,
            _                   => false
        };

        /// <summary>
        ///     Combines the value and unit of an option, or adds an error if they don't make a measurement.
        /// </summary>
        /// <param name="current">What is already recorded. It supplies the value or the unit if that wasn't given.</param>
        internal static Measurement<TUnit>? Measure<TUnit>(string              option,
                                                           decimal?            value,
                                                           string?             unit,
                                                           Measurement<TUnit>? current,
                                                           List<string>        errors) where TUnit : struct, Enum
        {
            if (value is null)
            {
                if (unit is not null)
                {
                    errors.Add($"--{option}-unit needs a value: also give --{option}.");
                }

                return current;
            }

            if (unit is null)
            {
                return new Measurement<TUnit>(value.Value, current?.Unit ?? default);
            }

            if (MeasurementUnits.TryParse(unit, out TUnit parsedUnit))
            {
                return new Measurement<TUnit>(value.Value, parsedUnit);
            }

            errors.Add($"'{unit}' is not a unit for --{option}. Choose from: " +
                       string.Join(", ", Enum.GetValues<TUnit>().Select(MeasurementUnits.Symbol)) + ".");
            return current;
        }
    }
}
