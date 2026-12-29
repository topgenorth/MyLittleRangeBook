namespace MyLittleRangeBook.Firearms
{
    /// <summary>
    ///     Whether a firearm is in use.
    /// </summary>
    public enum FirearmStatus
    {
        /// <summary>
        ///     The firearm is still being used.
        /// </summary>
        Active = 0,

        /// <summary>
        ///     The firearm was sold, is broken, or just isn't being used.
        /// </summary>
        Inactive = 1
    }
}
