using MyLittleRangeBook.Console;

namespace MyLittleRangeBook.RangeSessions
{
    /// <summary>
    ///     Prints a list of SimpleRangeSessions to the console.
    /// </summary>
    public interface ISimpleRangeSessionListPrinter
    {
        Task<ISimpleRangeSessionListPrinter> Start();
        Task<ISimpleRangeSessionListPrinter> AddRow(SimpleRangeSession simpleRangeSession);
        Task<ISimpleRangeSessionListPrinter> Finish();
    }

    public class SimpleRangeSessionListPrinter : ISimpleRangeSessionListPrinter
    {
        readonly ICliDisplay _cliDisplay;
        Table? _simpleRangeSessionTable;

        public SimpleRangeSessionListPrinter(ICliDisplay cliDisplay)
        {
            _cliDisplay = cliDisplay;
        }

        internal IAnsiConsole Console => _cliDisplay.Console;

        public async Task<ISimpleRangeSessionListPrinter> Start()
        {
            _simpleRangeSessionTable = new Table()
                .Border(TableBorder.DoubleEdge)
                .ShowRowSeparators()
                .Expand()
                .BorderColor(Color.White)
                .AddColumn("Id", col => col
                    .Alignment(Justify.Center)
                    .Width(26)
                )
                .AddColumn("Date", col => col.Alignment(Justify.Center))
                .AddColumn("Firearm", col => col.Alignment(Justify.Left))
                .AddColumn("Range", col => col.Alignment(Justify.Center))
                .AddColumn("Rounds", col => col.Alignment(Justify.Center))
                .AddColumn("Ammo", col => col.Alignment(Justify.Left))
                .AddColumn("Notes", col => col.Alignment(Justify.Left))
                ;


            return this;
        }

        public async Task<ISimpleRangeSessionListPrinter> AddRow(SimpleRangeSession simpleRangeSession)
        {
            if (_simpleRangeSessionTable is null)
            {
                return this;
            }

            _simpleRangeSessionTable.AddRow(
                simpleRangeSession.Id!.ToString(),
                simpleRangeSession.EventDate.ToString("yyyy-MM-dd"),
                simpleRangeSession.FirearmName,
                simpleRangeSession.RangeName,
                simpleRangeSession.RoundsFired.ToString(),
                simpleRangeSession.AmmoDescription ?? string.Empty,
                simpleRangeSession.Notes ?? string.Empty
            );

            return this;
        }

        public async Task<ISimpleRangeSessionListPrinter> Finish()
        {
            if (_simpleRangeSessionTable is null)
            {
                Console.PrintSuccess("Nothing was started.");
            }
            else
            {
                Console.Write(_simpleRangeSessionTable);
                Console.PrintSuccess("Finished with list.");
            }

            _simpleRangeSessionTable = null;

            return this;
        }
    }
}
