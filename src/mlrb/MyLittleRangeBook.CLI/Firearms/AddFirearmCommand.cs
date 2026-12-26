using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook
{
    [RegisterCommands("firearms")]
    public sealed class AddFirearmCommand : MlrbCommandBase
    {
        readonly IFirearmEventWriter _firearmEventWriter;

        public AddFirearmCommand(ILogger             logger,
                                 ICliDisplay         cliDisplay,
                                 IFirearmEventWriter firearmEventWriter) : base(logger, cliDisplay)
        {
            _firearmEventWriter = firearmEventWriter;
        }

        [Command("add")]
        [UsedImplicitly]
        public async Task<int> AddFirearm(string?           firearmName,
                                          MlrbId            cartridgeId,
                                          FirearmType       type,
                                          CancellationToken cancellationToken = default)
        {
            const string commandName = "firearms add";
            Logger.Information("Starting command {CommandName}.", commandName);
            int returnCode = ReturnCodes.FAILURE;
            try
            {
                CliDisplay.PrintCommandHeader("Add firearm");
                Result<Guid> result = await _firearmEventWriter.CreateAsync(
                                                                            firearmName,
                                                                            cartridgeId,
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