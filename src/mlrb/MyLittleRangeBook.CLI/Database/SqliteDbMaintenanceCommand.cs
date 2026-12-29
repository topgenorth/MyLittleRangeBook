using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Sqlite;

namespace MyLittleRangeBook.Database
{
    [RegisterCommands("db")]
    [UsedImplicitly]
    public class SqliteDbMaintenanceCommand : MlrbSqliteCommandBase
    {
        public SqliteDbMaintenanceCommand(ILogger logger, ICliDisplay cliDisplay, ISqliteHelper sqliteHelper) :
            base(logger, cliDisplay, sqliteHelper) { }

        /// <summary>
        /// Perform some SQLite database maintenance.
        /// </summary>
        [Command("maintenance")]
        [UsedImplicitly]
        public async Task<int> SqliteMaintenance(CancellationToken cancellationToken)
        {
            CliDisplay.PrintCommandHeader("SQLite Maintenance.");
            Result result = await SqliteHelper.MaintainDatabaseAsync(cancellationToken).ConfigureAwait(false);
            if (result.IsFailed)
            {
                CliDisplay.PrintFailure(string.Join("; ", result.Errors.Select(error => error.Message)));
                return ReturnCodes.FAILURE;
            }

            CliDisplay.PrintSuccess("SQLite maintenance finished.");
            return ReturnCodes.SUCCESS;
        }
    }
}