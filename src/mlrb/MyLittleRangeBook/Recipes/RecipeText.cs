using System.Globalization;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Recipes
{
    /// <param name="Value">Empty if the value isn't recorded.</param>
    public sealed record RecipeValueText(string Label, string Value);

    /// <param name="Details">One line for each recorded detail.</param>
    public sealed record VelocityText(
        int                   Number,
        int                   RevisionNumber,
        string                Kind,
        string                Velocity,
        string                Date,
        IReadOnlyList<string> Details);

    /// <param name="Revision">The revision number, or "Whole recipe".</param>
    /// <param name="Date">When it was added.</param>
    public sealed record AttachmentText(
        int    Number,
        string Revision,
        string Kind,
        string FileName,
        string Size,
        string Date,
        string Note);

    /// <summary>
    ///     Describes recipes in the same words everywhere they are shown.
    /// </summary>
    public static class RecipeText
    {
        public static string Describe(ProjectileProduct projectile) =>
            $"{projectile.Make} {projectile.Model} {projectile.Weight}";

        public static string Describe(PowderProduct powder) => $"{powder.Make} {powder.Type}";

        public static string Describe(PrimerProduct primer) => $"{primer.Make} {primer.Type}";

        /// <summary>
        ///     Every value, always in the same order, including the ones that aren't recorded.
        /// </summary>
        public static IReadOnlyList<RecipeValueText> Describe(RecipeValues values)
        {
            RecipeDetails details = values.Details;
            return
            [
                new("Projectile", Describe(values.Components.Projectile)),
                new("Projectile length", details.ProjectileLength?.ToString() ?? string.Empty),
                new("Powder", Describe(values.Components.Powder)),
                new("Charge weight", details.ChargeWeight.ToString()),
                new("UniqueTek setting", details.UniqueTekSetting?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
                new("Primer", Describe(values.Components.Primer)),
                new("COAL", details.Coal?.ToString() ?? string.Empty),
                new("CBTO", details.Cbto?.ToString() ?? string.Empty),
                new("Case make", details.CaseMake ?? string.Empty),
                new("Headstamp", details.Headstamp ?? string.Empty),
                new("Case capacity", details.CaseCapacity?.ToString() ?? string.Empty),
                new("Case length", details.CaseLength?.ToString() ?? string.Empty)
            ];
        }

        public static string Describe(FirearmLink link) =>
            NameAndStatus(link.Firearm) +
            (link.IsMismatched ? $" - MISMATCHED: now chambered in {link.CartridgeName}" : string.Empty);

        public static string Describe(FirearmChoice choice) =>
            choice.Link is null ? $"{NameAndStatus(choice.Firearm)} - not linked" : Describe(choice.Link);

        public static string Describe(SimpleRangeSession rangeSession) =>
            string.Join(", ", new[]
            {
                rangeSession.EventDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), rangeSession.RangeName,
                $"{rangeSession.RoundsFired} rounds"
            }.Where(text => !string.IsNullOrWhiteSpace(text)));

        public static VelocityText Describe(VelocityDetails details)
        {
            RecipeVelocity velocity = details.Velocity;
            return velocity.Actual is { } actual
                ? new VelocityText(velocity.Number, velocity.RevisionNumber, "Actual", actual.Average.ToString(),
                                   actual.ShotDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
                                   [.. Describe(actual, details.FirearmName, details.RangeSession), .. DescribeAttachment(details)])
                : new VelocityText(velocity.Number, velocity.RevisionNumber, "Predicted",
                                   velocity.Predicted!.Velocity.ToString(), Date(velocity.RecordedUtc),
                                   [.. Describe(velocity.Predicted), .. DescribeAttachment(details)]);
        }

        /// <summary>
        ///     A predicted velocity in one line, without its note.
        /// </summary>
        public static string Summarize(PredictedVelocity velocity) =>
            $"{velocity.Velocity} ({velocity.Source}, {velocity.BarrelLength} barrel)";

        public static AttachmentText Describe(RecipeAttachment attachment) =>
            new(attachment.Number,
                attachment.RevisionNumber?.ToString(CultureInfo.InvariantCulture) ?? "Whole recipe",
                Describe(attachment.Kind),
                attachment.FileName,
                DescribeSize(attachment.ByteLength),
                Date(attachment.AddedUtc),
                attachment.Note ?? string.Empty);

        public static string Describe(RecipeAttachmentKind kind) => kind switch
        {
            RecipeAttachmentKind.GroupImage           => "Group image",
            RecipeAttachmentKind.QuickLoad            => "QuickLOAD file",
            RecipeAttachmentKind.GordonsReloadingTool => "Gordon's Reloading Tool file",
            RecipeAttachmentKind.ShotView             => "ShotView CSV",
            _                                         => "Other"
        };

        /// <summary>
        ///     The recipe that this one was created from, or null if it isn't a variant.
        /// </summary>
        public static string? DescribeParent(Recipe recipe, RelatedRecipes related) => recipe.Parent is { } parent
            ? $"{(related.Parent is null ? parent.RecipeId.ToString() : NameAndStatus(related.Parent))}, " +
              $"revision {parent.RevisionNumber}"
            : null;

        public static string DescribeVariant(Recipe variant) =>
            $"{NameAndStatus(variant)}, from revision {variant.Parent!.RevisionNumber}";

        public static string OrNone(string value) => value.Length == 0 ? "none" : value;

        public static string Status(Recipe recipe) => recipe.IsArchived ? "Archived" : "Active";

        /// <summary>
        ///     When a revision was made, and when it was last corrected if it was.
        /// </summary>
        public static string When(RecipeRevision revision) => revision.CorrectedUtc is { } correctedUtc
            ? $"{Date(revision.CreatedUtc)}, corrected {Date(correctedUtc)}"
            : Date(revision.CreatedUtc);

        /// <summary>
        ///     The local date.
        /// </summary>
        public static string Date(DateTimeOffset utc) =>
            utc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        static string DescribeSize(long byteLength) => byteLength switch
        {
            1             => "1 byte",
            < 1024        => $"{byteLength} bytes",
            < 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{byteLength / 1024m:0.#} KB"),
            _             => string.Create(CultureInfo.InvariantCulture, $"{byteLength / 1024m / 1024m:0.#} MB")
        };

        static string NameAndStatus(Recipe recipe) => recipe.IsArchived ? $"{recipe.Name} (archived)" : recipe.Name;

        public static string NameAndStatus(Firearm firearm) => firearm.IsActive ? firearm.Name : $"{firearm.Name} (inactive)";

        /// <summary>
        ///     Every value that was read from a file, in the order that a recipe shows them.
        /// </summary>
        public static IReadOnlyList<RecipeValueText> Describe(LoadDataFile file)
        {
            MeasuredShots? measured = file.Measured;
            return new (string Label, object? Value)[]
                {
                    ("Cartridge", file.Cartridge),
                    ("Projectile", file.Projectile),
                    ("Projectile weight", file.ProjectileWeight),
                    ("Projectile length", file.ProjectileLength),
                    ("Powder", file.Powder),
                    ("Charge weight", file.ChargeWeight),
                    ("Primer", file.Primer),
                    ("COAL", file.Coal),
                    ("Case make", file.CaseMake),
                    ("Case capacity", file.CaseCapacity),
                    ("Case length", file.CaseLength),
                    ("Barrel length", file.BarrelLength),
                    ("Predicted velocity", file.PredictedVelocity),
                    ("Average velocity", measured?.Average),
                    ("Standard deviation", InUnitOfAverage(measured?.StandardDeviation)),
                    ("Extreme spread", InUnitOfAverage(measured?.ExtremeSpread)),
                    ("Shots", measured?.ShotCount),
                    ("Date", measured?.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    ("Note", measured?.Note)
                }
               .Where(row => row.Value is not null)
               .Select(row => new RecipeValueText(row.Label, Convert.ToString(row.Value, CultureInfo.InvariantCulture)!))
               .ToArray();

            object? InUnitOfAverage(decimal? value) =>
                value is { } number && measured?.Average is { } average ? average with { Value = number } : value;
        }

        static IEnumerable<string> DescribeAttachment(VelocityDetails details)
        {
            if (details.Velocity.AttachmentNumber is { } number)
            {
                yield return $"Read from: attachment {number}" +
                             (details.AttachmentName is { } name ? $" ({name})" : ", which was removed");
            }
        }

        static IEnumerable<string> Describe(PredictedVelocity velocity)
        {
            yield return $"Source: {velocity.Source}";
            yield return $"Barrel length: {velocity.BarrelLength}";
            if (velocity.Note is { } note)
            {
                yield return $"Note: {note}";
            }
        }

        static IEnumerable<string> Describe(ActualVelocity velocity, string? firearmName, RangeSessionMatch rangeSession)
        {
            yield return $"Firearm: {firearmName}";
            if (velocity.BarrelLength is { } barrelLength)
            {
                yield return $"Barrel length: {barrelLength}";
            }

            if (velocity.ShotCount is { } shotCount)
            {
                yield return $"Shots: {shotCount}";
            }

            if (velocity.StandardDeviation is { } standardDeviation)
            {
                yield return $"Standard deviation: {velocity.Average with { Value = standardDeviation }}";
            }

            if (velocity.ExtremeSpread is { } extremeSpread)
            {
                yield return $"Extreme spread: {velocity.Average with { Value = extremeSpread }}";
            }

            if (velocity.Altitude is { } altitude)
            {
                yield return $"Altitude: {altitude}";
            }

            if (velocity.Temperature is { } temperature)
            {
                yield return $"Temperature: {temperature}";
            }

            if (velocity.Humidity is { } humidity)
            {
                yield return $"Humidity: {humidity.ToString(CultureInfo.InvariantCulture)}%";
            }

            if (velocity.RangeSessionId is { } rangeSessionId)
            {
                yield return $"Range session: {rangeSessionId}" + rangeSession switch
                {
                    RangeSessionMatch.Deleted    => " - DELETED",
                    RangeSessionMatch.Mismatched => " - MISMATCHED: now has another firearm or date",
                    _                            => string.Empty
                };
            }

            if (velocity.Note is { } note)
            {
                yield return $"Note: {note}";
            }
        }
    }
}
