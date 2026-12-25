using System.Text.Json;
using ConsoleAppFramework;
using FluentResults;
using Fisher;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Recipes;

namespace MyLittleRangeBook
{
    [RegisterCommands("recipes")]
    [UsedImplicitly]
    public class AddReloadingRecipeToFirearmCommand
    {
        readonly ICliDisplay      _cliDisplay;
        readonly ILogger          _logger;
        readonly IDocumentSession _session;
        readonly IRecipeCartridgeCatalogLinker _recipeCatalogLinker;

        public AddReloadingRecipeToFirearmCommand(ICliDisplay      cliDisplay,
                                                  ILogger          logger,
                                                  IDocumentSession session,
                                                  IRecipeCartridgeCatalogLinker recipeCatalogLinker)
        {
            _cliDisplay          = cliDisplay;
            _logger              = logger;
            _session             = session;
            _recipeCatalogLinker = recipeCatalogLinker;
        }

        /// <summary>
        ///     Adds a new reloading recipe to the specified firearm.
        /// </summary>
        /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
        /// <returns>
        ///     A task that represents the asynchronous operation.
        ///     The task result contains an integer, where 0 indicates success (ReturnCodes.SUCCESS)
        ///     and 1 indicates failure (ReturnCodes.FAILURE).
        /// </returns>
        [Command("add-json-file")]
        [UsedImplicitly]
        public async Task<int> AddRecipeJson(string            json,
                                             CancellationToken cancellationToken = default)
        {
            _cliDisplay.PrintCommandHeader("Add recipe");
            if (string.IsNullOrWhiteSpace(json))
            {
                _logger.Warning("JSON string is null or empty.");
                _cliDisplay.PrintFailure("JSON name must be provided.");
                return ReturnCodes.FAILURE;
            }

            Guid commandId = Guid.CreateVersion7();

            Recipe? recipe    = null;

            try
            {
                recipe               = JsonSerializer.Deserialize<Recipe>(json);
                recipe!.CorrelationId = commandId;
                recipe.CausationId   = commandId;


                _session.Store(recipe);
            }
            catch (Exception ex)
            {

                _logger.Error(ex, "Failed to deserialize JSON to Recipe.");
                _cliDisplay.PrintFailure("Invalid JSON format.");
                return ReturnCodes.FAILURE;
            }


            int returnCode = ReturnCodes.SUCCESS;

            if (recipe == null)
            {
                _logger.Warning("Deserialized recipe is null.");
                _cliDisplay.PrintFailure("Failed to deserialize recipe.");
                returnCode =  ReturnCodes.FAILURE;
            }
            else
            {
                await _session.SaveChangesAsync(cancellationToken);
                _cliDisplay.PrintSuccess("Reloading recipe added successfully.");
            }

            return returnCode;
        }

        [Command("backfill-cartridge-catalog-ids")]
        [UsedImplicitly]
        public async Task<int> BackfillCartridgeCatalogIds(CancellationToken cancellationToken = default)
        {
            _cliDisplay.PrintCommandHeader("Link recipes to cartridge catalog");
            try
            {
                Result<RecipeCartridgeCatalogLinkResult> result =
                    await _recipeCatalogLinker.BackfillAsync(cancellationToken).ConfigureAwait(false);
                if (result.IsFailed)
                {
                    _cliDisplay.PrintFailure("Failed to link recipe cartridges: " +
                                             string.Join("; ", result.Errors.Select(error => error.Message)));
                    return ReturnCodes.FAILURE;
                }

                RecipeCartridgeCatalogLinkResult counts = result.Value;
                _cliDisplay.PrintSuccess(
                    $"Linked {counts.LinkedCount}; already linked {counts.AlreadyLinkedCount}; " +
                    $"ambiguous {counts.AmbiguousCount}; unmatched {counts.UnmatchedCount}.");
                return ReturnCodes.SUCCESS;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Failed to backfill recipe cartridge catalog IDs.");
                _cliDisplay.PrintFailure("Failed to link recipe cartridges: " + exception.Message);
                return ReturnCodes.FAILURE;
            }
        }
    }
}