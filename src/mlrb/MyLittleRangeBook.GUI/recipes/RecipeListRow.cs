using System.Linq;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     A row in the list of recipes: a recipe, or the cartridge above a group of them.
    /// </summary>
    public abstract class RecipeListRow
    {
        public abstract bool CanBeSelected { get; }
    }

    public sealed class RecipeCartridgeRow(string cartridgeName) : RecipeListRow
    {
        public string CartridgeName => cartridgeName;

        public override bool CanBeSelected => false;
    }

    public sealed class RecipeRow : RecipeListRow
    {
        readonly string _searchText;

        public RecipeRow(RecipeWithCartridge item)
        {
            Item = item;
            RecipeRevision   revision   = item.Recipe.CurrentRevision;
            RecipeComponents components = revision.Values.Components;
            Projectile   = RecipeText.Describe(components.Projectile);
            Powder       = $"{RecipeText.Describe(components.Powder)}, {revision.Values.Details.ChargeWeight}";
            RevisionText = $"Rev. {revision.Number}";
            _searchText = string.Join('\n', Name, item.CartridgeName, Projectile, RecipeText.Describe(components.Powder),
                                      RecipeText.Describe(components.Primer));
        }

        public RecipeWithCartridge Item { get; }
        public Recipe Recipe => Item.Recipe;
        public string Name => Recipe.Name;
        public bool IsArchived => Recipe.IsArchived;
        public string Projectile { get; }

        /// <summary>
        ///     The powder and its charge weight.
        /// </summary>
        public string Powder { get; }

        public string RevisionText { get; }

        public override bool CanBeSelected => true;

        /// <summary>
        ///     True if every word is in the recipe's name, cartridge, projectile, powder or primer.
        /// </summary>
        public bool Matches(string? search) =>
            string.IsNullOrWhiteSpace(search) ||
            search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                  .All(word => _searchText.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}
