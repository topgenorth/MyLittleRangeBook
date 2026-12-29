using Dapper;
using Fisher;
using FluentResults;
using MyLittleRangeBook.Firearms;
using Xunit;

namespace MyLittleRangeBook.Sqlite
{
    public class SqliteFirearmRoundCountServiceTests : SqliteConnectionTestBase
    {
        [Fact]
        public async Task GetRoundCountsAsync_ReturnsRoundCountsOrderedByFirearmName()
        {
            await using ScopedSqliteConnection connection = await GetSqliteConnectionAsync();
            await connection.Connection.ExecuteAsync(
                """
                INSERT INTO firearm_round_counts (firearm_name, round_count)
                VALUES ('Zulu', 30), ('Alpha', 12);
                """);

            await using DocumentStore store = DocumentStore.For(
                options => options.Connection($"Data Source={SqliteHelper.DatabaseFile}"));
            SqliteFirearmRoundCountService service = new(SqliteHelper, store, Logger);
            Result<IReadOnlyList<FirearmRoundCount>> result = await service.GetRoundCountsAsync();

            result.IsSuccess.ShouldBeTrue();
            result.Value.Select(roundCount => roundCount.Name).ShouldBe(["Alpha", "Zulu"]);
            result.Value.Select(roundCount => roundCount.RoundCount).ShouldBe([12, 30]);
        }
    }
}
