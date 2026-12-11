using ConsoleAppFramework;
using FluentResults;
using JetBrains.Annotations;
using MyLittleRangeBook.Console;
using MyLittleRangeBook.Firearms;
using Spectre.Console.Rendering;

namespace MyLittleRangeBook
{
    /// <summary>
    ///     This will display a list o firearms and the number of rounds discharged to date.
    /// </summary>
    [RegisterCommands("firearms")]
    public class PrintFirearmsListCommand : MlrbCommandBase
    {
        internal class FirearmsTablePrinter : IConsolePrinter
        {
            IEnumerable<FirearmRoundCount> _firearms = [];

            public void Print(IAnsiConsole console) => console.Write(BuildRenderable());

            public IRenderable BuildRenderable()
            {
                Table table = new Table()
                             .Border(TableBorder.DoubleEdge)
                             .ShowRowSeparators()
                             .Expand()
                             .BorderColor(Color.White)
                             .AddColumn("Name",   col => col.Alignment(Justify.Left))
                             .AddColumn("Rounds", col => col.Alignment(Justify.Center).Width(6));

                foreach (FirearmRoundCount firearm in _firearms)
                {
                    table.AddRow(firearm.Name, firearm.RoundCount.ToString());
                }

                Panel p = new Panel(table).Expand().Border(BoxBorder.None);

                return p;
            }

            internal FirearmsTablePrinter SetFirearms(IEnumerable<FirearmRoundCount> firearms)
            {
                _firearms = firearms;

                return this;
            }
        }

        readonly FirearmsTablePrinter    _printer = new();
        readonly IFirearmRoundCountService _roundCountService;

        public PrintFirearmsListCommand(ILogger          logger,
                                        ICliDisplay      display,
                                        IFirearmRoundCountService roundCountService) : base(logger, display) =>
            _roundCountService = roundCountService;

        /// <summary>
        ///     List all the active firearms.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        [Command("list")]
        [UsedImplicitly]
        public async Task<int> PrintFirearmsToConsole(CancellationToken cancellationToken = default)
        {
            CliDisplay.PrintCommandHeader("List firearms");

            Result<IReadOnlyList<FirearmRoundCount>> result =
                await _roundCountService.GetRoundCountsAsync(cancellationToken).ConfigureAwait(false);
            if (result.IsFailed)
            {
                Logger.Error("Failed to retrieve firearm round counts: {Errors}",
                             string.Join("; ", result.Errors.Select(error => error.Message)));
                CliDisplay.PrintFailure("Failed to list firearms.");
                return ReturnCodes.FAILURE;
            }

            _printer.SetFirearms(result.Value).Print(CliDisplay.Console);
            CliDisplay.PrintSuccess("Firearms listed.");
            return ReturnCodes.SUCCESS;
        }
    }
}