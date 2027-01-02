using Fisher;
using Fisher.Linq;
using JasperFx;
using JasperFx.Events;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.ImageAssets;
using MyLittleRangeBook.IO;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Recipes
{
    public sealed class RecipeEventWriter : IRecipeEventWriter
    {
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
                                                CancellationToken cancellationToken = default) =>
            CreateAsync(name, cartridgeId, values, note, null, null, cancellationToken);

        public Task<Result<MlrbId>> CreateAsync(string?              name,
                                                MlrbId               cartridgeId,
                                                RecipeValues         values,
                                                string?              note,
                                                PredictedVelocity?   velocity,
                                                NewRecipeAttachment? file,
                                                CancellationToken    cancellationToken = default)
        {
            const int            number             = 1;
            RecipeValues         normalized         = values.Normalize();
            NewRecipeAttachment? normalizedFile     = file?.Normalize();
            PredictedVelocity?   normalizedVelocity = velocity is null
                ? null
                : velocity.Normalize() with { AttachmentNumber = file is null ? null : number };
            Result validation = Result.Merge(
                RecipeValidator.ValidateNew(name, cartridgeId, normalized),
                normalizedVelocity is null ? Result.Ok() : RecipeValidator.Validate(normalizedVelocity),
                normalizedFile is null ? Result.Ok() : RecipeValidator.Validate(normalizedFile));
            return StartAsync(name, note, validation,
                              _ => Task.FromResult(Result.Ok(cartridgeId)),
                              (trimmedName, _, commandId, occurredUtc) =>
                              {
                                  List<object> events =
                                  [
                                      new RecipeCreated(trimmedName, cartridgeId, normalized, commandId, commandId,
                                                        occurredUtc)
                                  ];
                                  if (normalizedFile is not null)
                                  {
                                      events.Add(Attach(normalizedFile, number, 1, commandId, occurredUtc));
                                  }

                                  if (normalizedVelocity is not null)
                                  {
                                      events.Add(new RecipePredictedVelocityAdded(1, normalizedVelocity, commandId,
                                                                                  commandId, occurredUtc));
                                  }

                                  return events;
                              },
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
            return StartAsync(name, note,
                              Result.Merge(RecipeValidator.ValidateName(name), RecipeValidator.Validate(normalized)),
                              token => ValidateParentAsync(parentId, expectedParentVersion, parentRevisionNumber,
                                                           normalized.Components, token),
                              (trimmedName, cartridgeId, commandId, occurredUtc) =>
                              [
                                  new RecipeVariantCreated(trimmedName, cartridgeId, parentId, parentRevisionNumber,
                                                           normalized, commandId, commandId, occurredUtc)
                              ],
                              cancellationToken);
        }

        public Task<Result<RecipeChange>> ReviseAsync(MlrbId            recipeId,
                                                      int               expectedVersion,
                                                      RecipeValues      values,
                                                      string?           reason            = null,
                                                      CancellationToken cancellationToken = default) =>
            ReviseAsync(recipeId, expectedVersion, values, reason, null, cancellationToken);

        public Task<Result<RecipeChange>> ReviseAsync(MlrbId             recipeId,
                                                      int                expectedVersion,
                                                      RecipeValues       values,
                                                      string?            reason,
                                                      PredictedVelocity? velocity,
                                                      CancellationToken  cancellationToken = default)
        {
            RecipeValues       normalized         = values.Normalize();
            PredictedVelocity? normalizedVelocity = velocity?.Normalize();
            return ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
            {
                RecipeValues current = recipe.CurrentRevision.Values;
                Result validation = Result.Merge(
                    RecipeValidator.ValidateRevision(current, normalized),
                    RecipeValidator.ValidateRevisionVelocity(recipe.CurrentRevision, normalized, normalizedVelocity),
                    normalizedVelocity is null ? Result.Ok() : RecipeValidator.Validate(normalizedVelocity),
                    FindSource(recipe, normalizedVelocity?.AttachmentNumber));
                if (validation.IsFailed)
                {
                    return Fail(validation);
                }

                if (normalized.Details == current.Details)
                {
                    return NothingToRecord();
                }

                RecipeRevised revised = new(normalized.Details, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
                                            commandId, commandId, occurredUtc);
                return Task.FromResult(normalizedVelocity is null
                                           ? Recorded(revised)
                                           : Recorded(revised, new RecipePredictedVelocityAdded(
                                                          recipe.CurrentRevision.Number + 1, normalizedVelocity, commandId,
                                                          commandId, occurredUtc)));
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
                Result validation = RecipeValidator.ValidateName(name);
                if (validation.IsFailed)
                {
                    return validation;
                }

                string trimmedName = name!.Trim();
                if (trimmedName == recipe.Name)
                {
                    return NothingRecorded;
                }

                Result uniqueName = await ValidateNameIsFreeAsync(recipe.Id, recipe.CartridgeId, trimmedName,
                                                                  cancellationToken).ConfigureAwait(false);
                return uniqueName.IsFailed
                    ? uniqueName
                    : Recorded(new RecipeRenamed(trimmedName, commandId, commandId, occurredUtc));
            }, cancellationToken);

        public Task<Result<RecipeChange>> AddNoteAsync(MlrbId            recipeId,
                                                       int               expectedVersion,
                                                       string?           text,
                                                       CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (_, commandId, occurredUtc) =>
            {
                Result validation = RecipeValidator.ValidateNote(text);
                return validation.IsFailed
                    ? Fail(validation)
                    : Record(new RecipeNoteAdded(text!.Trim(), commandId, commandId, occurredUtc));
            }, cancellationToken);

        public Task<Result<RecipeChange>> LinkFirearmAsync(MlrbId            recipeId,
                                                           int               expectedVersion,
                                                           Guid              firearmId,
                                                           CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, async (recipe, commandId, occurredUtc) =>
            {
                if (recipe.FirearmIds.Contains(firearmId))
                {
                    return NothingRecorded;
                }

                Result firearm = await ValidateFirearmAsync(firearmId, recipe.CartridgeId, cancellationToken)
                                    .ConfigureAwait(false);
                return firearm.IsFailed
                    ? firearm
                    : Recorded(new RecipeLinkedToFirearm(firearmId, commandId, commandId, occurredUtc));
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

        public Task<Result<RecipeChange>> AddPredictedVelocityAsync(MlrbId            recipeId,
                                                                    int               expectedVersion,
                                                                    PredictedVelocity velocity,
                                                                    int?              revisionNumber    = null,
                                                                    CancellationToken cancellationToken = default)
        {
            PredictedVelocity normalized = velocity.Normalize();
            return ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
            {
                Result<RecipeRevision> revision   = recipe.FindRevision(revisionNumber);
                Result                 validation = Result.Merge(revision.ToResult(), RecipeValidator.Validate(normalized),
                                                                 FindSource(recipe, normalized.AttachmentNumber));
                return validation.IsFailed
                    ? Fail(validation)
                    : Record(new RecipePredictedVelocityAdded(revision.Value.Number, normalized, commandId, commandId,
                                                              occurredUtc));
            }, cancellationToken);
        }

        public Task<Result<RecipeChange>> AddActualVelocityAsync(MlrbId            recipeId,
                                                                 int               expectedVersion,
                                                                 ActualVelocity    velocity,
                                                                 int?              revisionNumber    = null,
                                                                 CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, async (recipe, commandId, occurredUtc) =>
            {
                Result<RecipeRevision> revision = recipe.FindRevision(revisionNumber);
                Result                 found = Result.Merge(revision.ToResult(), FindSource(recipe, velocity.AttachmentNumber));
                if (found.IsFailed)
                {
                    return found;
                }

                // A linked firearm is accepted even if its cartridge has changed since.
                bool isLinked = recipe.FirearmIds.Contains(velocity.FirearmId);
                if (!isLinked)
                {
                    Result firearm = await ValidateFirearmAsync(velocity.FirearmId, recipe.CartridgeId,
                                                                cancellationToken).ConfigureAwait(false);
                    if (firearm.IsFailed)
                    {
                        return firearm;
                    }
                }

                DateOnly         today    = DateOnly.FromDateTime(DateTime.Now);
                Result<DateOnly> shotDate = await FindShotDateAsync(velocity, today, cancellationToken)
                                               .ConfigureAwait(false);
                if (shotDate.IsFailed)
                {
                    return shotDate.ToResult();
                }

                ActualVelocity dated      = velocity.Normalize() with { ShotDate = shotDate.Value };
                Result         validation = RecipeValidator.Validate(dated, today);
                if (validation.IsFailed)
                {
                    return validation;
                }

                RecipeActualVelocityAdded added = new(revision.Value.Number, dated, commandId, commandId, occurredUtc);
                return isLinked
                    ? Recorded(added)
                    : Recorded(new RecipeLinkedToFirearm(velocity.FirearmId, commandId, commandId, occurredUtc), added);
            }, cancellationToken);

        public Task<Result<RecipeChange>> RemoveVelocityAsync(MlrbId            recipeId,
                                                              int               expectedVersion,
                                                              int               velocityNumber,
                                                              CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
                            recipe.Velocities.Any(velocity => velocity.Number == velocityNumber)
                                ? Record(new RecipeVelocityRemoved(velocityNumber, commandId, commandId, occurredUtc))
                                : Fail($"Recipe '{recipe.Name}' has no velocity {velocityNumber}."),
                        cancellationToken);

        public Task<Result<RecipeChange>> AddAttachmentsAsync(MlrbId                             recipeId,
                                                              int                                expectedVersion,
                                                              IReadOnlyList<NewRecipeAttachment> attachments,
                                                              int?                               revisionNumber,
                                                              CancellationToken                  cancellationToken = default)
        {
            NewRecipeAttachment[] files = attachments.Select(attachment => attachment.Normalize()).ToArray();
            return ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
            {
                if (revisionNumber is not null && recipe.FindRevision(revisionNumber) is { IsFailed: true } revision)
                {
                    return Fail(revision.ToResult());
                }

                string[] hashes = files.Select(file => SqliteImageAssetStore.ComputeHash(file.Bytes)).ToArray();
                Result validation = Result.Merge(files.Select((file, index) => ValidateFile(
                                                                  recipe, files, hashes, index, revisionNumber)).ToArray());
                if (validation.IsFailed)
                {
                    return Fail(validation);
                }

                return Task.FromResult(Recorded(files.Select(object (file, index) => Attach(
                                                                 file, recipe.NextAttachmentNumber + index, revisionNumber,
                                                                 commandId, occurredUtc)).ToArray()));
            }, cancellationToken);
        }

        /// <summary>
        ///     Queues the contents of a file, and returns the event that attaches it. Both are saved with the session.
        /// </summary>
        RecipeAttachmentAdded Attach(NewRecipeAttachment file,
                                     int                 number,
                                     int?                revisionNumber,
                                     Guid                commandId,
                                     DateTimeOffset      occurredUtc)
        {
            QueuedImageAsset stored = SqliteImageAssetStore.Queue(_session, file.Bytes);
            string mediaType = RecipeAttachmentKinds.FindImageMediaType(file.Bytes) ??
                               FileExtensions.GetMimeType(Path.GetExtension(file.FileName));
            return new RecipeAttachmentAdded(number, revisionNumber, file.Kind, file.FileName, mediaType, stored.ByteLength,
                                             stored.ContentHash, stored.ImageId, file.Note, commandId, commandId, occurredUtc);
        }

        /// <summary>
        ///     Checks one of the files to attach. The errors name the file if there are others.
        /// </summary>
        static Result ValidateFile(Recipe                recipe,
                                   NewRecipeAttachment[] files,
                                   string[]              hashes,
                                   int                   index,
                                   int?                  revisionNumber)
        {
            Result            rules = RecipeValidator.Validate(files[index]);
            RecipeAttachment? same  = recipe.Attachments.FirstOrDefault(
                existing => existing.RevisionNumber == revisionNumber && existing.ContentHash == hashes[index]);
            int    first  = Array.IndexOf(hashes, hashes[index]);
            Result unique = Result.Merge(
                Result.FailIf(same is not null,
                              "The same file is already attached to " +
                              (revisionNumber is null ? "the whole recipe" : $"revision {revisionNumber}") +
                              $", as attachment {same?.Number} ({same?.FileName})."),
                Result.FailIf(rules.IsSuccess && first < index, $"This is the same file as {files[first].FileName}."));
            Result validation = Result.Merge(rules, unique);
            return validation.IsSuccess || files.Length == 1
                ? validation
                : Result.Fail(validation.Errors.Select(error => $"{files[index].FileName}: {error.Message}"));
        }

        public Task<Result<RecipeChange>> RemoveAttachmentAsync(MlrbId            recipeId,
                                                                int               expectedVersion,
                                                                int               attachmentNumber,
                                                                CancellationToken cancellationToken = default) =>
            ChangeAsync(recipeId, expectedVersion, (recipe, commandId, occurredUtc) =>
            {
                Result<RecipeAttachment> attachment = recipe.FindAttachment(attachmentNumber);
                return attachment.IsFailed
                    ? Fail(attachment.ToResult())
                    : Record(new RecipeAttachmentRemoved(attachmentNumber, commandId, commandId, occurredUtc));
            }, cancellationToken);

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
        ///     Starts a recipe's stream with the events that <paramref name="createEvents" /> returns, and then the note.
        /// </summary>
        /// <param name="validation">The result of the rules that need nothing from the database.</param>
        async Task<Result<MlrbId>> StartAsync(string?                                                  name,
                                              string?                                                  note,
                                              Result                                                   validation,
                                              Func<CancellationToken, Task<Result<MlrbId>>>            findCartridgeId,
                                              Func<string, MlrbId, Guid, DateTimeOffset, List<object>> createEvents,
                                              CancellationToken                                        cancellationToken)
        {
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
                List<object>   events      = createEvents(trimmedName, cartridgeId.Value, commandId, occurredUtc);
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
                return Result.Fail<MlrbId>(new StaleRecipeError());
            }

            Result<RecipeRevision> revision = parent.FindRevision(revisionNumber);
            if (revision.IsFailed)
            {
                return revision.ToResult();
            }

            Result products = RecipeValidator.ValidateVariantProducts(parent, revision.Value, components);
            return products.IsFailed ? products : parent.CartridgeId;
        }

        /// <summary>
        ///     Appends the events that <paramref name="decide" /> returns, in one save.
        /// </summary>
        async Task<Result<RecipeChange>> ChangeAsync(
            MlrbId                                                     recipeId,
            int                                                        expectedVersion,
            Func<Recipe, Guid, DateTimeOffset, Task<Result<object[]>>> decide,
            CancellationToken                                          cancellationToken,
            bool                                                       allowArchived = false)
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
                    return Result.Fail<RecipeChange>(new StaleRecipeError());
                }

                if (recipe.IsArchived && !allowArchived)
                {
                    return Result.Fail<RecipeChange>(
                        $"Recipe '{recipe.Name}' is archived. Restore it before you change it.");
                }

                int revisionNumber = recipe.CurrentRevision.Number;
                Result<object[]> decision = await decide(recipe, Guid.CreateVersion7(), DateTimeOffset.UtcNow)
                                               .ConfigureAwait(false);
                if (decision.IsFailed)
                {
                    return decision.ToResult<RecipeChange>();
                }

                object[] recipeEvents = decision.Value;
                if (recipeEvents.Length == 0)
                {
                    return new RecipeChange(false, revisionNumber);
                }

                stream.AppendMany(recipeEvents);
                await _session.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return new RecipeChange(true, recipeEvents.Any(recipeEvent => recipeEvent is RecipeRevised)
                                            ? revisionNumber + 1
                                            : revisionNumber);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ConcurrencyException)
            {
                return Result.Fail<RecipeChange>(new StaleRecipeError());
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
            return cartridge is null
                ? Result.Fail($"Cartridge {cartridgeId} was not found.")
                : RecipeValidator.ValidateCartridge(cartridge);
        }

        async Task<Result> ValidateFirearmAsync(Guid              firearmId,
                                                MlrbId            cartridgeId,
                                                CancellationToken cancellationToken)
        {
            Firearm? firearm = await _session.LoadAsync<Firearm>(firearmId, cancellationToken).ConfigureAwait(false);
            return firearm is null
                ? Result.Fail($"Firearm {firearmId} was not found.")
                : RecipeValidator.ValidateFirearm(firearm, cartridgeId);
        }

        /// <summary>
        ///     Returns the date to record for a velocity: the one of its range session, the one that was given, or today.
        /// </summary>
        async Task<Result<DateOnly>> FindShotDateAsync(ActualVelocity    velocity,
                                                       DateOnly          today,
                                                       CancellationToken cancellationToken)
        {
            if (velocity.RangeSessionId is not { } rangeSessionId)
            {
                return velocity.ShotDate ?? today;
            }

            SimpleRangeSession? rangeSession =
                await _session.LoadAsync<SimpleRangeSession>(rangeSessionId, cancellationToken).ConfigureAwait(false);
            if (rangeSession is not { IsActive: true })
            {
                return Result.Fail<DateOnly>($"Range session {rangeSessionId} was not found.");
            }

            // Range sessions refer to their firearm by name.
            Firearm? firearm =
                await _session.LoadAsync<Firearm>(velocity.FirearmId, cancellationToken).ConfigureAwait(false);
            if (firearm is null)
            {
                return Result.Fail<DateOnly>($"Firearm {velocity.FirearmId} was not found.");
            }

            Result validation = RecipeValidator.ValidateRangeSession(velocity, rangeSession, firearm);
            return validation.IsFailed ? validation : DateOnly.FromDateTime(rangeSession.EventDate);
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

        /// <summary>
        ///     Checks that the recipe has the attachment that a velocity was read from, if it was.
        /// </summary>
        static Result FindSource(Recipe recipe, int? attachmentNumber) =>
            attachmentNumber is { } number ? recipe.FindAttachment(number).ToResult() : Result.Ok();

        static Result<object[]> NothingRecorded => Recorded();

        static Result<object[]> Recorded(params object[] recipeEvents) => Result.Ok(recipeEvents);

        static Task<Result<object[]>> Record(object recipeEvent) => Task.FromResult(Recorded(recipeEvent));

        static Task<Result<object[]>> NothingToRecord() => Task.FromResult(NothingRecorded);

        static Task<Result<object[]>> Fail(string message) => Task.FromResult(Result.Fail<object[]>(message));

        static Task<Result<object[]>> Fail(Result failure) => Task.FromResult(failure.ToResult<object[]>());
    }
}
