using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;

namespace MyLittleRangeBook
{
    [RegisterCommands("firearms")]
    public sealed class ChangeFirearmStatusCommands : MlrbCommandBase
    {
        readonly IFirearmEventWriter _firearmEventWriter;

        public ChangeFirearmStatusCommands(ILogger             logger,
                                           ICliDisplay         cliDisplay,
                                           IFirearmEventWriter firearmEventWriter) : base(logger, cliDisplay)
        {
            _firearmEventWriter = firearmEventWriter;
        }

        /// <summary>
        ///     Mark a firearm as active: it is being used again.
        /// </summary>
        /// <param name="firearmName">The name of the firearm.</param>
        /// <param name="note">Why the status changed. It is added to the firearm's notes.</param>
        /// <param name="cancellationToken"></param>
        [Command("activate")]
        [UsedImplicitly]
        public Task<int> Activate(string            firearmName,
                                  string?           note              = null,
                                  CancellationToken cancellationToken = default) =>
            ChangeStatusAsync("activate", "active", _firearmEventWriter.ActivateAsync, firearmName, note,
                              cancellationToken);

        /// <summary>
        ///     Mark a firearm as inactive: it was sold, is broken, or isn't being used. Its records are kept.
        /// </summary>
        /// <param name="firearmName">The name of the firearm.</param>
        /// <param name="note">Why the status changed. It is added to the firearm's notes.</param>
        /// <param name="cancellationToken"></param>
        [Command("deactivate")]
        [UsedImplicitly]
        public Task<int> Deactivate(string            firearmName,
                                    string?           note              = null,
                                    CancellationToken cancellationToken = default) =>
            ChangeStatusAsync("deactivate", "inactive", _firearmEventWriter.DeactivateAsync, firearmName, note,
                              cancellationToken);

        async Task<int> ChangeStatusAsync(
            string                                                                       verb,
            string                                                                       status,
            Func<string?, string?, CancellationToken, Task<Result<FirearmStatusChange>>> changeStatus,
            string                                                                       firearmName,
            string?                                                                      note,
            CancellationToken                                                            cancellationToken)
        {
            string commandName = $"firearms {verb}";
            Logger.Information("Starting command {CommandName}.", commandName);
            int returnCode = ReturnCodes.FIREARM_STATUS_CHANGE_FAILURE;
            try
            {
                CliDisplay.PrintCommandHeader($"Mark firearm {status}");
                Result<FirearmStatusChange> result =
                    await changeStatus(firearmName, note, cancellationToken).ConfigureAwait(false);
                if (result.IsFailed)
                {
                    CliDisplay.PrintFailure($"Failed to {verb} firearm: " +
                                            string.Join("; ", result.Errors.Select(error => error.Message)));
                    return returnCode;
                }

                string message = $"Firearm '{result.Value.FirearmName}' is now {status}.";
                if (!result.Value.Changed)
                {
                    message = $"Firearm '{result.Value.FirearmName}' is already {status}. Nothing was changed.";
                    if (!string.IsNullOrWhiteSpace(note))
                    {
                        message += " The note was not saved.";
                    }
                }

                CliDisplay.PrintSuccess(message);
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
                Logger.Error(exception, "Failed to {Verb} firearm.", verb);
                CliDisplay.PrintFailure($"Failed to {verb} firearm: " + exception.Message);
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
