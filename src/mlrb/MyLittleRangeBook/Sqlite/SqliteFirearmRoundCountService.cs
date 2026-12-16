using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Persistence;

namespace MyLittleRangeBook.Sqlite
{
    public sealed class SqliteFirearmRoundCountService : IFirearmRoundCountService
    {
        const string SelectRoundCountsSql = """
                                            SELECT firearm_name AS Name, round_count AS RoundCount
                                            FROM firearm_round_counts
                                            ORDER BY firearm_name COLLATE NOCASE;
                                            """;

        static readonly DapperCommand SelectRoundCounts = new(SelectRoundCountsSql);
        readonly ISqliteHelper _sqliteHelper;

        public SqliteFirearmRoundCountService(ISqliteHelper sqliteHelper)
        {
            _sqliteHelper = sqliteHelper;
        }

        public async Task<Result<IReadOnlyList<FirearmRoundCount>>> GetRoundCountsAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                await using DapperCommandContext context =
                    await DapperCommandContext.NewAsync(_sqliteHelper, cancellationToken).ConfigureAwait(false);
                IEnumerable<FirearmRoundCount> roundCounts =
                    await SelectRoundCounts.QueryAsync<FirearmRoundCount>(context).ConfigureAwait(false);

                return Result.Ok<IReadOnlyList<FirearmRoundCount>>(roundCounts.ToList());
            }
            catch (Exception ex)
            {
                return Result.Fail<IReadOnlyList<FirearmRoundCount>>(ex.ToError());
            }
        }
    }
}
