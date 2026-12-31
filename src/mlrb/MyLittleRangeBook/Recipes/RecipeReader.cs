using Fisher;
using Fisher.Linq;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    /// <summary>
    ///     A recipe with the display name of its cartridge.
    /// </summary>
    public sealed record RecipeWithCartridge(Recipe Recipe, string CartridgeName);

    /// <summary>
    ///     The recipes that a recipe is directly related to by variants, archived or not.
    /// </summary>
    /// <param name="Parent">The recipe that this one is a variant of, if it is one.</param>
    /// <param name="Variants">The variants of this recipe, sorted by name.</param>
    public sealed record RelatedRecipes(Recipe? Parent, IReadOnlyList<Recipe> Variants);

    public interface IRecipeReader
    {
        /// <summary>
        ///     All recipes, sorted by cartridge and then by name.
        /// </summary>
        Task<Result<IReadOnlyList<RecipeWithCartridge>>> ListAsync(bool              includeArchived   = false,
                                                                   CancellationToken cancellationToken = default);

        /// <summary>
        ///     Finds one recipe, archived or not.
        /// </summary>
        /// <param name="recipe">The recipe's name if a cartridge is given, otherwise its ID.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        Task<Result<RecipeWithCartridge>> FindAsync(string?           recipe,
                                                    string?           cartridge         = null,
                                                    CancellationToken cancellationToken = default);

        Task<Result<RelatedRecipes>> FindRelatedAsync(Recipe            recipe,
                                                      CancellationToken cancellationToken = default);

        /// <summary>
        ///     Finds one cartridge, retired or not, by its ID, name, or alias.
        /// </summary>
        Task<Result<CartridgeCatalogItem>> FindCartridgeAsync(string?           cartridge,
                                                              CancellationToken cancellationToken = default);
    }

    public sealed class RecipeReader : IRecipeReader
    {
        readonly ICartridgeCatalogService _cartridgeCatalogService;
        readonly ILogger                  _logger;
        readonly IQuerySession            _session;

        public RecipeReader(IQuerySession session, ICartridgeCatalogService cartridgeCatalogService, ILogger logger)
        {
            _session                 = session;
            _cartridgeCatalogService = cartridgeCatalogService;
            _logger                  = logger;
        }

        public async Task<Result<IReadOnlyList<RecipeWithCartridge>>> ListAsync(
            bool              includeArchived   = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                IReadOnlyList<Recipe> recipes =
                    await _session.Query<Recipe>().ToListAsync(cancellationToken).ConfigureAwait(false);

                return await AddCartridgeNamesAsync(recipes.Where(recipe => includeArchived || !recipe.IsArchived),
                                                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to list recipes.");
                return Result.Fail<IReadOnlyList<RecipeWithCartridge>>(exception.ToError());
            }
        }

        public async Task<Result<RecipeWithCartridge>> FindAsync(string?           recipe,
                                                                 string?           cartridge         = null,
                                                                 CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(recipe))
            {
                return Result.Fail<RecipeWithCartridge>("A recipe ID or name is required.");
            }

            string text = recipe.Trim();
            try
            {
                IReadOnlyList<Recipe> matches;
                if (string.IsNullOrWhiteSpace(cartridge))
                {
                    MlrbId.TryParse(text, null, out MlrbId recipeId);
                    matches = await _session.Query<Recipe>()
                                            .Where(candidate => candidate.Id == recipeId)
                                            .ToListAsync(cancellationToken)
                                            .ConfigureAwait(false);
                    if (matches.Count == 0)
                    {
                        return Result.Fail<RecipeWithCartridge>(
                            $"No recipe has the ID '{text}'. To find a recipe by name, also give its cartridge.");
                    }
                }
                else
                {
                    Result<CartridgeCatalogItem> cartridgeItem =
                        await FindCartridgeAsync(cartridge, cancellationToken).ConfigureAwait(false);
                    if (cartridgeItem.IsFailed)
                    {
                        return cartridgeItem.ToResult();
                    }

                    string nameKey = Recipe.CreateNameKey(cartridgeItem.Value.Id, text);
                    matches = await _session.Query<Recipe>()
                                            .Where(candidate => candidate.NameKey == nameKey)
                                            .ToListAsync(cancellationToken)
                                            .ConfigureAwait(false);
                    if (matches.Count == 0)
                    {
                        return Result.Fail<RecipeWithCartridge>(
                            $"No recipe for {cartridgeItem.Value.Name} is named '{text}'.");
                    }
                }

                Result<IReadOnlyList<RecipeWithCartridge>> found =
                    await AddCartridgeNamesAsync(matches, cancellationToken).ConfigureAwait(false);
                return found.IsFailed ? found.ToResult() : found.Value[0];
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to find recipe {Recipe}.", text);
                return Result.Fail<RecipeWithCartridge>(exception.ToError());
            }
        }

        public async Task<Result<RelatedRecipes>> FindRelatedAsync(Recipe            recipe,
                                                                   CancellationToken cancellationToken = default)
        {
            try
            {
                // Fisher can't filter on an MlrbId other than the document's own ID, so this filters in memory.
                IReadOnlyList<Recipe> recipes =
                    await _session.Query<Recipe>().ToListAsync(cancellationToken).ConfigureAwait(false);
                return new RelatedRecipes(recipes.FirstOrDefault(candidate => candidate.Id == recipe.Parent?.RecipeId),
                                          recipes.Where(candidate => candidate.Parent?.RecipeId == recipe.Id)
                                                 .OrderBy(candidate => candidate.Name, StringComparer.OrdinalIgnoreCase)
                                                 .ToArray());
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to find the recipes related to {RecipeId}.", recipe.Id);
                return Result.Fail<RelatedRecipes>(exception.ToError());
            }
        }

        public async Task<Result<CartridgeCatalogItem>> FindCartridgeAsync(string?           cartridge,
                                                                           CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(cartridge))
            {
                return Result.Fail<CartridgeCatalogItem>("A cartridge is required.");
            }

            string text = cartridge.Trim();
            Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                await _cartridgeCatalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
            if (catalog.IsFailed)
            {
                return catalog.ToResult();
            }

            string name = CartridgeCatalogService.NormalizeName(text);
            CartridgeCatalogItem[] matches = catalog.Value
                                                    .Where(item => item.SearchNames().Any(
                                                               searchName => CartridgeCatalogService
                                                                                .NormalizeName(searchName) == name))
                                                    .ToArray();
            if (matches.Length == 0 && MlrbId.TryParse(text, null, out MlrbId cartridgeId))
            {
                matches = catalog.Value.Where(item => item.Id == cartridgeId).ToArray();
            }

            return matches.Length switch
            {
                0 => Result.Fail<CartridgeCatalogItem>($"Cartridge '{text}' was not found." +
                                                       Suggest(name, catalog.Value)),
                1 => matches[0],
                _ => Result.Fail<CartridgeCatalogItem>(
                    $"'{text}' matches more than one cartridge. Use an ID instead: " +
                    string.Join("; ", matches.Select(item => $"{item.Name} [{item.Id}]")) + ".")
            };
        }

        /// <summary>
        ///     Names a few cartridges that contain the text, because it's easy to leave out the leading dot of ".223".
        /// </summary>
        static string Suggest(string normalizedName, IEnumerable<CartridgeCatalogItem> catalog)
        {
            string[] names = catalog.Where(item => item.SearchNames().Any(
                                               searchName => CartridgeCatalogService.NormalizeName(searchName)
                                                                                    .Contains(normalizedName)))
                                    .Select(item => $"'{item.Name}'")
                                    .Take(5)
                                    .ToArray();
            return names.Length == 0 ? string.Empty : $" Similar cartridges: {string.Join(", ", names)}.";
        }

        async Task<Result<IReadOnlyList<RecipeWithCartridge>>> AddCartridgeNamesAsync(
            IEnumerable<Recipe> recipes,
            CancellationToken   cancellationToken)
        {
            Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                await _cartridgeCatalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
            if (catalog.IsFailed)
            {
                return catalog.ToResult();
            }

            Dictionary<MlrbId, string> names = catalog.Value.ToDictionary(item => item.Id, item => item.Name);
            return recipes.Select(recipe => new RecipeWithCartridge(
                                      recipe,
                                      names.GetValueOrDefault(recipe.CartridgeId, recipe.CartridgeId.ToString())))
                          .OrderBy(item => item.CartridgeName, StringComparer.OrdinalIgnoreCase)
                          .ThenBy(item => item.Recipe.Name, StringComparer.OrdinalIgnoreCase)
                          .ToArray();
        }
    }
}
