using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Recipes
{
    [RegisterCommands("recipes")]
    public sealed class RecipeCommands : MlrbCommandBase
    {
        readonly ILoadDataFileReader _loadDataReader;
        readonly IRecipeReader       _reader;
        readonly IRecipeEventWriter  _writer;

        public RecipeCommands(ILogger             logger,
                              ICliDisplay         cliDisplay,
                              IRecipeReader       reader,
                              IRecipeEventWriter  writer,
                              ILoadDataFileReader loadDataReader) : base(logger, cliDisplay)
        {
            _reader         = reader;
            _writer         = writer;
            _loadDataReader = loadDataReader;
        }

        /// <summary>
        ///     Add a recipe. Lengths are in inches and weights in grains unless you give a unit. The values can be read from
        ///     a QuickLOAD or Gordon's Reloading Tool file, and options that you give replace what is in the file.
        ///     The cartridge, projectile, powder, charge weight, and primer are required unless the file has them.
        /// </summary>
        /// <param name="name">The name of the recipe, which must be unique for its cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="projectileMake">The maker of the projectile.</param>
        /// <param name="projectileModel">The model of the projectile.</param>
        /// <param name="projectileWeight">The weight of the projectile.</param>
        /// <param name="powderMake">The maker of the powder.</param>
        /// <param name="powderType">The type of the powder.</param>
        /// <param name="chargeWeight">The weight of powder in one round.</param>
        /// <param name="primerMake">The maker of the primer.</param>
        /// <param name="primerType">The type of the primer.</param>
        /// <param name="projectileWeightUnit">gr or g.</param>
        /// <param name="chargeWeightUnit">gr or g.</param>
        /// <param name="uniquetek">The setting of the UniqueTek powder bar.</param>
        /// <param name="coal">The cartridge overall length.</param>
        /// <param name="coalUnit">in or mm.</param>
        /// <param name="cbto">The length from the cartridge base to the ogive.</param>
        /// <param name="cbtoUnit">in or mm.</param>
        /// <param name="projectileLength">The length of the projectile.</param>
        /// <param name="projectileLengthUnit">in or mm.</param>
        /// <param name="caseMake">The maker of the case.</param>
        /// <param name="headstamp">The headstamp of the case.</param>
        /// <param name="caseCapacity">The internal volume of the case.</param>
        /// <param name="caseCapacityUnit">grH2O (grains of water) or cm3.</param>
        /// <param name="caseLength">The length of the case.</param>
        /// <param name="caseLengthUnit">in or mm.</param>
        /// <param name="note">A note about the recipe.</param>
        /// <param name="predictedVelocity">The muzzle velocity that reloading software calculated for this load.</param>
        /// <param name="predictedVelocityUnit">ft/s or m/s.</param>
        /// <param name="velocitySource">What calculated the velocity, such as QuickLOAD.</param>
        /// <param name="barrelLength">The barrel length that the velocity was calculated for.</param>
        /// <param name="barrelLengthUnit">in or mm.</param>
        /// <param name="noVelocity">Leave out the predicted velocity of the file.</param>
        /// <param name="file">The path of the file to read, which is also attached to the recipe.</param>
        /// <param name="yes">Save what was read from the file. Without this, it is only shown.</param>
        [Command("add")]
        [UsedImplicitly]
        public Task<int> Add(
            string name,
            string? cartridge = null,
            string? projectileMake = null,
            string? projectileModel = null,
            decimal? projectileWeight = null,
            string? powderMake = null,
            string? powderType = null,
            decimal? chargeWeight = null,
            string? primerMake = null,
            string? primerType = null,
            string? projectileWeightUnit = null,
            string? chargeWeightUnit = null,
            int? uniquetek = null,
            decimal? coal = null,
            string? coalUnit = null,
            decimal? cbto = null,
            string? cbtoUnit = null,
            decimal? projectileLength = null,
            string? projectileLengthUnit = null,
            string? caseMake = null,
            string? headstamp = null,
            decimal? caseCapacity = null,
            string? caseCapacityUnit = null,
            decimal? caseLength = null,
            string? caseLengthUnit = null,
            string? note = null,
            decimal? predictedVelocity = null,
            string? predictedVelocityUnit = null,
            string? velocitySource = null,
            decimal? barrelLength = null,
            string? barrelLengthUnit = null,
            bool noVelocity = false,
            string? file = null,
            bool yes = false,
            CancellationToken cancellationToken = default)
        {
            RecipeOptions options = new()
            {
                ProjectileMake = projectileMake,
                ProjectileModel = projectileModel,
                ProjectileWeight = projectileWeight,
                PowderMake = powderMake,
                PowderType = powderType,
                ChargeWeight = chargeWeight,
                PrimerMake = primerMake,
                PrimerType = primerType,
                ProjectileWeightUnit = projectileWeightUnit,
                ChargeWeightUnit = chargeWeightUnit,
                UniqueTek = uniquetek,
                Coal = coal,
                CoalUnit = coalUnit,
                Cbto = cbto,
                CbtoUnit = cbtoUnit,
                ProjectileLength = projectileLength,
                ProjectileLengthUnit = projectileLengthUnit,
                CaseMake = caseMake,
                Headstamp = headstamp,
                CaseCapacity = caseCapacity,
                CaseCapacityUnit = caseCapacityUnit,
                CaseLength = caseLength,
                CaseLengthUnit = caseLengthUnit
            };
            PredictedVelocityOptions velocityOptions = new()
            {
                Velocity = predictedVelocity,
                VelocityUnit = predictedVelocityUnit,
                Source = velocitySource,
                BarrelLength = barrelLength,
                BarrelLengthUnit = barrelLengthUnit,
                NoVelocity = noVelocity
            };
            return RunAsync("add", async () =>
            {
                NewRecipeAttachment? attachment = null;
                LoadDataMatch?       match      = null;
                if (file is not null)
                {
                    Result<NewRecipeAttachment> read =
                        await ReadAttachmentAsync(file, null, cancellationToken).ConfigureAwait(false);
                    if (read.IsFailed)
                    {
                        return read.ToResult();
                    }

                    Result<LoadDataMatch> matched =
                        await ReadLoadDataAsync(read.Value.FileName, read.Value.Bytes, cancellationToken).ConfigureAwait(false);
                    Result hasLoad = matched.IsFailed ? matched.ToResult() : RequireLoad(read.Value.FileName, matched.Value);
                    if (hasLoad.IsFailed)
                    {
                        return hasLoad;
                    }

                    match      = matched.Value;
                    attachment = read.Value with { Kind = match.File.Kind };
                    PrintFile(attachment.FileName, match);
                }

                Result<CartridgeCatalogItem> usedCartridge =
                    cartridge is null && match?.Cartridge is { } cartridgeInFile
                        ? cartridgeInFile
                        : await _reader.FindCartridgeAsync(cartridge, cancellationToken).ConfigureAwait(false);
                Result<RecipeValues> values =
                    options.ApplyTo(match?.ToValues() ?? RecipeOptions.Blank, RecipeOptions.Blank);
                Result<PredictedVelocity?> velocity = velocityOptions.ApplyTo(match?.File);
                Result given = Result.Merge(usedCartridge.ToResult(), values.ToResult(), velocity.ToResult());
                if (given.IsFailed)
                {
                    return given;
                }

                if (match is not null)
                {
                    RecipePrinter.PrintNewValues(CliDisplay.Console, $"Recipe '{name.Trim()}'", usedCartridge.Value.Name, null,
                                                 values.Value, velocity.Value);
                    IReadOnlyList<LoadDataDifference> differences =
                        match.FindDifferences(usedCartridge.Value.Id, usedCartridge.Value.Name, values.Value);
                    WarnAboutDifferences(differences, "Recipe", "The recipe won't have the same values as the file.",
                                         predictedVelocity is null && velocity.Value is not null);
                    if (chargeWeight is null && DescribeUnsafeChargeWeight(differences, match.File) is { } unsafeCharge)
                    {
                        CliDisplay.PrintWarning(unsafeCharge);
                    }

                    WarnAboutMissingVelocity(velocity.Value, noVelocity);
                    Result rules = Result.Merge(
                        RecipeValidator.ValidateNew(name, usedCartridge.Value.Id, values.Value.Normalize()),
                        RecipeValidator.ValidateCartridge(usedCartridge.Value));
                    if (rules.IsFailed)
                    {
                        return rules;
                    }

                    if (!yes)
                    {
                        CliDisplay.PrintInfo(NotSavedMessage("recipe"));
                        return Result.Ok();
                    }
                }

                Result<MlrbId> created = await _writer.CreateAsync(name, usedCartridge.Value.Id, values.Value, note,
                                                                   velocity.Value, attachment, cancellationToken)
                                                      .ConfigureAwait(false);
                if (created.IsSuccess)
                {
                    CliDisplay.PrintSuccess(
                        $"Recipe '{name.Trim()}' for {usedCartridge.Value.Name} added with ID {created.Value}." +
                        (attachment is null ? string.Empty : $" {attachment.FileName} is attached to it."));
                }

                return created.ToResult();
            });
        }

        /// <summary>
        ///     Create a variant: a new recipe with a different projectile, powder, or primer. Values left out are copied from the parent.
        /// </summary>
        /// <param name="recipe">The ID of the parent recipe, or its name if you also give the cartridge.</param>
        /// <param name="name">The name of the variant, which must be unique for its cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the parent's cartridge.</param>
        /// <param name="revision">The revision of the parent to copy. The default is the current one.</param>
        /// <param name="note">A note about the variant.</param>
        /// <param name="projectileMake">The maker of the projectile.</param>
        /// <param name="projectileModel">The model of the projectile.</param>
        /// <param name="projectileWeight">The weight of the projectile.</param>
        /// <param name="powderMake">The maker of the powder.</param>
        /// <param name="powderType">The type of the powder.</param>
        /// <param name="chargeWeight">The weight of powder in one round.</param>
        /// <param name="primerMake">The maker of the primer.</param>
        /// <param name="primerType">The type of the primer.</param>
        /// <param name="projectileWeightUnit">gr or g.</param>
        /// <param name="chargeWeightUnit">gr or g.</param>
        /// <param name="uniquetek">The setting of the UniqueTek powder bar.</param>
        /// <param name="coal">The cartridge overall length.</param>
        /// <param name="coalUnit">in or mm.</param>
        /// <param name="cbto">The length from the cartridge base to the ogive.</param>
        /// <param name="cbtoUnit">in or mm.</param>
        /// <param name="projectileLength">The length of the projectile.</param>
        /// <param name="projectileLengthUnit">in or mm.</param>
        /// <param name="caseMake">The maker of the case.</param>
        /// <param name="headstamp">The headstamp of the case.</param>
        /// <param name="caseCapacity">The internal volume of the case.</param>
        /// <param name="caseCapacityUnit">grH2O (grains of water) or cm3.</param>
        /// <param name="caseLength">The length of the case.</param>
        /// <param name="caseLengthUnit">in or mm.</param>
        /// <param name="clear">Optional values to remove, separated by commas, such as coal,headstamp.</param>
        [Command("variant-add")]
        [UsedImplicitly]
        public Task<int> AddVariant(
            string recipe,
            string name,
            string? cartridge = null,
            int? revision = null,
            string? note = null,
            string? projectileMake = null,
            string? projectileModel = null,
            decimal? projectileWeight = null,
            string? powderMake = null,
            string? powderType = null,
            decimal? chargeWeight = null,
            string? primerMake = null,
            string? primerType = null,
            string? projectileWeightUnit = null,
            string? chargeWeightUnit = null,
            int? uniquetek = null,
            decimal? coal = null,
            string? coalUnit = null,
            decimal? cbto = null,
            string? cbtoUnit = null,
            decimal? projectileLength = null,
            string? projectileLengthUnit = null,
            string? caseMake = null,
            string? headstamp = null,
            decimal? caseCapacity = null,
            string? caseCapacityUnit = null,
            decimal? caseLength = null,
            string? caseLengthUnit = null,
            string[]? clear = null,
            CancellationToken cancellationToken = default)
        {
            RecipeOptions options =
                new RecipeOptions
                {
                    ProjectileMake = projectileMake,
                    ProjectileModel = projectileModel,
                    ProjectileWeight = projectileWeight,
                    PowderMake = powderMake,
                    PowderType = powderType,
                    ChargeWeight = chargeWeight,
                    PrimerMake = primerMake,
                    PrimerType = primerType,
                    ProjectileWeightUnit = projectileWeightUnit,
                    ChargeWeightUnit = chargeWeightUnit,
                    UniqueTek = uniquetek,
                    Coal = coal,
                    CoalUnit = coalUnit,
                    Cbto = cbto,
                    CbtoUnit = cbtoUnit,
                    ProjectileLength = projectileLength,
                    ProjectileLengthUnit = projectileLengthUnit,
                    CaseMake = caseMake,
                    Headstamp = headstamp,
                    CaseCapacity = caseCapacity,
                    CaseCapacityUnit = caseCapacityUnit,
                    CaseLength = caseLength,
                    CaseLengthUnit = caseLengthUnit,
                    Clear = clear ?? []
                };
            return RunAsync("variant-add", async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                Recipe parent = found.Value.Recipe;
                Result<RecipeRevision> parentRevision = parent.FindRevision(revision);
                if (parentRevision.IsFailed)
                {
                    return parentRevision.ToResult();
                }

                Result<RecipeValues> values = options.ApplyTo(parentRevision.Value.Values);
                if (values.IsFailed)
                {
                    return values.ToResult();
                }

                Result<MlrbId> created = await _writer.CreateVariantAsync(
                    parent.Id, parent.Version, parentRevision.Value.Number, name, values.Value, note,
                    cancellationToken).ConfigureAwait(false);
                if (created.IsFailed)
                {
                    return created.ToResult();
                }

                CliDisplay.PrintSuccess($"Recipe '{name.Trim()}' added with ID {created.Value}, as a variant of " +
                                        $"'{parent.Name}' revision {parentRevision.Value.Number}.");
                IReadOnlyList<string> copied = options.CopiedLoadValues(values.Value.Details);
                if (copied.Count > 0)
                {
                    CliDisplay.PrintWarning($"Recheck the values copied from the parent: {string.Join(", ", copied)}. " +
                                            "They may be unsafe with a different component.");
                }

                return Result.Ok();
            });
        }

        /// <summary>
        ///     List recipes.
        /// </summary>
        /// <param name="includeArchived">Also list archived recipes.</param>
        [Command("list")]
        [UsedImplicitly]
        public Task<int> List(bool includeArchived = false, CancellationToken cancellationToken = default) =>
            RunAsync("list", async () =>
            {
                Result<IReadOnlyList<RecipeWithCartridge>> recipes =
                    await _reader.ListAsync(includeArchived, cancellationToken).ConfigureAwait(false);
                if (recipes.IsFailed)
                {
                    return recipes.ToResult();
                }

                if (recipes.Value.Count == 0)
                {
                    CliDisplay.PrintInfo("There are no recipes to list.");
                }
                else
                {
                    RecipePrinter.PrintList(CliDisplay.Console, recipes.Value);
                }

                return Result.Ok();
            });

        /// <summary>
        ///     Show the current revision of a recipe, with its velocities, attachments, notes, parent, variants, and linked firearms.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("show")]
        [UsedImplicitly]
        public Task<int> Show(string recipe, string? cartridge = null, CancellationToken cancellationToken = default) =>
            RunAsync("show", async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                Result<RelatedRecipes> related =
                    await _reader.FindRelatedAsync(found.Value.Recipe, cancellationToken).ConfigureAwait(false);
                Result<IReadOnlyList<FirearmLink>> firearmLinks =
                    await _reader.FindFirearmLinksAsync(found.Value.Recipe, cancellationToken).ConfigureAwait(false);
                Result<IReadOnlyList<VelocityDetails>> velocities =
                    await _reader.FindVelocitiesAsync(found.Value.Recipe, found.Value.Recipe.CurrentRevision.Number,
                                                      cancellationToken).ConfigureAwait(false);
                Result details = Result.Merge(related.ToResult(), firearmLinks.ToResult(), velocities.ToResult());
                if (details.IsSuccess)
                {
                    RecipePrinter.PrintDetails(CliDisplay.Console, found.Value, related.Value, firearmLinks.Value,
                                               velocities.Value);
                }

                return details;
            });

        /// <summary>
        ///     Show every revision of a recipe, and what changed in each one.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("history")]
        [UsedImplicitly]
        public Task<int> History(string recipe, string? cartridge = null,
                                 CancellationToken cancellationToken = default) =>
            RunAsync("history", async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsSuccess)
                {
                    RecipePrinter.PrintHistory(CliDisplay.Console, found.Value.Recipe);
                }

                return found.ToResult();
            });

        /// <summary>
        ///     Record a change to the load as a new revision. A value given without a unit keeps the unit that is already recorded.
        ///     The values can be read from an attached QuickLOAD or Gordon's Reloading Tool file, and options that you give
        ///     replace what is in the file. The cartridge, projectile, powder, and primer stay the same.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="reason">Why the load was changed.</param>
        /// <param name="projectileMake">The maker of the projectile.</param>
        /// <param name="projectileModel">The model of the projectile.</param>
        /// <param name="projectileWeight">The weight of the projectile.</param>
        /// <param name="powderMake">The maker of the powder.</param>
        /// <param name="powderType">The type of the powder.</param>
        /// <param name="chargeWeight">The weight of powder in one round.</param>
        /// <param name="primerMake">The maker of the primer.</param>
        /// <param name="primerType">The type of the primer.</param>
        /// <param name="projectileWeightUnit">gr or g.</param>
        /// <param name="chargeWeightUnit">gr or g.</param>
        /// <param name="uniquetek">The setting of the UniqueTek powder bar.</param>
        /// <param name="coal">The cartridge overall length.</param>
        /// <param name="coalUnit">in or mm.</param>
        /// <param name="cbto">The length from the cartridge base to the ogive.</param>
        /// <param name="cbtoUnit">in or mm.</param>
        /// <param name="projectileLength">The length of the projectile.</param>
        /// <param name="projectileLengthUnit">in or mm.</param>
        /// <param name="caseMake">The maker of the case.</param>
        /// <param name="headstamp">The headstamp of the case.</param>
        /// <param name="caseCapacity">The internal volume of the case.</param>
        /// <param name="caseCapacityUnit">grH2O (grains of water) or cm3.</param>
        /// <param name="caseLength">The length of the case.</param>
        /// <param name="caseLengthUnit">in or mm.</param>
        /// <param name="clear">Optional values to remove, separated by commas, such as coal,headstamp.</param>
        /// <param name="predictedVelocity">The muzzle velocity that reloading software calculated for this load.</param>
        /// <param name="predictedVelocityUnit">ft/s or m/s.</param>
        /// <param name="velocitySource">What calculated the velocity, such as QuickLOAD.</param>
        /// <param name="barrelLength">The barrel length that the velocity was calculated for.</param>
        /// <param name="barrelLengthUnit">in or mm.</param>
        /// <param name="noVelocity">Leave out the predicted velocity of the file.</param>
        /// <param name="attachment">The number of the attachment to read, as shown by attachment-list.</param>
        /// <param name="yes">Save what was read from the attachment. Without this, it is only shown.</param>
        [Command("revise")]
        [UsedImplicitly]
        public Task<int> Revise(
            string recipe,
            string? cartridge = null,
            string? reason = null,
            string? projectileMake = null,
            string? projectileModel = null,
            decimal? projectileWeight = null,
            string? powderMake = null,
            string? powderType = null,
            decimal? chargeWeight = null,
            string? primerMake = null,
            string? primerType = null,
            string? projectileWeightUnit = null,
            string? chargeWeightUnit = null,
            int? uniquetek = null,
            decimal? coal = null,
            string? coalUnit = null,
            decimal? cbto = null,
            string? cbtoUnit = null,
            decimal? projectileLength = null,
            string? projectileLengthUnit = null,
            string? caseMake = null,
            string? headstamp = null,
            decimal? caseCapacity = null,
            string? caseCapacityUnit = null,
            decimal? caseLength = null,
            string? caseLengthUnit = null,
            string[]? clear = null,
            decimal? predictedVelocity = null,
            string? predictedVelocityUnit = null,
            string? velocitySource = null,
            decimal? barrelLength = null,
            string? barrelLengthUnit = null,
            bool noVelocity = false,
            int? attachment = null,
            bool yes = false,
            CancellationToken cancellationToken = default)
        {
            RecipeOptions options =
                new RecipeOptions
                {
                    ProjectileMake = projectileMake,
                    ProjectileModel = projectileModel,
                    ProjectileWeight = projectileWeight,
                    PowderMake = powderMake,
                    PowderType = powderType,
                    ChargeWeight = chargeWeight,
                    PrimerMake = primerMake,
                    PrimerType = primerType,
                    ProjectileWeightUnit = projectileWeightUnit,
                    ChargeWeightUnit = chargeWeightUnit,
                    UniqueTek = uniquetek,
                    Coal = coal,
                    CoalUnit = coalUnit,
                    Cbto = cbto,
                    CbtoUnit = cbtoUnit,
                    ProjectileLength = projectileLength,
                    ProjectileLengthUnit = projectileLengthUnit,
                    CaseMake = caseMake,
                    Headstamp = headstamp,
                    CaseCapacity = caseCapacity,
                    CaseCapacityUnit = caseCapacityUnit,
                    CaseLength = caseLength,
                    CaseLengthUnit = caseLengthUnit,
                    Clear = clear ?? []
                };
            PredictedVelocityOptions velocityOptions = new()
            {
                Velocity = predictedVelocity,
                VelocityUnit = predictedVelocityUnit,
                Source = velocitySource,
                BarrelLength = barrelLength,
                BarrelLengthUnit = barrelLengthUnit,
                NoVelocity = noVelocity
            };
            bool isUnchanged = false;
            return ChangeAsync("revise", recipe, cartridge,
                               async found =>
                               {
                                   Result<AttachedLoadData?> read =
                                       await ReadLoadDataAsync(found, attachment, cancellationToken).ConfigureAwait(false);
                                   Result hasLoad = read is { IsSuccess: true, Value: { } data }
                                       ? RequireLoad(data.Attachment.FileName, data.Match)
                                       : read.ToResult();
                                   if (hasLoad.IsFailed)
                                   {
                                       return hasLoad;
                                   }

                                   RecipeRevision revision = found.CurrentRevision;
                                   LoadDataFile?  file     = read.Value?.Match.File;
                                   Result<RecipeValues> values = options.ApplyTo(
                                       file is null
                                           ? revision.Values
                                           : revision.Values with { Details = file.UpdateDetails(revision.Values.Details) },
                                       revision.Values);
                                   Result<PredictedVelocity?> velocity = velocityOptions.ApplyTo(file, attachment);
                                   if (read.Value is not null)
                                   {
                                       PrintFile(read.Value.Attachment.FileName, read.Value.Match);
                                   }

                                   Result given = Result.Merge(values.ToResult(), velocity.ToResult());
                                   if (given.IsFailed)
                                   {
                                       return given;
                                   }

                                   if (read.Value is not null)
                                   {
                                       RecipeValues normalized = values.Value.Normalize();
                                       isUnchanged = normalized == revision.Values;
                                       if (!isUnchanged)
                                       {
                                           RecipePrinter.PrintNewValues(CliDisplay.Console, $"Revision {revision.Number + 1}",
                                                                        null, revision.Values, normalized, velocity.Value);
                                       }

                                       IReadOnlyList<LoadDataDifference> differences = read.Value.Match.FindDifferences(
                                           found.CartridgeId, read.Value.CartridgeName, normalized);
                                       WarnAboutDifferences(
                                           differences, "Recipe",
                                           "The revision won't have the same values as the file. If the load uses another " +
                                           "projectile, powder, or primer, create a variant instead.",
                                           predictedVelocity is null && velocity.Value is not null);
                                       WarnAboutMissingVelocity(velocity.Value, noVelocity);

                                       // --yes can be given before the warnings were ever seen, so this has to be typed.
                                       string? unsafeCharge =
                                           chargeWeight is null &&
                                           normalized.Details.ChargeWeight != revision.Values.Details.ChargeWeight
                                               ? DescribeUnsafeChargeWeight(differences, read.Value.Match.File)
                                               : null;
                                       Result rules = Result.Merge(
                                           Result.FailIf(unsafeCharge is not null,
                                                         $"{unsafeCharge} Give the --charge-weight yourself."),
                                           RecipeValidator.ValidateRevision(revision.Values, normalized),
                                           RecipeValidator.ValidateRevisionVelocity(revision, normalized, velocity.Value));
                                       if (rules.IsFailed)
                                       {
                                           return rules;
                                       }

                                       if (!yes)
                                       {
                                           return NotSaved(found);
                                       }
                                   }

                                   return await _writer.ReviseAsync(found.Id, found.Version, values.Value, reason,
                                                                    velocity.Value, cancellationToken).ConfigureAwait(false);
                               },
                               DescribeSavedRevision, cancellationToken,
                               unchanged: () => attachment is null || yes || isUnchanged
                                   ? null
                                   : NotSavedMessage("revision"));
        }

        /// <summary>
        ///     Fix values that were recorded wrongly, without a new revision. A value given without a unit keeps the unit that is already recorded.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="projectileMake">The maker of the projectile.</param>
        /// <param name="projectileModel">The model of the projectile.</param>
        /// <param name="projectileWeight">The weight of the projectile.</param>
        /// <param name="powderMake">The maker of the powder.</param>
        /// <param name="powderType">The type of the powder.</param>
        /// <param name="chargeWeight">The weight of powder in one round.</param>
        /// <param name="primerMake">The maker of the primer.</param>
        /// <param name="primerType">The type of the primer.</param>
        /// <param name="projectileWeightUnit">gr or g.</param>
        /// <param name="chargeWeightUnit">gr or g.</param>
        /// <param name="uniquetek">The setting of the UniqueTek powder bar.</param>
        /// <param name="coal">The cartridge overall length.</param>
        /// <param name="coalUnit">in or mm.</param>
        /// <param name="cbto">The length from the cartridge base to the ogive.</param>
        /// <param name="cbtoUnit">in or mm.</param>
        /// <param name="projectileLength">The length of the projectile.</param>
        /// <param name="projectileLengthUnit">in or mm.</param>
        /// <param name="caseMake">The maker of the case.</param>
        /// <param name="headstamp">The headstamp of the case.</param>
        /// <param name="caseCapacity">The internal volume of the case.</param>
        /// <param name="caseCapacityUnit">grH2O (grains of water) or cm3.</param>
        /// <param name="caseLength">The length of the case.</param>
        /// <param name="caseLengthUnit">in or mm.</param>
        /// <param name="clear">Optional values to remove, separated by commas, such as coal,headstamp.</param>
        [Command("correct")]
        [UsedImplicitly]
        public Task<int> Correct(
            string recipe,
            string? cartridge = null,
            string? projectileMake = null,
            string? projectileModel = null,
            decimal? projectileWeight = null,
            string? powderMake = null,
            string? powderType = null,
            decimal? chargeWeight = null,
            string? primerMake = null,
            string? primerType = null,
            string? projectileWeightUnit = null,
            string? chargeWeightUnit = null,
            int? uniquetek = null,
            decimal? coal = null,
            string? coalUnit = null,
            decimal? cbto = null,
            string? cbtoUnit = null,
            decimal? projectileLength = null,
            string? projectileLengthUnit = null,
            string? caseMake = null,
            string? headstamp = null,
            decimal? caseCapacity = null,
            string? caseCapacityUnit = null,
            decimal? caseLength = null,
            string? caseLengthUnit = null,
            string[]? clear = null,
            CancellationToken cancellationToken = default)
        {
            RecipeOptions options =
                new RecipeOptions
                {
                    ProjectileMake = projectileMake,
                    ProjectileModel = projectileModel,
                    ProjectileWeight = projectileWeight,
                    PowderMake = powderMake,
                    PowderType = powderType,
                    ChargeWeight = chargeWeight,
                    PrimerMake = primerMake,
                    PrimerType = primerType,
                    ProjectileWeightUnit = projectileWeightUnit,
                    ChargeWeightUnit = chargeWeightUnit,
                    UniqueTek = uniquetek,
                    Coal = coal,
                    CoalUnit = coalUnit,
                    Cbto = cbto,
                    CbtoUnit = cbtoUnit,
                    ProjectileLength = projectileLength,
                    ProjectileLengthUnit = projectileLengthUnit,
                    CaseMake = caseMake,
                    Headstamp = headstamp,
                    CaseCapacity = caseCapacity,
                    CaseCapacityUnit = caseCapacityUnit,
                    CaseLength = caseLength,
                    CaseLengthUnit = caseLengthUnit,
                    Clear = clear ?? []
                };
            return ChangeAsync("correct", recipe, cartridge,
                               async found =>
                               {
                                   Result<RecipeValues> values = options.ApplyTo(found.CurrentRevision.Values);
                                   return values.IsFailed
                                       ? values.ToResult()
                                       : await _writer.CorrectAsync(found.Id, found.Version, values.Value, cancellationToken)
                                                      .ConfigureAwait(false);
                               },
                               DescribeSavedRevision, cancellationToken, WarnAboutPredictedVelocities);
        }

        /// <summary>
        ///     Rename a recipe.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="name">The new name.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("rename")]
        [UsedImplicitly]
        public Task<int> Rename(string recipe, string name, string? cartridge = null,
                              CancellationToken cancellationToken = default) =>
            ChangeAsync("rename", recipe, cartridge,
                        found => _writer.RenameAsync(found.Id, found.Version, name, cancellationToken),
                        (found, _) => $"Recipe '{found.Name}' is now named '{name.Trim()}'.",
                        cancellationToken);

        /// <summary>
        ///     Add a note to a recipe.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="text">The text of the note.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("note-add")]
        [UsedImplicitly]
        public Task<int> AddNote(string recipe, string text, string? cartridge = null,
                              CancellationToken cancellationToken = default) =>
            ChangeAsync("note-add", recipe, cartridge,
                        found => _writer.AddNoteAsync(found.Id, found.Version, text, cancellationToken),
                        (found, _) => $"Note added to recipe '{found.Name}'.",
                        cancellationToken);

        /// <summary>
        ///     Record that a recipe is used in a firearm, which must be chambered in the same cartridge.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="firearm">The name or ID of the firearm.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("link-firearm")]
        [UsedImplicitly]
        public Task<int> LinkFirearm(string recipe, string firearm, string? cartridge = null,
                                     CancellationToken cancellationToken = default) =>
            ChangeFirearmLinkAsync("link-firearm", "is linked to", recipe, firearm, cartridge, _writer.LinkFirearmAsync,
                                   cancellationToken);

        /// <summary>
        ///     Remove the link between a recipe and a firearm.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="firearm">The name or ID of the firearm.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("unlink-firearm")]
        [UsedImplicitly]
        public Task<int> UnlinkFirearm(string recipe, string firearm, string? cartridge = null,
                                       CancellationToken cancellationToken = default) =>
            ChangeFirearmLinkAsync("unlink-firearm", "is no longer linked to", recipe, firearm, cartridge,
                                   _writer.UnlinkFirearmAsync, cancellationToken);

        /// <summary>
        ///     Record a velocity that reloading software calculated. It can be read from an attached QuickLOAD or Gordon's
        ///     Reloading Tool file, and options that you give replace what is in the file.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="velocity">The muzzle velocity. Required unless the attachment has it.</param>
        /// <param name="source">What calculated it, such as QuickLOAD. Required without an attachment.</param>
        /// <param name="barrelLength">The barrel length it was calculated for. Required unless the attachment has it.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="revision">The revision it belongs to. Leave it out to use the one of the attachment, or the current one.</param>
        /// <param name="velocityUnit">ft/s or m/s.</param>
        /// <param name="barrelLengthUnit">in or mm.</param>
        /// <param name="note">A note about the velocity.</param>
        /// <param name="attachment">The number of the attachment to read, as shown by attachment-list.</param>
        /// <param name="yes">Save what was read from the attachment. Without this, it is only shown.</param>
        [Command("velocity-add-predicted")]
        [UsedImplicitly]
        public Task<int> AddPredictedVelocity(
            string recipe,
            decimal? velocity = null,
            string? source = null,
            decimal? barrelLength = null,
            string? cartridge = null,
            int? revision = null,
            string? velocityUnit = null,
            string? barrelLengthUnit = null,
            string? note = null,
            int? attachment = null,
            bool yes = false,
            CancellationToken cancellationToken = default)
        {
            int revisionNumber = 0;
            return ChangeAsync("velocity-add-predicted", recipe, cartridge,
                               async found =>
                               {
                                   Result<AttachedLoadData?> read =
                                       await ReadLoadDataAsync(found, attachment, cancellationToken).ConfigureAwait(false);
                                   if (read.IsFailed)
                                   {
                                       return read.ToResult();
                                   }

                                   LoadDataFile? file = read.Value?.Match.File;
                                   if (file?.Measured is not null)
                                   {
                                       return Result.Fail($"Attachment {attachment} has measured velocities. Use " +
                                                          "velocity-add-actual.");
                                   }

                                   List<string> errors = [];
                                   Measurement<VelocityUnit>? predicted = RecipeOptions.Measure(
                                       "velocity", velocity, velocityUnit, file?.PredictedVelocity, errors);
                                   Measurement<LengthUnit>? barrel = RecipeOptions.Measure(
                                       "barrel-length", barrelLength, barrelLengthUnit, file?.BarrelLength, errors);
                                   string? usedSource = source ?? file?.Source;
                                   RequireOption("velocity", velocity ?? predicted?.Value, file, errors);
                                   RequireOption("source", usedSource, file, errors);
                                   RequireOption("barrel-length", barrelLength ?? barrel?.Value, file, errors);
                                   revisionNumber = revision ?? read.Value?.Attachment.RevisionNumber ??
                                                    found.CurrentRevision.Number;
                                   PredictedVelocity? added = predicted is null || usedSource is null || barrel is null
                                       ? null
                                       : new PredictedVelocity(predicted, usedSource, barrel)
                                       {
                                           Note = note, AttachmentNumber = attachment
                                       };
                                   Result review = Review(found, read.Value, revisionNumber,
                                                          errors.Count > 0
                                                              ? Result.Fail(errors)
                                                              : RecipeValidator.Validate(added!));
                                   return review.IsFailed          ? review
                                       : attachment is null || yes ? await _writer.AddPredictedVelocityAsync(
                                                                         found.Id, found.Version, added!, revisionNumber,
                                                                         cancellationToken).ConfigureAwait(false)
                                                                     : NotSaved(found);
                               },
                               (found, _) => $"Predicted velocity {found.NextVelocityNumber} added to revision " +
                                             $"{revisionNumber} of recipe '{found.Name}'.",
                               cancellationToken, unchanged: () => NotSavedMessage("velocity"));
        }

        /// <summary>
        ///     Record a velocity that was measured at the range. This links the firearm to the recipe if it isn't linked yet.
        ///     The velocity can be read from an attached ShotView file, and options that you give replace what is in the file.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="firearm">The name or ID of the firearm.</param>
        /// <param name="velocity">The average muzzle velocity. Required unless the attachment has it.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="revision">The revision it belongs to. Leave it out to use the one of the attachment, or the current one.</param>
        /// <param name="date">When the shots were fired. Leave it out to use the date of the attachment or range session, or today.</param>
        /// <param name="rangeSession">The ID of the range session, which must be for the same firearm.</param>
        /// <param name="velocityUnit">ft/s or m/s, which also applies to the standard deviation and extreme spread.</param>
        /// <param name="shots">The number of shots.</param>
        /// <param name="standardDeviation">The standard deviation.</param>
        /// <param name="extremeSpread">The difference between the fastest and slowest shots.</param>
        /// <param name="barrelLength">The length of the barrel.</param>
        /// <param name="barrelLengthUnit">in or mm.</param>
        /// <param name="altitude">The height above sea level.</param>
        /// <param name="altitudeUnit">ft or m.</param>
        /// <param name="temperature">The air temperature.</param>
        /// <param name="temperatureUnit">F or C.</param>
        /// <param name="humidity">The relative humidity, as a percentage.</param>
        /// <param name="note">A note about the velocity. This replaces the title and note of the attachment.</param>
        /// <param name="attachment">The number of the attachment to read, as shown by attachment-list.</param>
        /// <param name="yes">Save what was read from the attachment. Without this, it is only shown.</param>
        [Command("velocity-add-actual")]
        [UsedImplicitly]
        public Task<int> AddActualVelocity(
            string recipe,
            string firearm,
            decimal? velocity = null,
            string? cartridge = null,
            int? revision = null,
            DateOnly? date = null,
            Guid? rangeSession = null,
            string? velocityUnit = null,
            int? shots = null,
            decimal? standardDeviation = null,
            decimal? extremeSpread = null,
            decimal? barrelLength = null,
            string? barrelLengthUnit = null,
            decimal? altitude = null,
            string? altitudeUnit = null,
            decimal? temperature = null,
            string? temperatureUnit = null,
            decimal? humidity = null,
            string? note = null,
            int? attachment = null,
            bool yes = false,
            CancellationToken cancellationToken = default)
        {
            Firearm? usedFirearm    = null;
            int      revisionNumber = 0;
            return ChangeAsync("velocity-add-actual", recipe, cartridge,
                               async found =>
                               {
                                   Result<Firearm> foundFirearm =
                                       await _reader.FindFirearmAsync(firearm, cancellationToken).ConfigureAwait(false);
                                   Result<AttachedLoadData?> read =
                                       await ReadLoadDataAsync(found, attachment, cancellationToken).ConfigureAwait(false);
                                   Result sources = Result.Merge(foundFirearm.ToResult(), read.ToResult());
                                   if (sources.IsFailed)
                                   {
                                       return sources;
                                   }

                                   usedFirearm = foundFirearm.Value;
                                   LoadDataFile?  file     = read.Value?.Match.File;
                                   MeasuredShots? measured = file?.Measured;
                                   if (file is not null && measured is null)
                                   {
                                       return Result.Fail($"Attachment {attachment} has no measured velocities. Use " +
                                                          "velocity-add-predicted.");
                                   }

                                   List<string> errors = [];
                                   Measurement<VelocityUnit>? average = RecipeOptions.Measure(
                                       "velocity", velocity, velocityUnit, measured?.Average, errors);
                                   RequireOption("velocity", velocity ?? average?.Value, file, errors);

                                   // The unit of the file also applies to its other statistics.
                                   if (measured?.Average is { } inFile && average is not null && average.Unit != inFile.Unit &&
                                       ((standardDeviation is null && measured.StandardDeviation is not null) ||
                                        (extremeSpread is null && measured.ExtremeSpread is not null)))
                                   {
                                       errors.Add("The file uses another --velocity-unit. Also give --standard-deviation " +
                                                  "and --extreme-spread in the new unit.");
                                   }

                                   ActualVelocity added = new(average ?? new Measurement<VelocityUnit>(0, default),
                                                              usedFirearm.Id)
                                   {
                                       ShotDate          = date ?? measured?.Date,
                                       ShotCount         = shots ?? measured?.ShotCount,
                                       StandardDeviation = standardDeviation ?? measured?.StandardDeviation,
                                       ExtremeSpread     = extremeSpread ?? measured?.ExtremeSpread,
                                       BarrelLength = RecipeOptions.Measure<LengthUnit>(
                                           "barrel-length", barrelLength, barrelLengthUnit, null, errors),
                                       Altitude = RecipeOptions.Measure<AltitudeUnit>(
                                           "altitude", altitude, altitudeUnit, null, errors),
                                       Temperature = RecipeOptions.Measure<TemperatureUnit>(
                                           "temperature", temperature, temperatureUnit, null, errors),
                                       Humidity         = humidity,
                                       RangeSessionId   = rangeSession,
                                       Note             = note ?? measured?.Note,
                                       AttachmentNumber = attachment
                                   };
                                   Result rules = errors.Count > 0
                                       ? Result.Fail(errors)
                                       : Result.Merge(RecipeValidator.Validate(added, DateOnly.FromDateTime(DateTime.Now)),
                                                      found.FirearmIds.Contains(usedFirearm.Id)
                                                          ? Result.Ok()
                                                          : RecipeValidator.ValidateFirearm(usedFirearm, found.CartridgeId));
                                   revisionNumber = revision ?? read.Value?.Attachment.RevisionNumber ??
                                                    found.CurrentRevision.Number;
                                   Result review = Review(found, read.Value, revisionNumber, rules);
                                   return review.IsFailed          ? review
                                       : attachment is null || yes ? await _writer.AddActualVelocityAsync(
                                                                         found.Id, found.Version, added, revisionNumber,
                                                                         cancellationToken).ConfigureAwait(false)
                                                                     : NotSaved(found);
                               },
                               (found, _) => $"Actual velocity {found.NextVelocityNumber} added to revision " +
                                             $"{revisionNumber} of recipe '{found.Name}'." +
                                             (found.FirearmIds.Contains(usedFirearm!.Id)
                                                 ? string.Empty
                                                 : $" Firearm '{usedFirearm.Name}' is now linked to the recipe."),
                               cancellationToken, unchanged: () => NotSavedMessage("velocity"));
        }

        /// <summary>
        ///     Remove a predicted or actual velocity from a recipe. To fix a mistake, remove the velocity and add it again.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="number">The number of the velocity, as shown by velocity-list.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("velocity-remove")]
        [UsedImplicitly]
        public Task<int> RemoveVelocity(string recipe, int number, string? cartridge = null,
                                        CancellationToken cancellationToken = default) =>
            ChangeAsync("velocity-remove", recipe, cartridge,
                        found => _writer.RemoveVelocityAsync(found.Id, found.Version, number, cancellationToken),
                        (found, _) => $"Velocity {number} removed from recipe '{found.Name}'.",
                        cancellationToken);

        /// <summary>
        ///     List the predicted and actual velocities of every revision of a recipe.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("velocity-list")]
        [UsedImplicitly]
        public Task<int> ListVelocities(string recipe, string? cartridge = null,
                                        CancellationToken cancellationToken = default) =>
            RunAsync("velocity-list", async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                Result<IReadOnlyList<VelocityDetails>> velocities =
                    await _reader.FindVelocitiesAsync(found.Value.Recipe, cancellationToken: cancellationToken)
                                 .ConfigureAwait(false);
                if (velocities.IsFailed)
                {
                    return velocities.ToResult();
                }

                if (velocities.Value.Count == 0)
                {
                    CliDisplay.PrintInfo($"Recipe '{found.Value.Recipe.Name}' has no velocities to list.");
                }
                else
                {
                    RecipePrinter.PrintVelocities(CliDisplay.Console, velocities.Value);
                }

                return Result.Ok();
            });

        /// <summary>
        ///     Attach a copy of a file to a recipe, such as a picture of a group or a QuickLOAD file.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="file">The path of the file, which can be up to 25 MB.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        /// <param name="kind">group-image, quickload, grt, shotview, or other. Leave it out to use the file extension.</param>
        /// <param name="revision">The revision it belongs to. Leave it out to use the current one.</param>
        /// <param name="wholeRecipe">Attach it to the whole recipe instead of one revision.</param>
        /// <param name="note">A note about the file.</param>
        [Command("attachment-add")]
        [UsedImplicitly]
        public Task<int> AddAttachment(string recipe, string file, string? cartridge = null, string? kind = null,
                                       int? revision = null, bool wholeRecipe = false, string? note = null,
                                       CancellationToken cancellationToken = default) =>
            ChangeAsync("attachment-add", recipe, cartridge,
                        async found =>
                        {
                            Result<NewRecipeAttachment> attachment =
                                await ReadAttachmentAsync(file, kind, cancellationToken).ConfigureAwait(false);
                            Result target = Result.FailIf(wholeRecipe && revision is not null,
                                                          "Give either --revision or --whole-recipe, not both.");
                            Result options = Result.Merge(attachment.ToResult(), target);
                            return options.IsFailed
                                ? options
                                : await _writer.AddAttachmentsAsync(
                                    found.Id, found.Version, [attachment.Value with { Note = note }],
                                    wholeRecipe ? null : revision ?? found.CurrentRevision.Number,
                                    cancellationToken).ConfigureAwait(false);
                        },
                        (found, _) => $"Attachment {found.NextAttachmentNumber} ({Path.GetFileName(file)}) added to " +
                                      (wholeRecipe
                                          ? string.Empty
                                          : $"revision {revision ?? found.CurrentRevision.Number} of ") +
                                      $"recipe '{found.Name}'.",
                        cancellationToken);

        /// <summary>
        ///     List the attachments of a recipe and of every revision.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("attachment-list")]
        [UsedImplicitly]
        public Task<int> ListAttachments(string recipe, string? cartridge = null,
                                         CancellationToken cancellationToken = default) =>
            RunAsync("attachment-list", async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                if (found.Value.Recipe.Attachments.Count == 0)
                {
                    CliDisplay.PrintInfo($"Recipe '{found.Value.Recipe.Name}' has no attachments to list.");
                }
                else
                {
                    RecipePrinter.PrintAttachments(CliDisplay.Console, found.Value.Recipe.FindAttachments());
                }

                return Result.Ok();
            });

        /// <summary>
        ///     Save a copy of an attachment to disk. An existing file is never overwritten.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="number">The number of the attachment, as shown by attachment-list.</param>
        /// <param name="output">The file or existing folder to save to. Leave it out to use the original name in the current folder.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("attachment-save")]
        [UsedImplicitly]
        public Task<int> SaveAttachment(string recipe, int number, string? output = null, string? cartridge = null,
                                        CancellationToken cancellationToken = default) =>
            RunAsync("attachment-save", async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                Result<RecipeAttachmentFile> attachment =
                    await _reader.FindAttachmentFileAsync(found.Value.Recipe, number, cancellationToken)
                                 .ConfigureAwait(false);
                if (attachment.IsFailed)
                {
                    return attachment.ToResult();
                }

                string fileName = attachment.Value.Attachment.FileName;
                string path = Path.GetFullPath(output is null      ? fileName
                                               : Directory.Exists(output) ? Path.Combine(output, fileName)
                                               : output);
                if (File.Exists(path))
                {
                    return Result.Fail($"{path} already exists. Choose another --output.");
                }

                await using (FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write))
                {
                    await stream.WriteAsync(attachment.Value.Bytes, cancellationToken).ConfigureAwait(false);
                }

                CliDisplay.PrintSuccess($"Attachment {number} saved to {path}.");
                return Result.Ok();
            });

        /// <summary>
        ///     Remove an attachment from a recipe.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="number">The number of the attachment, as shown by attachment-list.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("attachment-remove")]
        [UsedImplicitly]
        public Task<int> RemoveAttachment(string recipe, int number, string? cartridge = null,
                                          CancellationToken cancellationToken = default) =>
            ChangeAsync("attachment-remove", recipe, cartridge,
                        found => _writer.RemoveAttachmentAsync(found.Id, found.Version, number, cancellationToken),
                        (found, _) => $"Attachment {number} removed from recipe '{found.Name}'.",
                        cancellationToken);

        /// <summary>
        ///     Take a recipe out of use. It can't be changed until it is restored.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("archive")]
        [UsedImplicitly]
        public Task<int> Archive(string recipe, string? cartridge = null,
                              CancellationToken cancellationToken = default) =>
            ChangeAsync("archive", recipe, cartridge,
                        found => _writer.ArchiveAsync(found.Id, found.Version, cancellationToken),
                        (found, _) => $"Recipe '{found.Name}' is archived.",
                        cancellationToken);

        /// <summary>
        ///     Bring an archived recipe back into use.
        /// </summary>
        /// <param name="recipe">The ID of the recipe, or its name if you also give the cartridge.</param>
        /// <param name="cartridge">The ID, name, or alias of the cartridge.</param>
        [Command("restore")]
        [UsedImplicitly]
        public Task<int> Restore(string recipe, string? cartridge = null,
                              CancellationToken cancellationToken = default) =>
            ChangeAsync("restore", recipe, cartridge,
                        found => _writer.RestoreAsync(found.Id, found.Version, cancellationToken),
                        (found, _) => $"Recipe '{found.Name}' is restored.",
                        cancellationToken);

        /// <summary>
        ///     Reads the values in an attached file, or returns null if no attachment was given.
        /// </summary>
        async Task<Result<AttachedLoadData?>> ReadLoadDataAsync(Recipe            recipe,
                                                                int?              attachmentNumber,
                                                                CancellationToken cancellationToken)
        {
            if (attachmentNumber is not { } number)
            {
                return Result.Ok<AttachedLoadData?>(null);
            }

            Result<RecipeAttachmentFile> attached =
                await _reader.FindAttachmentFileAsync(recipe, number, cancellationToken).ConfigureAwait(false);
            if (attached.IsFailed)
            {
                return attached.ToResult();
            }

            RecipeAttachment attachment = attached.Value.Attachment;
            Result<LoadDataMatch> match =
                await ReadLoadDataAsync(attachment.FileName, attached.Value.Bytes, cancellationToken).ConfigureAwait(false);
            Result<CartridgeCatalogItem> cartridge =
                await _reader.FindCartridgeAsync(recipe.CartridgeId.ToString(), cancellationToken).ConfigureAwait(false);
            Result read = Result.Merge(match.ToResult(), cartridge.ToResult());
            return read.IsFailed ? read : Result.Ok<AttachedLoadData?>(new(attachment, match.Value, cartridge.Value.Name));
        }

        async Task<Result<LoadDataMatch>> ReadLoadDataAsync(string            fileName,
                                                            byte[]            bytes,
                                                            CancellationToken cancellationToken)
        {
            Result<LoadDataFile> file =
                await _loadDataReader.ReadAsync(fileName, bytes, cancellationToken).ConfigureAwait(false);
            return file.IsFailed
                ? file.ToResult()
                : await _reader.MatchAsync(file.Value, cancellationToken).ConfigureAwait(false);
        }

        static Result RequireLoad(string fileName, LoadDataMatch match) =>
            Result.FailIf(match.File.Measured is not null,
                          $"'{fileName}' has measured velocities, not a load. Attach it to a recipe, and then use " +
                          "velocity-add-actual.");

        /// <summary>
        ///     Shows what was read from a file, and what couldn't be.
        /// </summary>
        void PrintFile(string fileName, LoadDataMatch match)
        {
            RecipePrinter.PrintLoadData(CliDisplay.Console, fileName, match.File);
            if (match.File.Unread.Count > 0)
            {
                CliDisplay.PrintWarning($"These values can't be read from the file: {string.Join(", ", match.File.Unread)}.");
            }

            if (match.File.Cartridge is { } cartridge && match.Cartridge is null)
            {
                CliDisplay.PrintWarning($"The file's cartridge, '{cartridge}', doesn't match exactly one cartridge in the " +
                                        "catalog. Check it yourself.");
            }
        }

        /// <param name="usesVelocityOfFile">True if the predicted velocity was read from the file.</param>
        void WarnAboutDifferences(IReadOnlyList<LoadDataDifference> differences,
                                  string                            recipeColumn,
                                  string                            warning,
                                  bool                              usesVelocityOfFile = false)
        {
            if (differences.Count > 0)
            {
                CliDisplay.PrintWarning(warning);
                RecipePrinter.PrintDifferences(CliDisplay.Console, recipeColumn, differences);
                if (usesVelocityOfFile)
                {
                    CliDisplay.PrintWarning("The predicted velocity was calculated for the values in the file. To leave it " +
                                            "out, add --no-velocity.");
                }
            }
        }

        /// <summary>
        ///     Says that the charge weight of a file was worked out for another cartridge or product than the recipe's, or
        ///     returns null if it wasn't.
        /// </summary>
        static string? DescribeUnsafeChargeWeight(IReadOnlyList<LoadDataDifference> differences, LoadDataFile file)
        {
            string[] others = differences.Where(difference => difference.Label is "Cartridge" or "Projectile" or
                                                    "Projectile weight" or "Powder" or "Primer")
                                         .Select(difference => difference.Label.ToLowerInvariant())
                                         .ToArray();
            return file.ChargeWeight is { } chargeWeight && others.Length > 0
                ? $"The charge weight of {chargeWeight} is for a different {string.Join(", ", others)}. It may be unsafe for " +
                  "this recipe."
                : null;
        }

        void WarnAboutMissingVelocity(PredictedVelocity? velocity, bool noVelocity)
        {
            if (velocity is null && !noVelocity)
            {
                CliDisplay.PrintInfo("The file has no predicted velocity. To record one, add --predicted-velocity.");
            }
        }

        /// <summary>
        ///     Shows what was read from an attachment, and what to check before it is saved.
        /// </summary>
        /// <param name="rules">Whether the velocity can be saved.</param>
        /// <returns>The errors that prevent saving.</returns>
        Result Review(Recipe recipe, AttachedLoadData? read, int revisionNumber, Result rules)
        {
            Result<RecipeRevision> revision = recipe.FindRevision(revisionNumber);
            if (read is not null)
            {
                PrintFile(read.Attachment.FileName, read.Match);
                if (revision.IsSuccess)
                {
                    WarnAboutDifferences(
                        read.Match.FindDifferences(recipe.CartridgeId, read.CartridgeName, revision.Value.Values),
                        $"Revision {revisionNumber}",
                        $"The file doesn't match revision {revisionNumber} of the recipe. Check that it is the right file " +
                        "and revision.");
                }

                int[] earlier = recipe.Velocities
                                      .Where(velocity => velocity.AttachmentNumber == read.Attachment.Number)
                                      .Select(velocity => velocity.Number)
                                      .ToArray();
                if (earlier.Length > 0)
                {
                    CliDisplay.PrintWarning("This attachment was already used for these velocities: " +
                                            $"{string.Join(", ", earlier)}.");
                }
            }

            return Result.Merge(rules, revision.ToResult());
        }

        static Result<RecipeChange> NotSaved(Recipe recipe) => new RecipeChange(false, recipe.CurrentRevision.Number);

        static void RequireOption(string option, object? value, LoadDataFile? file, List<string> errors)
        {
            if (value is null)
            {
                errors.Add(file is null
                               ? $"--{option} is required, unless you give an --attachment that has it."
                               : $"The file has no value for --{option}, so give it yourself.");
            }
        }

        static string NotSavedMessage(string what) =>
            $"Nothing was saved. Check the values, and then add --yes to save the {what}.";

        /// <param name="CartridgeName">The cartridge of the recipe.</param>
        sealed record AttachedLoadData(RecipeAttachment Attachment, LoadDataMatch Match, string CartridgeName);

        static async Task<Result<NewRecipeAttachment>> ReadAttachmentAsync(string            file,
                                                                           string?           kind,
                                                                           CancellationToken cancellationToken)
        {
            RecipeAttachmentKind? chosenKind = kind?.Trim().ToLowerInvariant() switch
            {
                null          => RecipeAttachmentKinds.Suggest(file),
                "group-image" => RecipeAttachmentKind.GroupImage,
                "quickload"   => RecipeAttachmentKind.QuickLoad,
                "grt"         => RecipeAttachmentKind.GordonsReloadingTool,
                "shotview"    => RecipeAttachmentKind.ShotView,
                "other"       => RecipeAttachmentKind.Other,
                _             => null
            };
            if (chosenKind is null)
            {
                return Result.Fail<NewRecipeAttachment>(
                    $"'{kind}' is not a kind of attachment. Choose from: group-image, quickload, grt, shotview, other.");
            }

            FileInfo info = new(file);
            if (!info.Exists)
            {
                return Result.Fail<NewRecipeAttachment>($"File '{file}' was not found.");
            }

            Result size = RecipeValidator.ValidateAttachmentSize(info.Length);
            return size.IsFailed
                ? size
                : new NewRecipeAttachment(info.Name, chosenKind.Value,
                                          await File.ReadAllBytesAsync(info.FullName, cancellationToken)
                                                    .ConfigureAwait(false));
        }

        Task<int> ChangeFirearmLinkAsync(
            string                                                                  verb,
            string                                                                  outcome,
            string                                                                  recipe,
            string                                                                  firearm,
            string?                                                                 cartridge,
            Func<MlrbId, int, Guid, CancellationToken, Task<Result<RecipeChange>>> change,
            CancellationToken                                                       cancellationToken)
        {
            string firearmName = firearm;
            return ChangeAsync(verb, recipe, cartridge,
                               async found =>
                               {
                                   Result<Firearm> foundFirearm =
                                       await _reader.FindFirearmAsync(firearm, cancellationToken).ConfigureAwait(false);
                                   if (foundFirearm.IsFailed)
                                   {
                                       return foundFirearm.ToResult();
                                   }

                                   firearmName = foundFirearm.Value.Name;
                                   return await change(found.Id, found.Version, foundFirearm.Value.Id,
                                                       cancellationToken).ConfigureAwait(false);
                               },
                               (found, _) => $"Recipe '{found.Name}' {outcome} firearm '{firearmName}'.",
                               cancellationToken);
        }

        static string DescribeSavedRevision(Recipe recipe, RecipeChange changed) =>
            $"Recipe '{recipe.Name}' is saved at revision {changed.RevisionNumber}.";

        void WarnAboutPredictedVelocities(Recipe recipe)
        {
            int[] numbers = recipe.Velocities
                                  .Where(velocity => velocity.Predicted is not null &&
                                                     velocity.RevisionNumber == recipe.CurrentRevision.Number)
                                  .Select(velocity => velocity.Number)
                                  .ToArray();
            if (numbers.Length > 0)
            {
                CliDisplay.PrintWarning($"Recheck the predicted velocities of this revision: {string.Join(", ", numbers)}. " +
                                        "They may have been calculated from the values you corrected.");
            }
        }

        Task<int> ChangeAsync(string                                   verb,
                              string                                   recipe,
                              string?                                  cartridge,
                              Func<Recipe, Task<Result<RecipeChange>>> change,
                              Func<Recipe, RecipeChange, string>       describe,
                              CancellationToken                        cancellationToken,
                              Action<Recipe>?                          afterChange = null,
                              Func<string?>?                           unchanged   = null) =>
            RunAsync(verb, async () =>
            {
                Result<RecipeWithCartridge> found =
                    await _reader.FindAsync(recipe, cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                Result<RecipeChange> changed = await change(found.Value.Recipe).ConfigureAwait(false);
                if (changed.IsSuccess)
                {
                    if (changed.Value.Changed)
                    {
                        CliDisplay.PrintSuccess(describe(found.Value.Recipe, changed.Value));
                        afterChange?.Invoke(found.Value.Recipe);
                    }
                    else if (unchanged?.Invoke() is { } message)
                    {
                        CliDisplay.PrintInfo(message);
                    }
                    else
                    {
                        CliDisplay.PrintSuccess("There was nothing to change, so nothing was saved.");
                    }
                }

                return changed.ToResult();
            });

        async Task<int> RunAsync(string verb, Func<Task<Result>> action)
        {
            string commandName = $"recipes {verb}";
            Logger.Information("Starting command {CommandName}.", commandName);
            int returnCode = ReturnCodes.RECIPE_FAILURE;
            try
            {
                CliDisplay.PrintCommandHeader($"Recipes: {verb}");
                Result result = await action().ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    returnCode = ReturnCodes.SUCCESS;
                }

                foreach (IError error in result.Errors)
                {
                    CliDisplay.PrintFailure(error.Message);
                }

                return returnCode;
            }
            catch (OperationCanceledException)
            {
                returnCode = ReturnCodes.COMMAND_CANCELLED;
                Logger.Information("Command {CommandName} was canceled.", commandName);
                throw;
            }
            catch (Exception exception)
            {
                Logger.Error(exception, "Command {CommandName} failed.", commandName);
                CliDisplay.PrintFailure($"Unexpected problem: {exception.Message}");
                return returnCode;
            }
            finally
            {
                Logger.Information("Completed command {CommandName} with return code {ReturnCode}.",
                                   commandName, returnCode);
            }
        }
    }
}
