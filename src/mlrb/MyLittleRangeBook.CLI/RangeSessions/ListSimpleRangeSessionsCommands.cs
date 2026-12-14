using ConsoleAppFramework;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;

namespace MyLittleRangeBook.RangeSessions
{
    /// <summary>
    ///     This class will display all the simple range sessions in a table to the console.
    /// </summary>
    [RegisterCommands("rangesessions")]
    [UsedImplicitly]
    public sealed class ListSimpleRangeSessionsCommands
    {
        readonly ICliDisplay                  _cliDisplay;
        readonly ILogger                      _logger;
        readonly ISimpleRangeSessionListPrinter _printer;

        public ListSimpleRangeSessionsCommands(ICliDisplay                  cliDisplay,
                                             ILogger                      logger,
                                             ISimpleRangeSessionListPrinter printer)
        {
            _cliDisplay                   = cliDisplay;
            _logger                       = logger;
            _printer                      = printer;
        }

        /// <summary>
        ///     List all the range sessions in the database.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("list")]
        [UsedImplicitly]
        public async Task<int> ListRangeSessions(CancellationToken cancellationToken)
        {
            throw new NotImplementedException();
            // int returnCode;
            // _cliDisplay.PrintCommandHeader("List range sessions.");
            // Result<IEnumerable<SimpleRangeSession>> rangeSessions = await _simpleRangeSessionService
            //                                                          .GetSimpleRangeSessionsAsync(cancellationToken)
            //                                                        .ConfigureAwait(false);
            // if (rangeSessions.IsFailed)
            // {
            //     _cliDisplay.PrintFailure("Could not retrieve the list.");
            //     _logger.Warning("Failed to retrieve list from database.");
            //
            //     returnCode = FAILURE;
            //     goto ExitCommand;
            // }
            //
            // await _printer.Start().ConfigureAwait(false);
            // foreach (SimpleRangeSession sre in rangeSessions.Value)
            // {
            //     if (cancellationToken.IsCancellationRequested)
            //     {
            //         _logger.Warning("Operation cancelled by user.");
            //         _cliDisplay.PrintFailure("Operation cancelled.");
            //         await _printer.Finish().ConfigureAwait(false);
            //
            //         returnCode = COMMAND_CANCELLED;
            //         goto ExitCommand;
            //     }
            //
            //     await _printer.AddRow(sre).ConfigureAwait(false);
            // }
            //
            // await _printer.Finish().ConfigureAwait(false);
            // returnCode = SUCCESS;
            //
            // ExitCommand:
            // System.Console.ReadKey();
            //
            // return returnCode;
        }
    }
}