using System.Text;
using System.Text.Json.Serialization;

namespace MyLittleRangeBook.Recipes
{
    [JsonConverter(typeof(JsonStringEnumConverter<RecipeAttachmentKind>))]
    public enum RecipeAttachmentKind
    {
        Other,
        GroupImage,
        QuickLoad,
        GordonsReloadingTool,
        ShotView
    }

    /// <summary>
    ///     A file that was attached to a recipe. Its contents are stored apart from the recipe; see
    ///     <see cref="IRecipeReader.FindAttachmentFileAsync" />.
    /// </summary>
    /// <param name="Number">Starts at 1, and is not used again after the attachment is removed.</param>
    /// <param name="RevisionNumber">The revision it belongs to, or null if it belongs to the whole recipe.</param>
    /// <param name="FileName">The original file name, without its folder.</param>
    /// <param name="ContentHash">The SHA-256 hash of the file, in uppercase hexadecimal.</param>
    /// <param name="MediaAssetId">The ID of the stored file.</param>
    public sealed record RecipeAttachment(
        int                  Number,
        int?                 RevisionNumber,
        RecipeAttachmentKind Kind,
        string               FileName,
        string               MediaType,
        long                 ByteLength,
        string               ContentHash,
        Guid                 MediaAssetId,
        string?              Note,
        DateTimeOffset       AddedUtc);

    /// <summary>
    ///     An attachment with the contents of its file.
    /// </summary>
    public sealed record RecipeAttachmentFile(RecipeAttachment Attachment, byte[] Bytes);

    /// <summary>
    ///     A file to attach to a recipe.
    /// </summary>
    public sealed record NewRecipeAttachment(string FileName, RecipeAttachmentKind Kind, byte[] Bytes)
    {
        public string? Note { get; init; }

        /// <summary>
        ///     Removes the folder from the file name, and surrounding whitespace from the note.
        /// </summary>
        internal NewRecipeAttachment Normalize() => this with
        {
            // Only Windows treats a backslash as a folder separator.
            FileName = Path.GetFileName(FileName.Replace('\\', '/')),
            Note     = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim()
        };
    }

    public static class RecipeAttachmentKinds
    {
        /// <summary>
        ///     Guesses what a file is from its extension. The user can choose another kind.
        /// </summary>
        public static RecipeAttachmentKind Suggest(string fileName) =>
            Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" => RecipeAttachmentKind.GroupImage,
                ".lod" or ".dat"                                => RecipeAttachmentKind.QuickLoad,
                ".grtload"                                      => RecipeAttachmentKind.GordonsReloadingTool,
                ".csv"                                          => RecipeAttachmentKind.ShotView,
                _                                               => RecipeAttachmentKind.Other
            };

        /// <summary>
        ///     Recognizes the images that the application can show by how the file starts, whatever its name is.
        /// </summary>
        /// <returns>The media type, or null if it isn't such an image.</returns>
        internal static string? FindImageMediaType(ReadOnlySpan<byte> bytes) => bytes switch
        {
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
            [0xFF, 0xD8, 0xFF, ..]                               => "image/jpeg",
            [0x47, 0x49, 0x46, 0x38, 0x37 or 0x39, 0x61, ..]     => "image/gif",
            [0x42, 0x4D, ..]                                     => "image/bmp",
            _                                                    => null
        };

        /// <summary>
        ///     Recognizes a HEIC photo by its extension, or by how the file starts if it was renamed.
        /// </summary>
        internal static bool IsHeic(string fileName, ReadOnlySpan<byte> bytes) =>
            Path.GetExtension(fileName).ToLowerInvariant() is ".heic" or ".heif" ||
            (bytes.Length >= 12 && bytes[4..8].SequenceEqual("ftyp"u8) &&
             Encoding.ASCII.GetString(bytes[8..12]) is "heic" or "heix" or "heim" or "heis" or "hevc" or "hevx" or "mif1"
                 or "msf1");
    }
}
