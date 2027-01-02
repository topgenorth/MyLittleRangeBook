using System.Collections.Generic;
using System.Linq;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook.GUI
{
    /// <summary>
    ///     The products and velocity sources that existing recipes use, to choose from in a recipe form.
    /// </summary>
    public sealed class RecipeSuggestions
    {
        readonly RecipeValues[] _values;
        readonly string[]       _velocitySources;

        /// <param name="recipes">Only the products of their current revisions are used, because an older one can hold a mistake.</param>
        public RecipeSuggestions(IEnumerable<Recipe> recipes)
        {
            Recipe[] all = recipes.ToArray();
            _values          = all.Select(recipe => recipe.CurrentRevision.Values).ToArray();
            _velocitySources = Distinct(all.SelectMany(recipe => recipe.Velocities)
                                           .Select(velocity => velocity.Predicted?.Source));
        }

        public IReadOnlyList<string> ProjectileMakes => Distinct(_values.Select(v => v.Components.Projectile.Make));
        public IReadOnlyList<string> PowderMakes => Distinct(_values.Select(v => v.Components.Powder.Make));
        public IReadOnlyList<string> PrimerMakes => Distinct(_values.Select(v => v.Components.Primer.Make));
        public IReadOnlyList<string> CaseMakes => Distinct(_values.Select(v => v.Details.CaseMake));

        /// <summary>
        ///     What calculated the predicted velocities so far.
        /// </summary>
        public IReadOnlyList<string> VelocitySources => _velocitySources;

        /// <param name="make">Only models of this make, or all of them if it is blank.</param>
        public IReadOnlyList<string> ProjectileModels(string? make) =>
            OfMake(make, _values.Select(v => (v.Components.Projectile.Make, v.Components.Projectile.Model)));

        /// <param name="make">Only types of this make, or all of them if it is blank.</param>
        public IReadOnlyList<string> PowderTypes(string? make) =>
            OfMake(make, _values.Select(v => (v.Components.Powder.Make, v.Components.Powder.Type)));

        /// <param name="make">Only types of this make, or all of them if it is blank.</param>
        public IReadOnlyList<string> PrimerTypes(string? make) =>
            OfMake(make, _values.Select(v => (v.Components.Primer.Make, v.Components.Primer.Type)));

        static string[] OfMake(string? make, IEnumerable<(string Make, string Name)> products) =>
            Distinct(products.Where(product => string.IsNullOrWhiteSpace(make) ||
                                               product.Make.Equals(make.Trim(), StringComparison.OrdinalIgnoreCase))
                             .Select(product => product.Name));

        static string[] Distinct(IEnumerable<string?> names) =>
            names.OfType<string>()
                 .Distinct(StringComparer.OrdinalIgnoreCase)
                 .Order(StringComparer.OrdinalIgnoreCase)
                 .ToArray();
    }
}
