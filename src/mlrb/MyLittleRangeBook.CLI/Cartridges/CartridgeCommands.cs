using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Cartridges
{
    [RegisterCommands("cartridges")]
    public class CartridgeCommands : MlrbCommandBase
    {
        readonly ICartridgeCatalogService _catalogService;
        readonly CartridgesTablePrinter   _printer;

        public CartridgeCommands(ILogger                logger,
                                 ICliDisplay            cliDisplay,
                                 ICartridgeCatalogService catalogService) : base(logger, cliDisplay)
        {
            _catalogService = catalogService;
            _printer        = new CartridgesTablePrinter();
        }

        /// <summary>
        ///     List all the active cartridges.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("list")]
        [UsedImplicitly]
        public async Task<int> PrintCartridgesToConsole(bool includeRetired = false,
                                                        CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("List cartridges");

            try
            {
                Result<IReadOnlyList<CartridgeCatalogItem>> result =
                    await _catalogService.GetAllAsync(includeRetired, cancellationToken).ConfigureAwait(false);
                if (result.IsFailed)
                {
                    CliDisplay.PrintFailure("Failed to retrieve cartridges: " + FormatErrors(result));
                    return ReturnCodes.FAILURE;
                }

                _printer.SetCartridges(result.Value).Print(AnsiConsole.Console);

                CliDisplay.PrintSuccess("Cartridges retrieved.");

                return ReturnCodes.SUCCESS;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Logger.Error(exception, "Failed to retrieve cartridges.");
                CliDisplay.PrintFailure("Failed to retrieve cartridges: " + exception.Message);
                return ReturnCodes.FAILURE;
            }
        }

        /// <summary>
        ///     Add a new cartridge.
        /// </summary>
        /// <param name="name">The name of the cartridge.</param>
        /// <param name="commonName">The common name of the cartridge.</param>
        /// <param name="diameterValue">Optional projectile diameter, with the source unit provided separately.</param>
        /// <param name="diameterUnit">Unit for the optional projectile diameter.</param>
        /// <param name="handgun">Add the descriptive Handgun use tag.</param>
        /// <param name="rifle">Add the descriptive Rifle use tag.</param>
        /// <param name="shotgun">Add the descriptive Shotgun use tag.</param>
        /// <param name="confirmDistinct">Confirm a distinct identity after reviewing possible duplicate candidates.</param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("add")]
        [UsedImplicitly]
        public async Task<int> AddCartridge(string?                     name,
                                            string?                    commonName       = null,
                                            decimal?                   diameterValue   = null,
                                            CartridgeDiameterUnit?     diameterUnit    = null,
                                            bool                       handgun         = false,
                                            bool                       rifle           = false,
                                            bool                       shotgun         = false,
                                            bool                       confirmDistinct = false,
                                            CancellationToken          cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Add cartridge");
            try
            {
                List<CartridgeUseType> useTags = GetUseTags(handgun, rifle, shotgun);
                Result<MlrbId> result = await _catalogService.AddCustomAsync(name,
                                                                           commonName,
                                                                           diameterValue,
                                                                           diameterUnit,
                                                                           useTags,
                                                                           confirmDistinct,
                                                                           cancellationToken)
                                                            .ConfigureAwait(false);
                if (result.IsFailed)
                {
                    CliDisplay.PrintFailure("Failed to add cartridge: " + FormatErrors(result));
                    return ReturnCodes.FAILURE;
                }

                CliDisplay.PrintSuccess($"Cartridge '{name}' added with ID {result.Value}.");
                return ReturnCodes.SUCCESS;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Logger.Error(exception, "Failed to add cartridge.");
                CliDisplay.PrintFailure("Failed to add cartridge: " + exception.Message);
                return ReturnCodes.FAILURE;
            }
        }

        [Command("correct")]
        [UsedImplicitly]
        public async Task<int> CorrectCartridge(MlrbId cartridgeId,
                                                string? name,
                                                string? commonName = null,
                                                decimal? diameterValue = null,
                                                CartridgeDiameterUnit? diameterUnit = null,
                                                bool handgun = false,
                                                bool rifle = false,
                                                bool shotgun = false,
                                                bool confirmDistinct = false,
                                                bool clearDiameter = false,
                                                bool replaceUseTags = false,
                                                CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Correct cartridge");
            return await ExecuteAsync(
                () => _catalogService.CorrectCustomAsync(cartridgeId, name, commonName, diameterValue, diameterUnit,
                                                           GetUseTags(handgun, rifle, shotgun), confirmDistinct,
                                                           clearDiameter, replaceUseTags,
                                                           cancellationToken),
                "Cartridge corrected.", "Failed to correct cartridge.").ConfigureAwait(false);
        }

        [Command("retire")]
        [UsedImplicitly]
        public async Task<int> RetireCartridge(MlrbId cartridgeId, CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Retire cartridge");
            return await ExecuteAsync(() => _catalogService.RetireAsync(cartridgeId, cancellationToken),
                                      "Cartridge retired.", "Failed to retire cartridge.").ConfigureAwait(false);
        }

        [Command("restore")]
        [UsedImplicitly]
        public async Task<int> RestoreCartridge(MlrbId cartridgeId, CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Restore cartridge");
            return await ExecuteAsync(() => _catalogService.RestoreAsync(cartridgeId, cancellationToken),
                                      "Cartridge restored.", "Failed to restore cartridge.").ConfigureAwait(false);
        }

        [Command("alias-add")]
        [UsedImplicitly]
        public async Task<int> AddAlias(MlrbId cartridgeId, string? alias, CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Add cartridge alias");
            return await ExecuteAsync(() => _catalogService.AddAliasAsync(cartridgeId, alias, cancellationToken),
                                      "Cartridge alias added.", "Failed to add cartridge alias.")
                .ConfigureAwait(false);
        }

        [Command("alias-remove")]
        [UsedImplicitly]
        public async Task<int> RemoveAlias(MlrbId cartridgeId, string? alias, CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("Remove cartridge alias");
            return await ExecuteAsync(() => _catalogService.RemoveAliasAsync(cartridgeId, alias, cancellationToken),
                                      "Cartridge alias removed.", "Failed to remove cartridge alias.")
                .ConfigureAwait(false);
        }

        async Task<int> ExecuteAsync(Func<Task<Result>> action, string successMessage, string failureMessage)
        {
            try
            {
                Result result = await action().ConfigureAwait(false);
                if (result.IsFailed)
                {
                    CliDisplay.PrintFailure(failureMessage + " " + FormatErrors(result));
                    return ReturnCodes.FAILURE;
                }

                CliDisplay.PrintSuccess(successMessage);
                return ReturnCodes.SUCCESS;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Logger.Error(exception, "{FailureMessage}", failureMessage);
                CliDisplay.PrintFailure(failureMessage + " " + exception.Message);
                return ReturnCodes.FAILURE;
            }
        }

        static List<CartridgeUseType> GetUseTags(bool handgun, bool rifle, bool shotgun)
        {
            List<CartridgeUseType> useTags = [];
            if (handgun)
            {
                useTags.Add(CartridgeUseType.Handgun);
            }

            if (rifle)
            {
                useTags.Add(CartridgeUseType.Rifle);
            }

            if (shotgun)
            {
                useTags.Add(CartridgeUseType.Shotgun);
            }

            return useTags;
        }

        static string FormatErrors(ResultBase result) =>
            string.Join("; ", result.Errors.Select(error => error.Message));
    }
}