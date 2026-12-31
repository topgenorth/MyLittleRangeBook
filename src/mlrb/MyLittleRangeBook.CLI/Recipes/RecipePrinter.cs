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

        public static void PrintDetails(IAnsiConsole               console,
                                        RecipeWithCartridge        item,
                                        RelatedRecipes             related,
                                        IReadOnlyList<FirearmLink> firearmLinks)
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

            foreach (Note note in recipe.Notes)
            {
                console.MarkupLineInterpolated($"[grey]{Date(note.CreatedUtc)}[/] {note.Content}");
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
