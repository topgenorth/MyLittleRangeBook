using System.Globalization;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.RangeSessions
{
    internal static class RangeSessionEventIdExtensions
    {
        internal static string FormatEventId(this Guid eventId)
        {
            try
            {
                return ((MlrbId)eventId).ToUlidString();
            }
            catch (ArgumentException)
            {
                return eventId.ToString("D", CultureInfo.InvariantCulture);
            }
        }
    }
}