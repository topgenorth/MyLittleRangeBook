using Fisher;
using Fisher.Linq;
using JasperFx;
using JasperFx.Events;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    public sealed class RecipeEventWriter : IRecipeEventWriter
    {
        const string StaleMessage =
            "The recipe was changed after you opened it, so nothing was saved. Open it again and repeat your change.";

        readonly ICartridgeCatalogService _cartridgeCatalogService;
        readonly ILogger                  _logger;
        readonly IDocumentSession         _session;

        public RecipeEventWriter(IDocumentSession         session,
                                 ICartridgeCatalogService cartridgeCatalogService,
                                 ILogger                  logger)
        {
            _session                 = session;
            _cartridgeCatalogService = cartridgeCatalogService;
            _logger                  = logger;
        }

        public Task<Result<MlrbId>> CreateAsync(string?           name,
                                                MlrbId            cartridgeId,
                                                RecipeValues      values,
                                                string?           note              = null,
                                                CancellationToken cancellationToken = default)
        {
            RecipeValues normalized = values.Normalize();
            return StartAsync(name, normalized, note,
                              _ => Task.FromResult(Result.Ok(cartridgeId)),
                              (trimmedName, _, commandId, occurredUtc) =>
                                  new RecipeCreated(trimmedName, cartridgeId, normalized, commandId, commandId,
                                                    occurredUtc),
                              cancellationToken);
        }

        public Task<Result<MlrbId>> CreateVariantAsync(MlrbId            parentId,
                                                       int               expectedParentVersion,
                                                       int               parentRevisionNumber,
                                                       string?           name,
                                                       RecipeValues      values,
                                                       string?           note              = null,
                                                       CancellationToken cancellationToken = default)
        {
            RecipeValues normalized = values.Normalize();
            return StartAsync(name, normalized, note,
                              token => ValidateParentAsync(parentId, expectedParentVersion, parentRevisionNumber,
                                                           normalized.Components, token),
                              (trimmedName, cartridgeId, commandId, occurredUtc) =>
                                  new RecipeVariantCreated(trimmedName, cartridgeId, parentId, parentRevisionNumber,
                                                           normalized, commandId, commandId, occurredUtc),
                              cancellationToken);
        }

        public Task<Result<RecipeChange>> ReviseAsync(MlrbId            recipeId,
                                                      int               expectedVersion,
                                                      RecipeValues      values,
                                                      string?           reason            = null,
                                                      CancellationToken cancellationToken = default)
        {
            RecipeValues normalized = values.Normalize();
            return ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
            {
                RecipeValues current = recipe.CurrentRevision.Values;
                if (normalized.Components != current.Components)
                {
                    return Fail("A revision can't change the projectile, powder, or primer. If the load uses a " +
                                "different product, create a variant. If the product was recorded wrongly, correct " +
                                "the recipe.");
                }

                Result validation = RecipeValidator.Validate(normalized);
                if (validation.IsFailed)
                {
                    return Fail(validation);
                }

                return normalized.Details == current.Details
                    ? NothingToRecord()
                    : Record(new RecipeRevised(normalized.Details,
                                               string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
                                               commandId, commandId, occurredUtc));
            }, cancellationToken);
        }

        public Task<Result<RecipeChange>> CorrectAsync(MlrbId            recipeId,
                                                       int               expectedVersion,
                                                       RecipeValues      values,
                                                       CancellationToken cancellationToken = default)
        {
            RecipeValues normalized = values.Normalize();
            return ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
            {
                Result validation = RecipeValidator.Validate(normalized);
                if (validation.IsFailed)
                {
                    return Fail(validation);
                }

                return normalized == recipe.CurrentRevision.Values
                    ? NothingToRecord()
                    : Record(new RecipeCorrected(normalized, commandId, commandId, occurredUtc));
            }, cancellationToken);
        }

        public Task<Result<RecipeChange>> RenameAsync(MlrbId            recipeId,
                                                      int               expectedVersion,
                                                      string?           name,
                                                      CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, async (recipe, commandId, occurredUtc) =>
            {
                Result validation = ValidateName(name);
                if (validation.IsFailed)
                {
                    return validation;
                }

                string trimmedName = name!.Trim();
                if (trimmedName == recipe.Name)
                {
                    return Result.Ok<object?>(null);
                }

                Result uniqueName = await ValidateNameIsFreeAsync(recipe.Id, recipe.CartridgeId, trimmedName,
                                                                  cancellationToken).ConfigureAwait(false);
                return uniqueName.IsFailed
                    ? uniqueName
                    : Result.Ok<object?>(new RecipeRenamed(trimmedName, commandId, commandId, occurredUtc));
            }, cancellationToken);

        public Task<Result<RecipeChange>> AddNoteAsync(MlrbId            recipeId,
                                                       int               expectedVersion,
                                                       string?           text,
                                                       CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (_, commandId, occurredUtc) =>
                            string.IsNullOrWhiteSpace(text)
                                ? Fail("The text of the note is required.")
                                : Record(new RecipeNoteAdded(text.Trim(), commandId, commandId, occurredUtc)),
                        cancellationToken);

        public Task<Result<RecipeChange>> LinkFirearmAsync(MlrbId            recipeId,
                                                           int               expectedVersion,
                                                           Guid              firearmId,
                                                           CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, async (recipe, commandId, occurredUtc) =>
            {
                if (recipe.FirearmIds.Contains(firearmId))
                {
                    return Result.Ok<object?>(null);
                }

                Result firearm = await ValidateFirearmAsync(firearmId, recipe.CartridgeId, cancellationToken)
                                    .ConfigureAwait(false);
                return firearm.IsFailed
                    ? firearm
                    : Result.Ok<object?>(new RecipeLinkedToFirearm(firearmId, commandId, commandId, occurredUtc));
            }, cancellationToken);

        public Task<Result<RecipeChange>> UnlinkFirearmAsync(MlrbId            recipeId,
                                                             int               expectedVersion,
                                                             Guid              firearmId,
                                                             CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
                            recipe.FirearmIds.Contains(firearmId)
                                ? Record(new RecipeUnlinkedFromFirearm(firearmId, commandId, commandId, occurredUtc))
                                : NothingToRecord(),
                        cancellationToken);

        public Task<Result<RecipeChange>> ArchiveAsync(MlrbId            recipeId,
                                                       int               expectedVersion,
                                                       CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
                            recipe.IsArchived
                                ? NothingToRecord()
                                : Record(new RecipeArchived(commandId, commandId, occurredUtc)),
                        cancellationToken, true);

        public Task<Result<RecipeChange>> RestoreAsync(MlrbId            recipeId,
                                                       int               expectedVersion,
                                                       CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
                            recipe.IsArchived
                                ? Record(new RecipeRestored(commandId, commandId, occurredUtc))
                                : NothingToRecord(),
                        cancellationToken, true);

        /// <summary>
        ///     Starts a recipe's stream with the event that <paramref name="createEvent" /> returns.
        /// </summary>
        async Task<Result<MlrbId>> StartAsync(string?                                            name,
                                              RecipeValues                                       values,
                                              string?                                            note,
                                              Func<CancellationToken, Task<Result<MlrbId>>>      findCartridgeId,
                                              Func<string, MlrbId, Guid, DateTimeOffset, object> createEvent,
                                              CancellationToken                                  cancellationToken)
        {
            Result validation = Result.Merge(ValidateName(name), RecipeValidator.Validate(values));
            if (validation.IsFailed)
            {
                return validation;
            }

            try
            {
                Result<MlrbId> cartridgeId = await findCartridgeId(cancellationToken).ConfigureAwait(false);
                if (cartridgeId.IsFailed)
                {
                    return cartridgeId;
                }

                Result cartridge = await ValidateCartridgeAsync(cartridgeId.Value, cancellationToken)
                                      .ConfigureAwait(false);
                if (cartridge.IsFailed)
                {
                    return cartridge;
                }

                string trimmedName = name!.Trim();
                MlrbId recipeId    = new();
                Result uniqueName = await ValidateNameIsFreeAsync(recipeId, cartridgeId.Value, trimmedName,
                                                                  cancellationToken).ConfigureAwait(false);
                if (uniqueName.IsFailed)
                {
                    return uniqueName;
                }

                Guid           commandId   = Guid.CreateVersion7();
                DateTimeOffset occurredUtc = DateTimeOffset.UtcNow;
                List<object>   events      = [createEvent(trimmedName, cartridgeId.Value, commandId, occurredUtc)];
                if (!string.IsNullOrWhiteSpace(note))
                {
                    events.Add(new RecipeNoteAdded(note.Trim(), commandId, commandId, occurredUtc));
                }

                _session.Events.StartStream<Recipe>(recipeId.ToGuid(), events.ToArray());
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return recipeId;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to create recipe {RecipeName}.", name);
                return Result.Fail<MlrbId>(exception.ToError());
            }
        }

        /// <summary>
        ///     Returns the parent's cartridge if a variant with these components can be created from the revision.
        /// </summary>
        async Task<Result<MlrbId>> ValidateParentAsync(MlrbId            parentId,
                                                       int               expectedVersion,
                                                       int               revisionNumber,
                                                       RecipeComponents  components,
                                                       CancellationToken cancellationToken)
        {
            IReadOnlyList<Recipe> parents = await _session.Query<Recipe>()
                                                          .Where(recipe => recipe.Id == parentId)
                                                          .ToListAsync(cancellationToken)
                                                          .ConfigureAwait(false);
            if (parents.Count == 0)
            {
                return Result.Fail<MlrbId>($"Recipe {parentId} was not found.");
            }

            Recipe parent = parents[0];
            if (parent.Version != expectedVersion)
            {
                return Result.Fail<MlrbId>(StaleMessage);
            }

            Result<RecipeRevision> revision = parent.FindRevision(revisionNumber);
            if (revision.IsFailed)
            {
                return revision.ToResult();
            }

            return components.IsSameAs(revision.Value.Values.Components)
                ? Result.Fail<MlrbId>($"A variant needs a different projectile, powder, or primer than revision " +
                                      $"{revisionNumber} of '{parent.Name}'. To change anything else, revise the recipe.")
                : parent.CartridgeId;
        }

        /// <summary>
        ///     Appends the event that <paramref name="decide" /> returns, or nothing if it returns null.
        /// </summary>
        async Task<Result<RecipeChange>> ChangeAsync(
            MlrbId                                                    recipeId,
            int                                                       expectedVersion,
            Func<Recipe, Guid, DateTimeOffset, Task<Result<object?>>> decide,
            CancellationToken                                         cancellationToken,
            bool                                                      allowArchived = false)
        {
            try
            {
                IEventStream<Recipe> stream = await _session.Events
                                                            .FetchForWriting<Recipe>(recipeId.ToGuid(), cancellationToken)
                                                            .ConfigureAwait(false);
                Recipe? recipe = stream.Aggregate;
                if (recipe is null)
                {
                    return Result.Fail<RecipeChange>($"Recipe {recipeId} was not found.");
                }

                if (stream.CurrentVersion != expectedVersion)
                {
                    return Result.Fail<RecipeChange>(StaleMessage);
                }

                if (recipe.IsArchived && !allowArchived)
                {
                    return Result.Fail<RecipeChange>(
                        $"Recipe '{recipe.Name}' is archived. Restore it before you change it.");
                }

                int revisionNumber = recipe.CurrentRevision.Number;
                Result<object?> decision = await decide(recipe, Guid.CreateVersion7(), DateTimeOffset.UtcNow)
                                              .ConfigureAwait(false);
                if (decision.IsFailed)
                {
                    return decision.ToResult<RecipeChange>();
                }

                if (decision.Value is not { } recipeEvent)
                {
                    return new RecipeChange(false, revisionNumber);
                }

                stream.AppendOne(recipeEvent);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return new RecipeChange(true, recipeEvent is RecipeRevised ? revisionNumber + 1 : revisionNumber);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ConcurrencyException)
            {
                return Result.Fail<RecipeChange>(StaleMessage);
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to change recipe {RecipeId}.", recipeId);
                return Result.Fail<RecipeChange>(exception.ToError());
            }
        }

        async Task<Result> ValidateCartridgeAsync(MlrbId cartridgeId, CancellationToken cancellationToken)
        {
            Result<IReadOnlyList<CartridgeCatalogItem>> catalog =
                await _cartridgeCatalogService.GetAllAsync(true, cancellationToken).ConfigureAwait(false);
            if (catalog.IsFailed)
            {
                return catalog.ToResult();
            }

            CartridgeCatalogItem? cartridge = catalog.Value.FirstOrDefault(item => item.Id == cartridgeId);
            if (cartridge is null)
            {
                return Result.Fail($"Cartridge {cartridgeId} was not found.");
            }

            return Result.OkIf(cartridge.IsActive,
                               $"Cartridge '{cartridge.Name}' is retired, so it can't be used for a new recipe.");
        }

        async Task<Result> ValidateFirearmAsync(Guid              firearmId,
                                                MlrbId            cartridgeId,
                                                CancellationToken cancellationToken)
        {
            Firearm? firearm = await _session.LoadAsync<Firearm>(firearmId, cancellationToken).ConfigureAwait(false);
            if (firearm is null)
            {
                return Result.Fail($"Firearm {firearmId} was not found.");
            }

            if (firearm.CartridgeId == MlrbId.Empty)
            {
                return Result.Fail($"Firearm '{firearm.Name}' has no cartridge. Set its cartridge before you link it.");
            }

            return Result.OkIf(firearm.CartridgeId == cartridgeId,
                               $"Firearm '{firearm.Name}' is not chambered in exactly the same cartridge as the recipe.");
        }

        async Task<Result> ValidateNameIsFreeAsync(MlrbId            recipeId,
                                                   MlrbId            cartridgeId,
                                                   string            name,
                                                   CancellationToken cancellationToken)
        {
            string nameKey = Recipe.CreateNameKey(cartridgeId, name);
            IReadOnlyList<Recipe> recipes = await _session.Query<Recipe>()
                                                          .Where(recipe => recipe.NameKey == nameKey)
                                                          .ToListAsync(cancellationToken)
                                                          .ConfigureAwait(false);
            Recipe? existing = recipes.FirstOrDefault(recipe => recipe.Id != recipeId);
            if (existing is null)
            {
                return Result.Ok();
            }

            return Result.Fail(existing.IsArchived
                                   ? $"An archived recipe for this cartridge is already named '{existing.Name}'. " +
                                     "Restore it, or choose another name."
                                   : $"A recipe for this cartridge is already named '{existing.Name}'.");
        }

        static Result ValidateName(string? name) =>
            Result.FailIf(string.IsNullOrWhiteSpace(name), "A recipe name is required.");

        static Task<Result<object?>> Record(object recipeEvent) => Task.FromResult(Result.Ok<object?>(recipeEvent));

        static Task<Result<object?>> NothingToRecord() => Task.FromResult(Result.Ok<object?>(null));

        static Task<Result<object?>> Fail(string message) => Task.FromResult(Result.Fail<object?>(message));

        static Task<Result<object?>> Fail(Result failure) => Task.FromResult(failure.ToResult<object?>());
    }
}
