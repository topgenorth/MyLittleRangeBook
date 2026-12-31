using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook.Recipes
{
    [RegisterCommands("recipes")]
    public sealed class RecipeCommands : MlrbCommandBase
    {
        readonly IRecipeReader      _reader;
        readonly IRecipeEventWriter _writer;

        public RecipeCommands(ILogger            logger,
                              ICliDisplay        cliDisplay,
                              IRecipeReader      reader,
                              IRecipeEventWriter writer) : base(logger, cliDisplay)
        {
            _reader = reader;
            _writer = writer;
        }

        /// <summary>
        ///     Add a recipe. Lengths are in inches and weights in grains unless you give a unit.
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
        [Command("add")]
        [UsedImplicitly]
        public Task<int> Add(
            string name,
            string cartridge,
            string projectileMake,
            string projectileModel,
            decimal projectileWeight,
            string powderMake,
            string powderType,
            decimal chargeWeight,
            string primerMake,
            string primerType,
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
            CancellationToken cancellationToken = default) =>
            RunAsync("add", async () =>
            {
                RecipeOptions options = new RecipeOptions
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
                Result<RecipeValues> values = options.ApplyTo(RecipeOptions.Blank);
                if (values.IsFailed)
                {
                    return values.ToResult();
                }

                Result<CartridgeCatalogItem> found =
                    await _reader.FindCartridgeAsync(cartridge, cancellationToken).ConfigureAwait(false);
                if (found.IsFailed)
                {
                    return found.ToResult();
                }

                Result<MlrbId> created = await _writer.CreateAsync(name, found.Value.Id, values.Value, note,
                                                                   cancellationToken).ConfigureAwait(false);
                if (created.IsSuccess)
                {
                    CliDisplay.PrintSuccess(
                        $"Recipe '{name.Trim()}' for {found.Value.Name} added with ID {created.Value}.");
                }

                return created.ToResult();
            });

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
        ///     Show the current revision of a recipe, with its notes, parent, variants, and linked firearms.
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
                Result details = Result.Merge(related.ToResult(), firearmLinks.ToResult());
                if (details.IsSuccess)
                {
                    RecipePrinter.PrintDetails(CliDisplay.Console, found.Value, related.Value, firearmLinks.Value);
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
            return ChangeValuesAsync("revise", recipe, cartridge, options,
                                     (found, values) => _writer.ReviseAsync(found.Id, found.Version, values,
                                         reason, cancellationToken),
                                     cancellationToken);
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
            return ChangeValuesAsync("correct", recipe, cartridge, options,
                                     (found, values) => _writer.CorrectAsync(found.Id, found.Version, values,
                                         cancellationToken),
                                     cancellationToken);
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

        Task<int> ChangeValuesAsync(string                                                  verb,
                                    string                                                  recipe,
                                    string?                                                 cartridge,
                                    RecipeOptions                                           options,
                                    Func<Recipe, RecipeValues, Task<Result<RecipeChange>>> change,
                                    CancellationToken                                       cancellationToken) =>
            ChangeAsync(verb, recipe, cartridge,
                        async found =>
                        {
                            Result<RecipeValues> values = options.ApplyTo(found.CurrentRevision.Values);
                            return values.IsFailed
                                ? values.ToResult()
                                : await change(found, values.Value).ConfigureAwait(false);
                        },
                        (found, changed) => $"Recipe '{found.Name}' is saved at revision {changed.RevisionNumber}.",
                        cancellationToken);

        Task<int> ChangeAsync(string                                   verb,
                              string                                   recipe,
                              string?                                  cartridge,
                              Func<Recipe, Task<Result<RecipeChange>>> change,
                              Func<Recipe, RecipeChange, string>       describe,
                              CancellationToken                        cancellationToken) =>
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
                    CliDisplay.PrintSuccess(changed.Value.Changed
                                                ? describe(found.Value.Recipe, changed.Value)
                                                : "There was nothing to change, so nothing was saved.");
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
