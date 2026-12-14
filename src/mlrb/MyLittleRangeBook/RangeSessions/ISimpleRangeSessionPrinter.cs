using Spectre.Console;

namespace MyLittleRangeBook.RangeSessions
{
    public interface ISimpleRangeSessionPrinter
    {
        /// <summary>
        ///     Will display the single SimpleRangeSession in the console.
        /// </summary>
        /// <param name="console"></param>
        /// <param name="sre"></param>
        /// <param name="quiet"></param>
        void Print(IAnsiConsole console, SimpleRangeSession sre, bool quiet);
    }
}
