namespace MyLittleRangeBook.RangeSessions
{
    /// <summary>
    ///     A checked image that is ready to be stored for a firearm or range session.
    /// </summary>
    sealed class NewImage
    {
        NewImage(string fileName, string mediaType, byte[] bytes)
        {
            FileName  = fileName;
            MediaType = mediaType;
            Bytes     = bytes;
        }

        /// <summary>
        ///     The original file name, without its folder.
        /// </summary>
        public string FileName { get; }

        public string MediaType { get; }
        public byte[] Bytes { get; }

        public static Result<NewImage> Create(string? originalFileName, string? mediaType, byte[]? imageBytes)
        {
            if (string.IsNullOrWhiteSpace(originalFileName))
            {
                return Result.Fail<NewImage>("An original file name is required.");
            }

            if (string.IsNullOrWhiteSpace(mediaType))
            {
                return Result.Fail<NewImage>("An image media type is required.");
            }

            if (imageBytes is not { Length: > 0 })
            {
                return Result.Fail<NewImage>("The image file is empty.");
            }

            // Only Windows treats a backslash as a folder separator.
            string fileName = Path.GetFileName(originalFileName.Replace('\\', '/'));
            return Result.Ok(new NewImage(fileName, mediaType, imageBytes));
        }
    }
}
