using ConsoleAppFramework;
using FluentResults;
using Fisher;
using JasperFx.Events;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.RangeEvents;

namespace MyLittleRangeBook.RangeSessions
{
    /// <summary>
    ///     Allows us to create a new Range Event from the CLI, and optionally the FIT file that goes with it.
    /// </summary>
    [RegisterCommands("rangeevents")]
    [UsedImplicitly]
    public sealed class AddNewSimpleRangeEventCommand
    {
        readonly ICliDisplay      _cliDisplay;
        readonly ILogger          _logger;
        readonly IRangeSessionEventWriter _rangeSessionEventWriter;

        public AddNewSimpleRangeEventCommand(ICliDisplay      cliDisplay,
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
        ///     The name of the firearm. If this is omitted, then the CLI will promot for values based on what is
        ///     in the database already.
        /// </param>
        /// <param name="rounds">How many rounds were used. Required. Must be zero or greater.</param>
        /// <param name="range">The name of the shooting range.</param>
        /// <param name="ammo">A description of the ammo used. The recommended format is PROJECTILE[,|;]POWDER[</param>
        /// <param name="notes">Any notes or comments.  Optional</param>
        /// <param name="eventDate">The eventDate of the range trip in YYYY-MM-DD format. Default to today if omitted.</param>
        /// <param name="quiet">If this parameter is provided, then the command will display minimal output to the console.</param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("add")]
        [UsedImplicitly]
        public async Task<int> AddSimpleRangeEventAsync(string                          firearm,
                                                        int                             rounds,
                                                        string                          range,
                                                        string                          ammo              = "",
                                                        string                          notes             = "",
                                                        [RangeTripDateParser] DateOnly? eventDate         = null,
                                                        bool                            quiet             = false,
                                                        CancellationToken               cancellationToken = default)
        {
            int returnValue = -1;
            _cliDisplay.PrintCommandHeader("Add a range event.");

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