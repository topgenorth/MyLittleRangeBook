using System.Globalization;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     Shows recipes on the console.
    /// </summary>
    static class RecipePrinter
    {
        public static void PrintList(IAnsiConsole console, IEnumerable<RecipeWithCartridge> recipes)
        {
            Table table = CreateTable("Cartridge", "Name", "Projectile", "Powder", "Charge", "Revision", "Status", "Id");
            foreach ((Recipe recipe, string cartridgeName) in recipes)
            {
                RecipeRevision revision = recipe.CurrentRevision;
                AddRow(table,
                       cartridgeName,
                       recipe.Name,
                       Describe(revision.Values.Components.Projectile),
                       Describe(revision.Values.Components.Powder),
                       revision.Values.Details.ChargeWeight.ToString(),
                       revision.Number.ToString(CultureInfo.InvariantCulture),
                       Status(recipe),
                       recipe.Id.ToString());
            }

            console.Write(table);
        }

        public static void PrintDetails(IAnsiConsole                   console,
                                        RecipeWithCartridge            item,
                                        RelatedRecipes                 related,
                                        IReadOnlyList<FirearmLink>     firearmLinks,
                                        IReadOnlyList<VelocityDetails> velocities)
        {
            Recipe         recipe   = item.Recipe;
            RecipeRevision revision = recipe.CurrentRevision;
            Table          table    = CreateTable("Recipe", recipe.Name);
            AddRow(table, "Cartridge", item.CartridgeName);
            AddRow(table, "Status", Status(recipe));
            AddRow(table, "Revision", $"{revision.Number} ({When(revision)})");
            if (revision.Reason is not null)
            {
                AddRow(table, "Reason", revision.Reason);
            }

            foreach ((string label, string value) in Describe(revision.Values).Where(row => row.Value.Length > 0))
            {
                AddRow(table, label, value);
            }

            if (recipe.Parent is { } parent)
            {
                string parentName = related.Parent is null ? parent.RecipeId.ToString() : NameAndStatus(related.Parent);
                AddRow(table, "Variant of", $"{parentName}, revision {parent.RevisionNumber}");
            }

            if (related.Variants.Count > 0)
            {
                AddRow(table, "Variants", string.Join(Environment.NewLine, related.Variants.Select(
                           variant => $"{NameAndStatus(variant)}, from revision {variant.Parent!.RevisionNumber}")));
            }

            if (firearmLinks.Count > 0)
            {
                AddRow(table, "Firearms", string.Join(Environment.NewLine, firearmLinks.Select(Describe)));
            }

            AddRow(table, "Id", recipe.Id.ToString());
            console.Write(table);
            if (velocities.Count > 0)
            {
                PrintVelocities(console, velocities);
            }

            foreach (Note note in recipe.Notes)
            {
                console.MarkupLineInterpolated($"[grey]{Date(note.CreatedUtc)}[/] {note.Content}");
            }
        }

        public static void PrintVelocities(IAnsiConsole console, IEnumerable<VelocityDetails> velocities)
        {
            Table table = CreateTable("No.", "Rev.", "Kind", "Velocity", "Date", "Details");
            foreach (TableColumn column in table.Columns.SkipLast(1))
            {
                column.NoWrap();
            }

            foreach ((RecipeVelocity velocity, string? firearmName, RangeSessionMatch rangeSession) in velocities)
            {
                string number   = velocity.Number.ToString(CultureInfo.InvariantCulture);
                string revision = velocity.RevisionNumber.ToString(CultureInfo.InvariantCulture);
                if (velocity.Predicted is { } predicted)
                {
                    AddRow(table, number, revision, "Predicted", predicted.Velocity.ToString(), Date(velocity.RecordedUtc),
                           string.Join(Environment.NewLine, Describe(predicted)));
                }
                else if (velocity.Actual is { } actual)
                {
                    AddRow(table, number, revision, "Actual", actual.Average.ToString(),
                           actual.ShotDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
                           string.Join(Environment.NewLine, Describe(actual, firearmName, rangeSession)));
                }
            }

            console.Write(table);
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

        public static void PrintHistory(IAnsiConsole console, Recipe recipe)
        {
            Table           table    = CreateTable("Revision", "Date", "Values", "Reason");
            RecipeRevision? previous = null;
            foreach (RecipeRevision revision in recipe.Revisions)
            {
                AddRow(table,
                       revision.Number.ToString(CultureInfo.InvariantCulture),
                       When(revision),
                       string.Join(Environment.NewLine, DescribeChanges(previous?.Values, revision.Values)),
                       revision.Reason ?? string.Empty);
                previous = revision;
            }

            console.Write(table);
        }

        /// <summary>
        ///     The first revision lists every value, and later ones list only what is different.
        /// </summary>
        static IEnumerable<string> DescribeChanges(RecipeValues? previous, RecipeValues current)
        {
            if (previous is null)
            {
                return Describe(current).Where(row => row.Value.Length > 0).Select(row => $"{row.Label}: {row.Value}");
            }

            return Describe(previous)
                  .Zip(Describe(current))
                  .Where(pair => pair.First.Value != pair.Second.Value)
                  .Select(pair => $"{pair.Second.Label}: {OrNone(pair.First.Value)} → {OrNone(pair.Second.Value)}");
        }

        static (string Label, string Value)[] Describe(RecipeValues values)
        {
            RecipeDetails details = values.Details;
            return
            [
                ("Projectile", Describe(values.Components.Projectile)),
                ("Projectile length", details.ProjectileLength?.ToString() ?? string.Empty),
                ("Powder", Describe(values.Components.Powder)),
                ("Charge weight", details.ChargeWeight.ToString()),
                ("UniqueTek setting", details.UniqueTekSetting?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
                ("Primer", $"{values.Components.Primer.Make} {values.Components.Primer.Type}"),
                ("COAL", details.Coal?.ToString() ?? string.Empty),
                ("CBTO", details.Cbto?.ToString() ?? string.Empty),
                ("Case make", details.CaseMake ?? string.Empty),
                ("Headstamp", details.Headstamp ?? string.Empty),
                ("Case capacity", details.CaseCapacity?.ToString() ?? string.Empty),
                ("Case length", details.CaseLength?.ToString() ?? string.Empty)
            ];
        }

        static string Describe(ProjectileProduct projectile) =>
            $"{projectile.Make} {projectile.Model} {projectile.Weight}";

        static string Describe(PowderProduct powder) => $"{powder.Make} {powder.Type}";

        static string Describe(FirearmLink link) =>
            link.Firearm.Name +
            (link.Firearm.IsActive ? string.Empty : " (inactive)") +
            (link.IsMismatched ? $" - MISMATCHED: now chambered in {link.CartridgeName}" : string.Empty);

        static string OrNone(string value) => value.Length == 0 ? "none" : value;

        static string NameAndStatus(Recipe recipe) => recipe.IsArchived ? $"{recipe.Name} (archived)" : recipe.Name;

        static string Status(Recipe recipe) => recipe.IsArchived ? "Archived" : "Active";

        static string When(RecipeRevision revision) => revision.CorrectedUtc is { } correctedUtc
            ? $"{Date(revision.CreatedUtc)}, corrected {Date(correctedUtc)}"
            : Date(revision.CreatedUtc);

        static string Date(DateTimeOffset utc) =>
            utc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        static Table CreateTable(params string[] columns)
        {
            Table table = new Table().Border(TableBorder.Rounded);
            foreach (string column in columns)
            {
                table.AddColumn(new TableColumn(new Text(column)));
            }

            return table;
        }

        // Text, unlike a string, isn't read as markup, so names can contain brackets.
        static void AddRow(Table table, params string[] cells) =>
            table.AddRow(cells.Select(cell => new Text(cell)));
    }
}
