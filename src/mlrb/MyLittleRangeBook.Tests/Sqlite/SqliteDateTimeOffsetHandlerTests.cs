using Dapper;
using Microsoft.Data.Sqlite;
using MyLittleRangeBook.Models;
using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Sqlite
{
    public class SqliteDateTimeOffsetHandlerTests : SqliteConnectionTestBase
    {
        [Fact(Skip = "Switching to Fisher, might not be needed.")]
        public async Task Should_Query_DateTimeOffset_From_Sqlite()
        {
            // Explicitly register handlers as they are registered in Program.Main which might not run for tests

            await using ScopedSqliteConnection scopedConn = await GetSqliteConnectionAsync();

            var rangeSession = new SimpleRangeSession(DateTime.Now)
            {
                FirearmName = "Test Firearm",
                RangeName = "Test Range",
                RoundsFired = 50,
                Created = DateTimeOffset.Now,
                Modified = DateTimeOffset.Now
            };

            // Save using Dapper
            await scopedConn.Connection.ExecuteAsync(
                """
                INSERT INTO simple_range_sessions (id, event_date, firearm_name, range_name, rounds_fired, created, modified)
                VALUES (@Id, @EventDate, @FirearmName, @RangeName, @RoundsFired, @Created, @Modified)
                """, rangeSession);

            // Query back - this is where it fails in the issue description
            var events =
                (await scopedConn.Connection.QueryAsync<SimpleRangeSession>(
                    "SELECT id AS Id, event_date AS EventDate, firearm_name AS FirearmName, created AS Created FROM simple_range_sessions WHERE firearm_name = 'Test Firearm'")).ToList();

            Assert.Single(events);
            Assert.Equal(rangeSession.FirearmName, events[0].FirearmName);
            Assert.Equal(rangeSession.Created.ToString("O"), events[0].Created.ToString("O"));
        }
    }
}
