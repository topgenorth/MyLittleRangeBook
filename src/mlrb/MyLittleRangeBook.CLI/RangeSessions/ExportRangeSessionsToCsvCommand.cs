using ConsoleAppFramework;
using Fisher;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;

namespace MyLittleRangeBook.RangeSessions
{
    [RegisterCommands("rangesessions")]
    [UsedImplicitly]
    public sealed class ExportRangeSessionsToCsvCommand
    {
        readonly ICliDisplay      _cliDisplay;
        readonly IDocumentSession _session;
        readonly ILogger          _logger;

        public ExportRangeSessionsToCsvCommand(ICliDisplay cliDisplay, IDocumentSession session, ILogger logger)
        {
            _cliDisplay = cliDisplay;
            _session    = session;
            _logger     = logger;
        }

        /// <summary>
        ///     Exports range sessions to a CSV file that can be imported again.
        /// </summary>
        /// <param name="file">The path to the CSV file to create or replace.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>An integer indicating the result code of the operation.</returns>
        [Command("export-to-csv")]
        [UsedImplicitly]
        public async Task<int> ExportToCsvFile(string file, CancellationToken cancellationToken = default)
        {
            _cliDisplay.PrintCommandHeader("Export range sessions to CSV");
            try
            {
                await using FileStream stream = new(file, FileMode.Create, FileAccess.Write, FileShare.None);
                int exportedCount = await SimpleRangeSessionCsvExporter.ExportAsync(_session, stream, cancellationToken)
                    .ConfigureAwait(false);
                _cliDisplay.PrintSuccess($"Exported {exportedCount} range sessions to '{file}'.");
                return ReturnCodes.SUCCESS;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "An error occurred while exporting range sessions to '{csvFileName}'.", file);
                _cliDisplay.PrintFailure($"An error occurred while exporting range sessions to '{file}'.");
                return ReturnCodes.RANGE_SESSION_CSV_FILE_READ_FAILURE;
            }
        }

    }
}