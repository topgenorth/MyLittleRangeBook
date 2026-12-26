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
        internal sealed record FirearmListItem(string Name, string Type, string Cartridge, int RoundCount);

        internal class FirearmsTablePrinter : IConsolePrinter
        {
            IEnumerable<FirearmListItem> _firearms = [];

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

                foreach (FirearmListItem firearm in _firearms)
                {
                    table.AddRow(firearm.Name, firearm.Type, firearm.Cartridge, firearm.RoundCount.ToString());
                }

                Panel p = new Panel(table).Expand().Border(BoxBorder.None);

                return p;
            }

            internal FirearmsTablePrinter SetFirearms(IEnumerable<FirearmListItem> firearms)
            {
                _firearms = firearms;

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
        ///     List all the active firearms.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("list")]
        [UsedImplicitly]
        public async Task<int> PrintFirearmsToConsole(CancellationToken cancellationToken = default)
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

                IReadOnlyList<Firearm> firearms = await _querySession.Query<Firearm>()
                    .Where(firearm => firearm.IsActive)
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
                    roundCounts.GetValueOrDefault(Firearm.NormalizeName(firearm.Name))));

                _printer.SetFirearms(items).Print(CliDisplay.Console);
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