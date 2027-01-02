using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     What was read from a file of reloading software or a chronograph. A value is null if the file doesn't have it,
    ///     or if it can't be read.
    /// </summary>
    /// <param name="Source">The name of the software that made the file.</param>
    public sealed record LoadDataFile(RecipeAttachmentKind Kind, string Source)
    {
        // How much a value can differ from the recipe's before it counts as another value, in grains, grains of water,
        // and inches. Software often stores more digits than people enter.
        const decimal WeightTolerance = 0.05m;
        const decimal LengthTolerance = 0.001m;

        /// <summary>
        ///     The cartridge, as the software names it.
        /// </summary>
        public string? Cartridge { get; init; }

        /// <summary>
        ///     The projectile, as the software describes it. The same applies to the powder and primer.
        /// </summary>
        public string? Projectile { get; init; }

        /// <summary>
        ///     The start of <see cref="Projectile" /> that is the make, if the file tells them apart. The same applies to
        ///     the powder.
        /// </summary>
        public string? ProjectileMake { get; init; }

        public Measurement<WeightUnit>? ProjectileWeight { get; init; }
        public Measurement<LengthUnit>? ProjectileLength { get; init; }
        public string? Powder { get; init; }
        public string? PowderMake { get; init; }
        public Measurement<WeightUnit>? ChargeWeight { get; init; }
        public string? Primer { get; init; }
        public Measurement<LengthUnit>? Coal { get; init; }
        public string? CaseMake { get; init; }
        public Measurement<CaseCapacityUnit>? CaseCapacity { get; init; }
        public Measurement<LengthUnit>? CaseLength { get; init; }
        public Measurement<LengthUnit>? BarrelLength { get; init; }

        /// <summary>
        ///     The muzzle velocity that the software calculated.
        /// </summary>
        public Measurement<VelocityUnit>? PredictedVelocity { get; init; }

        /// <summary>
        ///     What a chronograph measured, or null if the file isn't from a chronograph.
        /// </summary>
        public MeasuredShots? Measured { get; init; }

        /// <summary>
        ///     The names of the values that the file should have, but that can't be read.
        /// </summary>
        public IReadOnlyList<string> Unread { get; init; } = [];

        /// <summary>
        ///     Finds the values that are not the ones of a revision. Values that either of them doesn't have are left out.
        /// </summary>
        /// <remarks>
        ///     Products are compared only by model or type, because software and people write makes in different ways.
        ///     This doesn't compare the cartridge.
        /// </remarks>
        public IReadOnlyList<LoadDataDifference> FindDifferences(RecipeValues values)
        {
            List<LoadDataDifference> differences = [];
            RecipeComponents         components  = values.Components;
            RecipeDetails            details     = values.Details;

            CompareText("Projectile", Projectile, components.Projectile.Model, RecipeText.Describe(components.Projectile));
            Compare("Projectile weight", ProjectileWeight, components.Projectile.Weight, WeightUnit.Grain, WeightTolerance);
            Compare("Projectile length", ProjectileLength, details.ProjectileLength, LengthUnit.Inch, LengthTolerance);
            CompareText("Powder", Powder, components.Powder.Type, RecipeText.Describe(components.Powder));
            Compare("Charge weight", ChargeWeight, details.ChargeWeight, WeightUnit.Grain, WeightTolerance);
            CompareText("Primer", Primer, components.Primer.Type, RecipeText.Describe(components.Primer));
            Compare("COAL", Coal, details.Coal, LengthUnit.Inch, LengthTolerance);
            CompareText("Case make", CaseMake, details.CaseMake, details.CaseMake);
            Compare("Case capacity", CaseCapacity, details.CaseCapacity, CaseCapacityUnit.GrainsOfWater, WeightTolerance);
            Compare("Case length", CaseLength, details.CaseLength, LengthUnit.Inch, LengthTolerance);
            return differences;

            void Compare<TUnit>(string              label,
                                Measurement<TUnit>? inFile,
                                Measurement<TUnit>? inRecipe,
                                TUnit               unit,
                                decimal             tolerance) where TUnit : struct, Enum
            {
                if (inFile is not null && inRecipe is not null && IsDifferent(inFile, inRecipe, unit, tolerance))
                {
                    differences.Add(new LoadDataDifference(label, inFile.ToString(), inRecipe.ToString()));
                }
            }

            void CompareText(string label, string? inFile, string? inRecipe, string? described)
            {
                if (inFile is not null && inRecipe is not null && !Simplify(inFile).Contains(Simplify(inRecipe)))
                {
                    differences.Add(new LoadDataDifference(label, inFile, described!));
                }
            }
        }

        /// <summary>
        ///     Replaces the details that the file has. A detail that is the same, apart from rounding, stays as it was
        ///     recorded.
        /// </summary>
        public RecipeDetails UpdateDetails(RecipeDetails details)
        {
            return details with
            {
                ChargeWeight     = Update(ChargeWeight, details.ChargeWeight, WeightUnit.Grain, WeightTolerance)!,
                Coal             = Update(Coal, details.Coal, LengthUnit.Inch, LengthTolerance),
                ProjectileLength = Update(ProjectileLength, details.ProjectileLength, LengthUnit.Inch, LengthTolerance),
                CaseMake = CaseMake is null || (details.CaseMake is { } make && Simplify(CaseMake).Contains(Simplify(make)))
                    ? details.CaseMake
                    : CaseMake,
                CaseCapacity = Update(CaseCapacity, details.CaseCapacity, CaseCapacityUnit.GrainsOfWater, WeightTolerance),
                CaseLength   = Update(CaseLength, details.CaseLength, LengthUnit.Inch, LengthTolerance)
            };

            static Measurement<TUnit>? Update<TUnit>(Measurement<TUnit>? inFile,
                                                     Measurement<TUnit>? recorded,
                                                     TUnit               unit,
                                                     decimal             tolerance) where TUnit : struct, Enum =>
                inFile is not null && (recorded is null || IsDifferent(inFile, recorded, unit, tolerance)) ? inFile : recorded;
        }

        /// <summary>
        ///     True if the projectile has the weight in the file.
        /// </summary>
        internal bool HasWeightOf(ProjectileProduct projectile) =>
            ProjectileWeight is not null &&
            !IsDifferent(ProjectileWeight, projectile.Weight, WeightUnit.Grain, WeightTolerance);

        static bool IsDifferent<TUnit>(Measurement<TUnit> first,
                                       Measurement<TUnit> second,
                                       TUnit              unit,
                                       decimal            tolerance) where TUnit : struct, Enum =>
            Math.Abs(first.ConvertTo(unit).Value - second.ConvertTo(unit).Value) > tolerance;

        /// <summary>
        ///     Keeps only letters and digits, so that "BL-C(2)" is the same as "BLC2", and "8×57 IS" the same as "8 x 57 IS".
        /// </summary>
        internal static string Simplify(string text) =>
            string.Concat(text.Replace('×', 'x').Where(char.IsLetterOrDigit)).ToLowerInvariant();
    }

    /// <summary>
    ///     The statistics of a chronograph session, exactly as the chronograph reported them.
    /// </summary>
    public sealed record MeasuredShots
    {
        public Measurement<VelocityUnit>? Average { get; init; }

        /// <summary>
        ///     In the same unit as <see cref="Average" />.
        /// </summary>
        public decimal? StandardDeviation { get; init; }

        /// <summary>
        ///     In the same unit as <see cref="Average" />.
        /// </summary>
        public decimal? ExtremeSpread { get; init; }

        public int? ShotCount { get; init; }
        public DateOnly? Date { get; init; }

        /// <summary>
        ///     The title and note of the session.
        /// </summary>
        public string? Note { get; init; }
    }

    /// <summary>
    ///     A value that a file and a revision of a recipe don't agree on.
    /// </summary>
    public sealed record LoadDataDifference(string Label, string InFile, string InRecipe);
}
