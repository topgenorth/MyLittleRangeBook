using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook
{
    [RegisterCommands("firearms")]
    public sealed class AddFirearmCommand : MlrbCommandBase
    {
        readonly ICartridgeCatalogService _cartridgeCatalogService;
        readonly IFirearmEventWriter      _firearmEventWriter;

        public AddFirearmCommand(ILogger                  logger,
                                 ICliDisplay              cliDisplay,
                                 IFirearmEventWriter      firearmEventWriter,
                                 ICartridgeCatalogService cartridgeCatalogService) : base(logger, cliDisplay)
        {
            _firearmEventWriter      = firearmEventWriter;
            _cartridgeCatalogService = cartridgeCatalogService;
        }

        /// <summary>
        ///     Add a firearm.
        /// </summary>
        /// <param name="firearmName">The name of the firearm, which must be unique.</param>
        /// <param name="cartridge">--cartridge-id, The name, alias, or ID of the cartridge.</param>
        /// <param name="type">Rifle, Pistol, or Shotgun.</param>
        /// <param name="cancellationToken"></param>
        [Command("add")]
        [UsedImplicitly]
        public async Task<int> AddFirearm(string?           firearmName,
                                          string            cartridge,
                                          FirearmType       type,
                                          CancellationToken cancellationToken = default)
        {
            const string commandName = "firearms add";
            Logger.Information("Starting command {CommandName}.", commandName);
            int returnCode = ReturnCodes.FAILURE;
            try
            {
                CliDisplay.PrintCommandHeader("Add firearm");
                Result<CartridgeCatalogItem> foundCartridge =
                    await _cartridgeCatalogService.FindCartridgeAsync(cartridge, cancellationToken)
                                                  .ConfigureAwait(false);
                if (foundCartridge.IsFailed)
                {
                    CliDisplay.PrintFailure("Failed to add firearm: " +
                                            string.Join("; ", foundCartridge.Errors.Select(error => error.Message)));
                    returnCode = ReturnCodes.FIREARM_ADD_FAILURE;
                    return returnCode;
                }

                Result<Guid> result = await _firearmEventWriter.CreateAsync(
                                                                            firearmName,
                                                                            foundCartridge.Value.Id,
                                                                            type,
                                                                            cancellationToken).ConfigureAwait(false);
                if (result.IsFailed)
                {
                    CliDisplay.PrintFailure("Failed to add firearm: " +
                                            string.Join("; ", result.Errors.Select(error => error.Message)));
                    returnCode = ReturnCodes.FIREARM_ADD_FAILURE;
                    return returnCode;
                }

                CliDisplay.PrintSuccess($"Firearm '{firearmName?.Trim()}' added with ID {result.Value}.");
                returnCode = ReturnCodes.SUCCESS;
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
                Logger.Error(exception, "Failed to add firearm.");
                CliDisplay.PrintFailure("Failed to add firearm: " + exception.Message);
                returnCode = ReturnCodes.FIREARM_ADD_FAILURE;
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