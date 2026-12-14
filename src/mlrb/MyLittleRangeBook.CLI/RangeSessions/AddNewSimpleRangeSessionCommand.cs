using ConsoleAppFramework;
using FluentResults;
using Fisher;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;

namespace MyLittleRangeBook.RangeSessions
{
    /// <summary>
    ///     Allows us to create a new Range Session from the CLI, and optionally the FIT file that goes with it.
    /// </summary>
    [RegisterCommands("rangesessions")]
    [UsedImplicitly]
    public sealed class AddNewSimpleRangeSessionCommand
    {
        readonly ICliDisplay      _cliDisplay;
        readonly ILogger          _logger;
        readonly IRangeSessionEventWriter _rangeSessionEventWriter;

        public AddNewSimpleRangeSessionCommand(ICliDisplay      cliDisplay,
                                             ILogger          logger,
                                             IRangeSessionEventWriter rangeSessionEventWriter)
        {
            _cliDisplay = cliDisplay;
            _logger     = logger;
            _rangeSessionEventWriter = rangeSessionEventWriter;
        }

        /// <summary>
        ///     Add a new range trip.
        /// </summary>
        /// <param name="firearm">
        ///     The name of the firearm. Required.
        /// </param>
        /// <param name="rounds">How many rounds were used. Defaults to zero and must be zero or greater.</param>
        /// <param name="range">The name of the shooting range, if known.</param>
        /// <param name="ammo">A description of the ammo used. The recommended format is PROJECTILE[,|;]POWDER[</param>
        /// <param name="notes">Any notes or comments.  Optional</param>
        /// <param name="eventDate">The eventDate of the range trip in YYYY-MM-DD format. Default to today if omitted.</param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("add")]
        [UsedImplicitly]
        public async Task<int> AddSimpleRangeSessionAsync(string                          firearm,
                                                          int                             rounds            = 0,
                                                          string                          range             = "",
                                                          string                          ammo              = "",
                                                          string                          notes             = "",
                                                          [RangeTripDateParser] DateOnly? eventDate         = null,
                                                          CancellationToken               cancellationToken = default)
        {
            int returnValue = -1;
            _cliDisplay.PrintCommandHeader("Add a range session.");

            Guid     id            = Guid.CreateVersion7();
            Guid     correlationId = id;
            Guid     causationId   = id;
            DateOnly ed            = eventDate ?? DateOnly.FromDateTime(DateTime.UtcNow);
            string firearmName = firearm.Trim();
            string rangeName = range.Trim();

            if (string.IsNullOrWhiteSpace(firearmName))
            {
                _cliDisplay.PrintFailure("A firearm name is required.");
                return ReturnCodes.FAILURE;
            }

            if (rounds < 0)
            {
                _cliDisplay.PrintFailure("Rounds fired must be zero or greater.");
                return ReturnCodes.FAILURE;
            }

            SimpleRangeSessionCreatedFromCli e = new(id,
                                                     correlationId,
                                                     causationId,
                                                     ed,
                                                     firearmName,
                                                     rangeName,
                                                     rounds,
                                                     ammo.Trim(), notes.Trim(), DateTimeOffset.UtcNow);

            try
            {
                Result result = await _rangeSessionEventWriter.CreateAsync(e, cancellationToken);
                if (result.IsFailed)
                {
                    _logger.Error("Could not create the simple range session: {Errors}", result.Errors);
                    _cliDisplay.PrintFailure("Could not create the simple range session.");
                    return ReturnCodes.SIMPLE_RANGE_SESSION_FAILED_TO_CREATE;
                }

                returnValue = ReturnCodes.SUCCESS;
                _cliDisplay.PrintSuccess("Simple range session created successfully.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.Error(exception, "Could not create the simple range session.");
                _cliDisplay.PrintFailure("Could not create the simple range session.");
                returnValue = ReturnCodes.SIMPLE_RANGE_SESSION_FAILED_TO_CREATE;
            }


            return returnValue;
        }
    }
}