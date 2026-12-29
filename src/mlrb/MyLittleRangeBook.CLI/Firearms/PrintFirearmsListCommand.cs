using ConsoleAppFramework;
using Fisher;
using Fisher.Linq;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Cartridges;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;
using Spectre.Console.Rendering;

namespace MyLittleRangeBook
{
    /// <summary>
    ///     This will display a list of firearms and the number of rounds discharged to date.
    /// </summary>
    [RegisterCommands("firearms")]
    public sealed class PrintFirearmsListCommand : MlrbCommandBase
    {
        internal sealed record FirearmListItem(string Name, string Type, string Cartridge, int RoundCount,
                                               FirearmStatus Status);

        internal class FirearmsTablePrinter : IConsolePrinter
        {
            IEnumerable<FirearmListItem> _firearms = [];
            bool                         _showStatus;

            public void Print(IAnsiConsole console) => console.Write(BuildRenderable());

            public IRenderable BuildRenderable()
            {
                Table table = new Table()
                             .Border(TableBorder.DoubleEdge)
                             .ShowRowSeparators()
                             .Expand()
                             .BorderColor(Color.White)
                             .AddColumn("Name",      col => col.Alignment(Justify.Left))
                             .AddColumn("Type",      col => col.Alignment(Justify.Center))
                             .AddColumn("Cartridge", col => col.Alignment(Justify.Center))
                             .AddColumn("Rounds",    col => col.Alignment(Justify.Center).Width(6));

                if (_showStatus)
                {
                    table.AddColumn("Status", col => col.Alignment(Justify.Center));
                }

                foreach (FirearmListItem firearm in _firearms)
                {
                    List<string> cells =
                        [firearm.Name, firearm.Type, firearm.Cartridge, firearm.RoundCount.ToString()];
                    if (_showStatus)
                    {
                        cells.Add(firearm.Status.ToString());
                    }

                    table.AddRow(cells.ToArray());
                }

                Panel p = new Panel(table).Expand().Border(BoxBorder.None);

                return p;
            }

            internal FirearmsTablePrinter SetFirearms(IEnumerable<FirearmListItem> firearms, bool showStatus = false)
            {
                _firearms   = firearms;
                _showStatus = showStatus;

                return this;
            }
        }

        readonly FirearmsTablePrinter     _printer = new();
        readonly IFirearmRoundCountService _roundCountService;
        readonly IQuerySession _querySession;
        readonly ICartridgeCatalogService _cartridgeCatalogService;

        public PrintFirearmsListCommand(ILogger                  logger,
                                        ICliDisplay              display,
                                        IFirearmRoundCountService roundCountService,
                                        IQuerySession             querySession,
                                        ICartridgeCatalogService  cartridgeCatalogService) : base(logger, display)
        {
            _roundCountService = roundCountService;
            _querySession = querySession;
            _cartridgeCatalogService = cartridgeCatalogService;
        }

        /// <summary>
        ///     List the firearms. Inactive firearms are left out unless they are asked for.
        /// </summary>
        /// <param name="includeInactive">Also list inactive firearms, and show the status of each firearm.</param>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("list")]
        [UsedImplicitly]
        public async Task<int> PrintFirearmsToConsole(bool              includeInactive   = false,
                                                      CancellationToken cancellationToken = default)
        {
            const string commandName = "firearms list";
            Logger.Information("Starting command {CommandName}.", commandName);
            int returnCode = ReturnCodes.FAILURE;
            try
            {
                CliDisplay.PrintCommandHeader("List firearms");

                Result<IReadOnlyList<FirearmRoundCount>> roundCountsResult =
                    await _roundCountService.GetRoundCountsAsync(cancellationToken).ConfigureAwait(false);
                if (roundCountsResult.IsFailed)
                {
                    CliDisplay.PrintFailure("Failed to retrieve firearm round counts: " +
                                            FormatErrors(roundCountsResult));
                    return returnCode;
                }

                IReadOnlyList<Firearm> firearms = await (includeInactive
                        ? _querySession.Query<Firearm>()
                        : _querySession.Query<Firearm>().Where(firearm => firearm.IsActive))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                Result<IReadOnlyList<CartridgeCatalogItem>> cartridgesResult =
                    await _cartridgeCatalogService.GetAllAsync(includeRetired: true,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                if (cartridgesResult.IsFailed)
                {
                    CliDisplay.PrintFailure("Failed to retrieve cartridges: " + FormatErrors(cartridgesResult));
                    return returnCode;
                }

                Dictionary<MlrbId, string> cartridgeNames = cartridgesResult.Value
                    .ToDictionary(cartridge => cartridge.Id, cartridge => cartridge.Name);
                Dictionary<string, int> roundCounts = roundCountsResult.Value
                    .GroupBy(count => Firearm.NormalizeName(count.Name))
                    .ToDictionary(group => group.Key, group => group.Sum(count => count.RoundCount));
                IEnumerable<FirearmListItem> items = firearms.Select(firearm => new FirearmListItem(
                    firearm.Name,
                    firearm.Type == FirearmType.Unknown ? "Not assigned" : firearm.Type.ToString(),
                    cartridgeNames.GetValueOrDefault(firearm.CartridgeId, "Not assigned"),
                    roundCounts.GetValueOrDefault(Firearm.NormalizeName(firearm.Name)),
                    firearm.Status));

                _printer.SetFirearms(items, includeInactive).Print(CliDisplay.Console);
                CliDisplay.PrintSuccess("Firearms listed.");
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
                Logger.Error(exception, "Failed to list firearms.");
                CliDisplay.PrintFailure("Failed to list firearms: " + exception.Message);
                returnCode = ReturnCodes.FAILURE;
                return returnCode;
            }
            finally
            {
                Logger.Information("Completed command {CommandName} with return code {ReturnCode}.",
                                   commandName, returnCode);
            }
        }

        static string FormatErrors(ResultBase result) =>
            string.Join("; ", result.Errors.Select(error => error.Message));
    }
}