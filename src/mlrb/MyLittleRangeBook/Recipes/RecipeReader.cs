using Fisher;
using Fisher.Linq;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.ImageAssets;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;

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

    /// <summary>
    ///     A firearm that a recipe is linked to.
    /// </summary>
    /// <param name="CartridgeName">The cartridge that the firearm is chambered in now.</param>
    /// <param name="IsMismatched">True if that is no longer the recipe's cartridge.</param>
    public sealed record FirearmLink(Firearm Firearm, string CartridgeName, bool IsMismatched);

    /// <summary>
    ///     A firearm that an actual velocity can be recorded with.
    /// </summary>
    /// <param name="Link">The firearm's link to the recipe, or null if it isn't linked.</param>
    /// <param name="RangeSessions">The firearm's range sessions, newest first.</param>
    public sealed record FirearmChoice(
        Firearm                           Firearm,
        FirearmLink?                      Link,
        IReadOnlyList<SimpleRangeSession> RangeSessions);

    /// <summary>
    ///     How the range session of a velocity compares with the velocity, which stays as it was recorded.
    /// </summary>
    public enum RangeSessionMatch
    {
        /// <summary>
        ///     The velocity was recorded without a range session.
        /// </summary>
        None,
        Matches,

        /// <summary>
        ///     The session now has another firearm or date.
        /// </summary>
        Mismatched,
        Deleted
    }

    /// <summary>
    ///     A velocity with what it refers to.
    /// </summary>
    /// <param name="FirearmName">The firearm of an actual velocity, or null for a predicted one.</param>
    public sealed record VelocityDetails(RecipeVelocity Velocity, string? FirearmName, RangeSessionMatch RangeSession)
    {
        /// <summary>
        ///     The name of the attachment that the velocity was read from, or null if it was typed or the attachment was
        ///     removed.
        /// </summary>
        public string? AttachmentName { get; init; }
    }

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
        ///     The firearms that a recipe is linked to, active or not, sorted by name.
        /// </summary>
        Task<Result<IReadOnlyList<FirearmLink>>> FindFirearmLinksAsync(Recipe            recipe,
                                                                       CancellationToken cancellationToken = default);

        /// <summary>
        ///     The firearms that an actual velocity can be recorded with, active or not: the linked ones, and then the
        ///     others that are chambered in exactly the recipe's cartridge. Each part is sorted by name.
        /// </summary>
        Task<Result<IReadOnlyList<FirearmChoice>>> FindFirearmChoicesAsync(Recipe            recipe,
                                                                           CancellationToken cancellationToken = default);

        /// <summary>
        ///     The velocities of a recipe, predicted and actual together, sorted by revision and then by number.
        /// </summary>
        /// <param name="revisionNumber">Only the velocities of this revision, or null for all of them.</param>
        Task<Result<IReadOnlyList<VelocityDetails>>> FindVelocitiesAsync(Recipe            recipe,
                                                                         int?              revisionNumber    = null,
                                                                         CancellationToken cancellationToken = default);

        /// <summary>
        ///     Reads the stored file of an attachment. Fails if its contents are not the ones that were attached.
        /// </summary>
        Task<Result<RecipeAttachmentFile>> FindAttachmentFileAsync(Recipe            recipe,
                                                                   int               attachmentNumber,
                                                                   CancellationToken cancellationToken = default);

        /// <summary>
        ///     Finds one firearm, active or not, by its ID or name. An ID wins over another firearm's name.
        /// </summary>
        Task<Result<Firearm>> FindFirearmAsync(string? firearm, CancellationToken cancellationToken = default);

        /// <summary>
        ///     Finds one cartridge, retired or not, by its ID, name, or alias.
        /// </summary>
        Task<Result<CartridgeCatalogItem>> FindCartridgeAsync(string?           cartridge,
                                                              CancellationToken cancellationToken = default);

        /// <summary>
        ///     Finds the cartridge that a load data file names, and its products as other recipes have recorded them.
        /// </summary>
        Task<Result<LoadDataMatch>> MatchAsync(LoadDataFile file, CancellationToken cancellationToken = default);
    }

    public sealed class RecipeReader : IRecipeReader
    {
        readonly ICartridgeCatalogService _cartridgeCatalogService;
        readonly IImageAssetStore         _fileStore;
        readonly ILogger                  _logger;
        readonly IQuerySession            _session;

        public RecipeReader(IQuerySession            session,
                            ICartridgeCatalogService cartridgeCatalogService,
                            IImageAssetStore         fileStore,
                            ILogger                  logger)
        {
            _fileStore               = fileStore;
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

        public async Task<Result<IReadOnlyList<FirearmLink>>> FindFirearmLinksAsync(
            Recipe            recipe,
            CancellationToken cancellationToken = default)
        {
            if (recipe.FirearmIds.Count == 0)
            {
                return Array.Empty<FirearmLink>();
            }

            try
            {
                Result<Dictionary<MlrbId, string>> names =
                    await GetCartridgeNamesAsync(cancellationToken).ConfigureAwait(false);
                if (names.IsFailed)
                {
                    return names.ToResult();
                }

                List<FirearmLink> links = [];
                foreach (Guid firearmId in recipe.FirearmIds)
                {
                    Firearm? firearm =
                        await _session.LoadAsync<Firearm>(firearmId, cancellationToken).ConfigureAwait(false);
                    if (firearm is null)
                    {
                        return Result.Fail<IReadOnlyList<FirearmLink>>($"Linked firearm {firearmId} was not found.");
                    }

                    links.Add(new FirearmLink(firearm,
                                              names.Value.GetValueOrDefault(firearm.CartridgeId, "an unknown cartridge"),
                                              firearm.CartridgeId != recipe.CartridgeId));
                }

                return links.OrderBy(link => link.Firearm.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to find the firearms linked to recipe {RecipeId}.", recipe.Id);
                return Result.Fail<IReadOnlyList<FirearmLink>>(exception.ToError());
            }
        }

        public async Task<Result<IReadOnlyList<FirearmChoice>>> FindFirearmChoicesAsync(
            Recipe            recipe,
            CancellationToken cancellationToken = default)
        {
            Result<IReadOnlyList<FirearmLink>> links =
                await FindFirearmLinksAsync(recipe, cancellationToken).ConfigureAwait(false);
            if (links.IsFailed)
            {
                return links.ToResult();
            }

            try
            {
                // Fisher can't filter on an MlrbId other than the document's own ID, so this filters in memory.
                IReadOnlyList<Firearm> firearms =
                    await _session.Query<Firearm>().ToListAsync(cancellationToken).ConfigureAwait(false);
                IReadOnlyList<SimpleRangeSession> rangeSessions =
                    await _session.Query<SimpleRangeSession>()
                                  .Where(rangeSession => rangeSession.IsActive)
                                  .ToListAsync(cancellationToken)
                                  .ConfigureAwait(false);

                return links.Value.Select(link => CreateChoice(link.Firearm, link))
                            .Concat(firearms.Where(firearm => !recipe.FirearmIds.Contains(firearm.Id) &&
                                                              RecipeValidator.ValidateFirearm(firearm, recipe.CartridgeId)
                                                                             .IsSuccess)
                                            .OrderBy(firearm => firearm.Name, StringComparer.OrdinalIgnoreCase)
                                            .Select(firearm => CreateChoice(firearm, null)))
                            .ToArray();

                FirearmChoice CreateChoice(Firearm firearm, FirearmLink? link) => new(
                    firearm, link, rangeSessions.Where(rangeSession => rangeSession.IsFor(firearm))
                                                .OrderByDescending(rangeSession => rangeSession.EventDate)
                                                .ToArray());
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to find the firearms for recipe {RecipeId}.", recipe.Id);
                return Result.Fail<IReadOnlyList<FirearmChoice>>(exception.ToError());
            }
        }

        public async Task<Result<RecipeAttachmentFile>> FindAttachmentFileAsync(
            Recipe            recipe,
            int               attachmentNumber,
            CancellationToken cancellationToken = default)
        {
            Result<RecipeAttachment> found = recipe.FindAttachment(attachmentNumber);
            if (found.IsFailed)
            {
                return found.ToResult();
            }

            RecipeAttachment attachment = found.Value;
            Result<byte[]> bytes =
                await _fileStore.GetAsync(attachment.MediaAssetId, cancellationToken).ConfigureAwait(false);
            if (bytes.IsFailed)
            {
                return bytes.ToResult();
            }

            return SqliteImageAssetStore.ComputeHash(bytes.Value) == attachment.ContentHash
                ? new RecipeAttachmentFile(attachment, bytes.Value)
                : Result.Fail<RecipeAttachmentFile>(
                    $"The stored file of attachment {attachment.Number} ({attachment.FileName}) is damaged: its " +
                    "contents have changed since it was added.");
        }

        public async Task<Result<IReadOnlyList<VelocityDetails>>> FindVelocitiesAsync(
            Recipe            recipe,
            int?              revisionNumber    = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                List<VelocityDetails> velocities = [];
                foreach (RecipeVelocity velocity in recipe.Velocities
                                                          .Where(velocity => revisionNumber is null ||
                                                                             velocity.RevisionNumber == revisionNumber)
                                                          .OrderBy(velocity => velocity.RevisionNumber)
                                                          .ThenBy(velocity => velocity.Number))
                {
                    string? attachmentName =
                        recipe.Attachments.FirstOrDefault(attachment => attachment.Number == velocity.AttachmentNumber)?.FileName;
                    if (velocity.Actual is not { } actual)
                    {
                        velocities.Add(new VelocityDetails(velocity, null, RangeSessionMatch.None)
                        {
                            AttachmentName = attachmentName
                        });
                        continue;
                    }

                    Firearm? firearm = await _session.LoadAsync<Firearm>(actual.FirearmId, cancellationToken)
                                                     .ConfigureAwait(false);
                    if (firearm is null)
                    {
                        return Result.Fail<IReadOnlyList<VelocityDetails>>(
                            $"Firearm {actual.FirearmId} of velocity {velocity.Number} was not found.");
                    }

                    velocities.Add(new VelocityDetails(velocity, firearm.Name,
                                                       await MatchRangeSessionAsync(actual, firearm, cancellationToken)
                                                          .ConfigureAwait(false))
                    {
                        AttachmentName = attachmentName
                    });
                }

                return velocities;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to find the velocities of recipe {RecipeId}.", recipe.Id);
                return Result.Fail<IReadOnlyList<VelocityDetails>>(exception.ToError());
            }
        }

        async Task<RangeSessionMatch> MatchRangeSessionAsync(ActualVelocity    velocity,
                                                             Firearm           firearm,
                                                             CancellationToken cancellationToken)
        {
            if (velocity.RangeSessionId is not { } rangeSessionId)
            {
                return RangeSessionMatch.None;
            }

            SimpleRangeSession? rangeSession =
                await _session.LoadAsync<SimpleRangeSession>(rangeSessionId, cancellationToken).ConfigureAwait(false);
            if (rangeSession is not { IsActive: true })
            {
                return RangeSessionMatch.Deleted;
            }

            return rangeSession.IsFor(firearm) && DateOnly.FromDateTime(rangeSession.EventDate) == velocity.ShotDate
                ? RangeSessionMatch.Matches
                : RangeSessionMatch.Mismatched;
        }

        public async Task<Result<Firearm>> FindFirearmAsync(string?           firearm,
                                                            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(firearm))
            {
                return Result.Fail<Firearm>("A firearm name or ID is required.");
            }

            string text = firearm.Trim();
            try
            {
                Firearm? found = Guid.TryParse(text, out Guid firearmId)
                    ? await _session.LoadAsync<Firearm>(firearmId, cancellationToken).ConfigureAwait(false)
                    : null;
                if (found is null)
                {
                    string nameKey = Firearm.NormalizeName(text);
                    IReadOnlyList<Firearm> matches = await _session.Query<Firearm>()
                                                                   .Where(candidate => candidate.NameKey == nameKey)
                                                                   .ToListAsync(cancellationToken)
                                                                   .ConfigureAwait(false);
                    found = matches.FirstOrDefault();
                }

                return found is null ? Result.Fail<Firearm>($"Firearm '{text}' was not found.") : found;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to find firearm {Firearm}.", text);
                return Result.Fail<Firearm>(exception.ToError());
            }
        }

        public Task<Result<CartridgeCatalogItem>> FindCartridgeAsync(string?           cartridge,
                                                                     CancellationToken cancellationToken = default) =>
            _cartridgeCatalogService.FindCartridgeAsync(cartridge, cancellationToken);

        public async Task<Result<LoadDataMatch>> MatchAsync(LoadDataFile      file,
                                                            CancellationToken cancellationToken = default)
        {
            try
            {
                Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                    await _cartridgeCatalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
                return catalog.IsFailed
                    ? catalog.ToResult()
                    : LoadDataMatch.Create(file, catalog.Value,
                                           await _session.Query<Recipe>().ToListAsync(cancellationToken).ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to match a load data file with the recipes.");
                return Result.Fail<LoadDataMatch>(exception.ToError());
            }
        }

        async Task<Result<IReadOnlyList<RecipeWithCartridge>>> AddCartridgeNamesAsync(
            IEnumerable<Recipe> recipes,
            CancellationToken   cancellationToken)
        {
            Result<Dictionary<MlrbId, string>> names =
                await GetCartridgeNamesAsync(cancellationToken).ConfigureAwait(false);
            if (names.IsFailed)
            {
                return names.ToResult();
            }

            return recipes.Select(recipe => new RecipeWithCartridge(
                                      recipe,
                                      names.Value.GetValueOrDefault(recipe.CartridgeId,
                                                                    recipe.CartridgeId.ToString())))
                          .OrderBy(item => item.CartridgeName, StringComparer.OrdinalIgnoreCase)
                          .ThenBy(item => item.Recipe.Name, StringComparer.OrdinalIgnoreCase)
                          .ToArray();
        }

        async Task<Result<Dictionary<MlrbId, string>>> GetCartridgeNamesAsync(CancellationToken cancellationToken)
        {
            Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                await _cartridgeCatalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
            return catalog.IsFailed
                ? catalog.ToResult()
                : catalog.Value.ToDictionary(item => item.Id, item => item.Name);
        }
    }
}
