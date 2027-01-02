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
                       RecipeText.Describe(revision.Values.Components.Projectile),
                       RecipeText.Describe(revision.Values.Components.Powder),
                       revision.Values.Details.ChargeWeight.ToString(),
                       revision.Number.ToString(CultureInfo.InvariantCulture),
                       RecipeText.Status(recipe),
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
            AddRow(table, "Status", RecipeText.Status(recipe));
            AddRow(table, "Revision", $"{revision.Number} ({RecipeText.When(revision)})");
            if (revision.Reason is not null)
            {
                AddRow(table, "Reason", revision.Reason);
            }

            foreach ((string label, string value) in RecipeText.Describe(revision.Values).Where(row => row.Value.Length > 0))
            {
                AddRow(table, label, value);
            }

            if (RecipeText.DescribeParent(recipe, related) is { } parent)
            {
                AddRow(table, "Variant of", parent);
            }

            if (related.Variants.Count > 0)
            {
                AddRow(table, "Variants", string.Join(Environment.NewLine, related.Variants.Select(
                           RecipeText.DescribeVariant)));
            }

            if (firearmLinks.Count > 0)
            {
                AddRow(table, "Firearms", string.Join(Environment.NewLine, firearmLinks.Select(RecipeText.Describe)));
            }

            AddRow(table, "Id", recipe.Id.ToString());
            console.Write(table);
            if (velocities.Count > 0)
            {
                PrintVelocities(console, velocities);
            }

            IReadOnlyList<RecipeAttachment> attachments = recipe.FindAttachments(revision.Number);
            if (attachments.Count > 0)
            {
                PrintAttachments(console, attachments);
            }

            foreach (Note note in recipe.Notes)
            {
                console.MarkupLineInterpolated($"[grey]{RecipeText.Date(note.CreatedUtc)}[/] {note.Content}");
            }
        }

        public static void PrintVelocities(IAnsiConsole console, IEnumerable<VelocityDetails> velocities)
        {
            Table table = CreateTable("No.", "Rev.", "Kind", "Velocity", "Date", "Details");
            foreach (TableColumn column in table.Columns.SkipLast(1))
            {
                column.NoWrap();
            }

            foreach (VelocityText velocity in velocities.Select(RecipeText.Describe))
            {
                AddRow(table,
                       velocity.Number.ToString(CultureInfo.InvariantCulture),
                       velocity.RevisionNumber.ToString(CultureInfo.InvariantCulture),
                       velocity.Kind,
                       velocity.Velocity,
                       velocity.Date,
                       string.Join(Environment.NewLine, velocity.Details));
            }

            console.Write(table);
        }

        public static void PrintAttachments(IAnsiConsole console, IEnumerable<RecipeAttachment> attachments)
        {
            Table table = CreateTable("No.", "Revision", "Kind", "File", "Size", "Added", "Note");
            foreach (AttachmentText attachment in attachments.Select(RecipeText.Describe))
            {
                AddRow(table,
                       attachment.Number.ToString(CultureInfo.InvariantCulture),
                       attachment.Revision,
                       attachment.Kind,
                       attachment.FileName,
                       attachment.Size,
                       attachment.Date,
                       attachment.Note);
            }

            console.Write(table);
        }

        public static void PrintLoadData(IAnsiConsole console, string fileName, LoadDataFile file)
        {
            Table table = CreateTable($"Read from {fileName}", "Value");
            foreach ((string label, string value) in RecipeText.Describe(file))
            {
                AddRow(table, label, value);
            }

            console.Write(table);
        }

        /// <summary>
        ///     Shows what will be saved for a new recipe or revision.
        /// </summary>
        /// <param name="previous">The values of the current revision, or null for a new recipe.</param>
        public static void PrintNewValues(IAnsiConsole       console,
                                          string             title,
                                          string?            cartridgeName,
                                          RecipeValues?      previous,
                                          RecipeValues       values,
                                          PredictedVelocity? velocity)
        {
            Table table = CreateTable(title);
            if (cartridgeName is not null)
            {
                AddRow(table, $"Cartridge: {cartridgeName}");
            }

            foreach (string change in DescribeChanges(previous, values))
            {
                AddRow(table, change);
            }

            if (velocity is not null)
            {
                AddRow(table, $"Predicted velocity: {RecipeText.Summarize(velocity)}");
            }

            console.Write(table);
        }

        public static void PrintDifferences(IAnsiConsole                    console,
                                            string                          recipeColumn,
                                            IEnumerable<LoadDataDifference> differences)
        {
            Table table = CreateTable("Different", "File", recipeColumn);
            foreach ((string label, string inFile, string inRecipe) in differences)
            {
                AddRow(table, label, inFile, inRecipe);
            }

            console.Write(table);
        }

        public static void PrintHistory(IAnsiConsole console, Recipe recipe)
        {
            Table           table    = CreateTable("Revision", "Date", "Values", "Reason");
            RecipeRevision? previous = null;
            foreach (RecipeRevision revision in recipe.Revisions)
            {
                AddRow(table,
                       revision.Number.ToString(CultureInfo.InvariantCulture),
                       RecipeText.When(revision),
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
                return RecipeText.Describe(current).Where(row => !string.IsNullOrWhiteSpace(row.Value))
                                 .Select(row => $"{row.Label}: {row.Value}");
            }

            return RecipeText.Describe(previous)
                  .Zip(RecipeText.Describe(current))
                  .Where(pair => pair.First.Value != pair.Second.Value)
                  .Select(pair => $"{pair.Second.Label}: {RecipeText.OrNone(pair.First.Value)} → {RecipeText.OrNone(pair.Second.Value)}");
        }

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
