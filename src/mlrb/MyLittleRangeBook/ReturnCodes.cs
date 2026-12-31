namespace MyLittleRangeBook
{
    /// <summary>
    ///     This class holds all of the return codes for this application.
    /// </summary>
    public static class ReturnCodes
    {
        /// <summary>
        ///     Command was successful.
        /// </summary>
        public const int SUCCESS = 0;

        /// <summary>
        ///     The command failed for any reason.
        /// </summary>
        public const int FAILURE = 1;

        /// <summary>
        ///     The command was running, but was canceled by the user.
        /// </summary>
        public const int COMMAND_CANCELLED = 2;

        public const int FIREARM_ADD_FAILURE = 701;

        /// <summary>
        ///     Could not activate or deactivate a firearm.
        /// </summary>
        public const int FIREARM_STATUS_CHANGE_FAILURE = 702;

        /// <summary>
        ///     Could not read, create, or change a recipe.
        /// </summary>
        public const int RECIPE_FAILURE = 801;

        #region SQLite specific return codes
        /// <summary>
        ///     Could not find the SQLITE database file.
        /// </summary>
        public const int SQL_SQLITE_DATABASE_FILE_NOT_FOUND = 301;
        #endregion

        #region Range session return codes.
        /// <summary>
        ///     Could not create the range session for some reason. This is a general catch-all error code for any failure that
        ///     occurs during the creation of a range session, such as validation errors, database errors, etc.
        /// </summary>
        public const int SIMPLE_RANGE_SESSION_FAILED_TO_CREATE = 401;

        public const int RANGE_SESSION_CSV_FILE_NOT_FOUND = 402;
        #endregion

        #region General SQL return codes.
        /// <summary>
        ///     There was a problem writing data to the database
        /// </summary>
        public const int SQL_FAILED_TO_WRITE_TO_DATABASE = 101;

        /// <summary>
        ///     THere was a problem running an SQL script against the database.
        /// </summary>
        public const int SQL_FAILED_TO_RUN_SCRIPT = 102;

        /// <summary>
        ///     There was a problem applying database migrations.
        /// </summary>
        public const int SQL_FAILED_TO_APPLY_MIGRATIONS = 103;

        /// <summary>
        ///     Could not find the SQL script file.
        /// </summary>
        public const int SQL_SCRIPT_FILE_NOT_FOUND = 104;
        #endregion

        #region FIT File return codes
        /// <summary>
        ///     Could not find the FIT file.
        /// </summary>
        public const int FIT_FILE_NOT_FOUND = 201;

        /// <summary>
        ///     There was an issue reading the FIT file.
        /// </summary>
        public const int FIT_FILE_READ_FAILURE = 202;

        /// <summary>
        ///     There was an issue parsing the FIT file.
        /// </summary>
        public const int FIT_FILE_PARSE_FAILURE = 203;
        #endregion;

        #region ShotView File return codes
        /// <summary>
        ///     Could not find the ShotView CSV file.
        /// </summary>
        public const int SHOTVIEW_FILE_NOT_FOUND = 501;

        /// <summary>
        ///     There was an issue reading the ShotView CSV file.
        /// </summary>
        public const int SHOTVIEW_FILE_READ_FAILURE = 502;
        #endregion

        public const int RANGE_SESSION_CSV_FILE_READ_FAILURE = 601;

        public const int RANGE_SESSION_GOOGLE_SHEETS_SYNC_FAILURE = 602;
        public const int RANGE_SESSION_GOOGLE_SHEETS_SYNC_INCOMPLETE = 603;
        public const int GOOGLE_SHEETS_NOT_CONFIGURED = 604;
    }
}