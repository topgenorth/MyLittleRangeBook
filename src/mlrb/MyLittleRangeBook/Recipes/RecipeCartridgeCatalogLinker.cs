using FluentResults;
using Fisher;
using Fisher.Linq;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    public interface IRecipeCartridgeCatalogLinker
    {
        Task<Result<RecipeCartridgeCatalogLinkResult>> BackfillAsync(CancellationToken cancellationToken = default);
    }

    public sealed record RecipeCartridgeCatalogLinkResult(
        int LinkedCount,
        int AlreadyLinkedCount,
        int AmbiguousCount,
        int UnmatchedCount);

    public sealed class RecipeCartridgeCatalogLinker : IRecipeCartridgeCatalogLinker
    {
        readonly IDocumentSession _documentSession;
        readonly ICartridgeCatalogService _catalogService;
        readonly ILogger _logger;

        public RecipeCartridgeCatalogLinker(IDocumentSession documentSession,
                                            ICartridgeCatalogService catalogService,
                                            ILogger logger)
        {
            _documentSession = documentSession;
            _catalogService = catalogService;
            _logger = logger;
        }

        public async Task<Result<RecipeCartridgeCatalogLinkResult>> BackfillAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                    await _catalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
                if (catalog.IsFailed)
                {
                    return Result.Fail<RecipeCartridgeCatalogLinkResult>(
                        string.Join("; ", catalog.Errors.Select(error => error.Message)));
                }

                Dictionary<string, HashSet<MlrbId>> idsByExactName = BuildExactNameIndex(catalog.Value);
                IReadOnlyList<Recipe> recipes = await _documentSession.Query<Recipe>()
                                                                       .ToListAsync(cancellationToken)
                                                                       .ConfigureAwait(false);
                int linkedCount = 0;
                int alreadyLinkedCount = 0;
                int ambiguousCount = 0;
                int unmatchedCount = 0;
                foreach (Recipe recipe in recipes)
                {
                    if (recipe.Cartridge is null)
                    {
                        unmatchedCount++;
                        continue;
                    }

                    if (recipe.Cartridge.CatalogId is not null)
                    {
                        alreadyLinkedCount++;
                        continue;
                    }

                    if (string.IsNullOrEmpty(recipe.Cartridge.Name) ||
                        !idsByExactName.TryGetValue(recipe.Cartridge.Name, out HashSet<MlrbId>? matchingIds) ||
                        matchingIds.Count == 0)
                    {
                        unmatchedCount++;
                        continue;
                    }

                    if (matchingIds.Count > 1)
                    {
                        ambiguousCount++;
                        continue;
                    }

                    recipe.Cartridge.CatalogId = matchingIds.Single();
                    _documentSession.Store(recipe);
                    linkedCount++;
                }

                if (linkedCount > 0)
                {
                    await _documentSession.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }

                return Result.Ok(new RecipeCartridgeCatalogLinkResult(linkedCount,
                                                                      alreadyLinkedCount,
                                                                      ambiguousCount,
                                                                      unmatchedCount));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to backfill recipe cartridge catalog IDs.");
                return Result.Fail<RecipeCartridgeCatalogLinkResult>(exception.Message);
            }
        }

        static Dictionary<string, HashSet<MlrbId>> BuildExactNameIndex(IEnumerable<CartridgeCatalogItem> catalog)
        {
            Dictionary<string, HashSet<MlrbId>> idsByName = new(StringComparer.Ordinal);
            foreach (CartridgeCatalogItem item in catalog)
            {
                foreach (string name in item.SearchNames())
                {
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    if (!idsByName.TryGetValue(name, out HashSet<MlrbId>? ids))
                    {
                        ids = [];
                        idsByName.Add(name, ids);
                    }

                    ids.Add(item.Id);
                }
            }

            return idsByName;
        }
    }
}