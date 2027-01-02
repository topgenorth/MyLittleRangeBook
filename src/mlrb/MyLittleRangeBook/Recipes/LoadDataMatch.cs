using System.Text.RegularExpressions;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     A load data file, with the cartridge and products that it names as a recipe records them.
    /// </summary>
    /// <param name="Cartridge">The cartridge, retired or not, or null unless exactly one matches.</param>
    /// <param name="Projectile">Null if the file doesn't name it. The same applies to the powder and primer.</param>
    public sealed partial record LoadDataMatch(
        LoadDataFile          File,
        CartridgeCatalogItem? Cartridge,
        ProjectileProduct?    Projectile,
        PowderProduct?        Powder,
        PrimerProduct?        Primer)
    {
        /// <summary>
        ///     The values for a new recipe. A required value that the file doesn't have is blank or zero, which
        ///     <see cref="RecipeValidator" /> refuses.
        /// </summary>
        public RecipeValues ToValues() => new(
            new RecipeComponents(Projectile ?? new ProjectileProduct(string.Empty, string.Empty,
                                                                     File.ProjectileWeight ?? new(0, WeightUnit.Grain)),
                                 Powder ?? new PowderProduct(string.Empty, string.Empty),
                                 Primer ?? new PrimerProduct(string.Empty, string.Empty)),
            File.UpdateDetails(new RecipeDetails(new(0, WeightUnit.Grain))));

        /// <summary>
        ///     Finds what the file and a recipe don't agree on, including the cartridge if it was recognized.
        /// </summary>
        public IReadOnlyList<LoadDataDifference> FindDifferences(MlrbId cartridgeId, string cartridgeName, RecipeValues values)
        {
            IReadOnlyList<LoadDataDifference> differences = File.FindDifferences(values);
            return Cartridge is null || Cartridge.Id == cartridgeId
                ? differences
                : [new LoadDataDifference("Cartridge", File.Cartridge!, cartridgeName), .. differences];
        }

        /// <param name="catalog">Every cartridge.</param>
        /// <param name="recipes">The recipes whose products are used, if they are the ones in the file.</param>
        internal static LoadDataMatch Create(LoadDataFile                        file,
                                             IReadOnlyList<CartridgeCatalogItem> catalog,
                                             IReadOnlyList<Recipe>               recipes)
        {
            RecipeComponents[] known = recipes.SelectMany(recipe => recipe.Revisions)
                                              .Select(revision => revision.Values.Components)
                                              .ToArray();
            return new LoadDataMatch(file, FindCartridge(file.Cartridge, catalog), FindProjectile(), FindPowder(), FindPrimer());

            ProjectileProduct? FindProjectile()
            {
                if (file.Projectile is null)
                {
                    return null;
                }

                string text = BoatTail().Replace(CaliberAndWeight().Replace(file.Projectile, string.Empty), string.Empty);
                if (FindKnown(text, known.Select(components => components.Projectile)
                                         .Where(projectile => file.HasWeightOf(projectile)),
                              projectile => projectile.Make, projectile => projectile.Model) is { } found)
                {
                    return found;
                }

                (string make, string model) = Split(text, file.ProjectileMake);
                return new ProjectileProduct(make, model, file.ProjectileWeight ?? new(0, WeightUnit.Grain));
            }

            PowderProduct? FindPowder()
            {
                if (file.Powder is null)
                {
                    return null;
                }

                (string make, string type) = Split(file.Powder, file.PowderMake);
                return FindKnown(file.Powder, known.Select(components => components.Powder),
                                 powder => powder.Make, powder => powder.Type) ?? new PowderProduct(make, type);
            }

            PrimerProduct? FindPrimer()
            {
                if (file.Primer is null)
                {
                    return null;
                }

                (string make, string type) = Split(file.Primer, null);
                return FindKnown(file.Primer, known.Select(components => components.Primer),
                                 primer => primer.Make, primer => primer.Type) ?? new PrimerProduct(make, type);
            }
        }

        /// <summary>
        ///     Finds the one cartridge with a name, or else the one that is named outside or inside its brackets, such as
        ///     ".308 Win. (308 Winchester, 7,62 x 51)".
        /// </summary>
        static CartridgeCatalogItem? FindCartridge(string? name, IReadOnlyList<CartridgeCatalogItem> catalog)
        {
            if (name is null)
            {
                return null;
            }

            CartridgeCatalogItem[] matches = Find([name]);
            if (matches.Length == 0)
            {
                matches = Find([Brackets().Replace(name, " "), .. Brackets().Matches(name).Select(match => match.Value)]);
            }

            return matches.Length == 1 ? matches[0] : null;

            CartridgeCatalogItem[] Find(IEnumerable<string> names)
            {
                HashSet<string> wanted = names.Select(LoadDataFile.Simplify).Where(text => text.Length > 0).ToHashSet();
                return catalog.Where(item => item.SearchNames().Any(
                                         searchName => wanted.Contains(LoadDataFile.Simplify(searchName)))).ToArray();
            }
        }

        /// <summary>
        ///     Finds the product that the text names in full, with or without its make. If it was written in several ways,
        ///     this returns the most common one.
        /// </summary>
        static T? FindKnown<T>(string text, IEnumerable<T> products, Func<T, string> make, Func<T, string> model) where T : class
        {
            string wanted = LoadDataFile.Simplify(text);
            return products.Where(product => LoadDataFile.Simplify(make(product) + model(product)) == wanted ||
                                             LoadDataFile.Simplify(model(product)) == wanted)
                           .GroupBy(product => product)
                           .OrderByDescending(group => group.Count())
                           .FirstOrDefault()?.Key;
        }

        /// <summary>
        ///     Separates the make of a product from its model or type. Without a known make, that is the first word. A
        ///     single word is the model or type.
        /// </summary>
        static (string Make, string Model) Split(string text, string? make)
        {
            text = text.Trim();
            if (make is not null)
            {
                return (make, text[make.Length..].Trim());
            }

            int space = text.IndexOf(' ');
            return space < 0 ? (string.Empty, text) : (text[..space], text[(space + 1)..].Trim());
        }

        // QuickLOAD writes ".243, 75, Hornady V-MAX 22420 with boattail".
        [GeneratedRegex(@"^\s*\.?\d[\d.]*\s*,\s*[\d.]+\s*,\s*")]
        private static partial Regex CaliberAndWeight();

        [GeneratedRegex(@"\s+with boattail\s*$", RegexOptions.IgnoreCase)]
        private static partial Regex BoatTail();

        [GeneratedRegex(@"\([^)]*\)")]
        private static partial Regex Brackets();
    }
}
