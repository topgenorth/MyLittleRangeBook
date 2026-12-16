using Fisher;

namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     The SQL that maintains <c>firearm_round_counts</c>. Firearm names are matched ignoring case and surrounding
    ///     whitespace, the same rule as <see cref="Firearm.NormalizeName" />; the row keeps the spelling it was first
    ///     created with.
    /// </summary>
    /// <remarks>
    ///     DBUp script 00005 gives <c>firearm_name</c> a <c>NOCASE</c> collation and merges spellings. The SQL here
    ///     also says <c>COLLATE NOCASE</c> so it behaves the same on a database that hasn't been migrated yet; there, if
    ///     several spellings of one firearm exist, only the oldest row is adjusted, so rounds are never counted twice.
    ///     <c>NOCASE</c> folds ASCII letters only.
    /// </remarks>
    static class FirearmRoundCountSql
    {
        const string InsertIfMissingSql = """
                                          INSERT INTO firearm_round_counts (firearm_name, round_count)
                                          SELECT ?, 0
                                          WHERE NOT EXISTS (SELECT 1 FROM firearm_round_counts
                                                            WHERE firearm_name = ? COLLATE NOCASE);
                                          """;

        const string AdjustSql = """
                                 UPDATE firearm_round_counts
                                 SET round_count = round_count + ?
                                 WHERE rowid = (SELECT rowid FROM firearm_round_counts
                                                WHERE firearm_name = ? COLLATE NOCASE
                                                ORDER BY rowid
                                                LIMIT 1);
                                 """;

        const string DeleteSql = """
                                 DELETE FROM firearm_round_counts
                                 WHERE firearm_name = ? COLLATE NOCASE;
                                 """;

        /// <summary>
        ///     Add rounds to a firearm, creating its row if there isn't one.
        /// </summary>
        public static void Add(IDocumentSession session, string? firearmName, int rounds)
        {
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                return;
            }

            string name = firearmName.Trim();
            session.QueueSqlCommand(InsertIfMissingSql, name, name);
            session.QueueSqlCommand(AdjustSql, rounds, name);
        }

        /// <summary>
        ///     Adjust the rounds of a firearm that already has a row; does nothing if it doesn't.
        /// </summary>
        public static void Adjust(IDocumentSession session, string? firearmName, int delta)
        {
            if (string.IsNullOrWhiteSpace(firearmName) || delta == 0)
            {
                return;
            }

            session.QueueSqlCommand(AdjustSql, delta, firearmName.Trim());
        }

        /// <summary>
        ///     Remove every row for a firearm, whatever its spelling.
        /// </summary>
        public static void Delete(IDocumentSession session, string? firearmName)
        {
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                return;
            }

            session.QueueSqlCommand(DeleteSql, firearmName.Trim());
        }

        /// <summary>
        ///     Whether two firearm names refer to the same firearm.
        /// </summary>
        public static bool SameFirearm(string? left, string? right) =>
            string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
