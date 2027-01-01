using Avalonia.Platform.Storage;

namespace MyLittleRangeBook.GUI.Helper
{
    /// <summary>
    ///     Internal helper class for file input/output operations.
    ///     Provides platform-specific file type definitions for cross-platform compatibility.
    ///     Used primarily for data import/export functionality in the application.
    /// </summary>
    static class FileHelper
    {
        /// <summary>
        ///     Gets the FilePickerFileType configuration for JSON files.
        ///     Provides cross-platform file type definitions for Windows, macOS, Linux, and web platforms.
        ///     Ensures proper file association and MIME type handling across different operating systems.
        /// </summary>
        /// <seealso href="https://developer.apple.com/documentation/uniformtypeidentifiers" />
        /// <seealso href="https://developer.mozilla.org/en-US/docs/Web/HTTP/Guides/MIME_types/Common_types" />
        internal static FilePickerFileType JsonFileType { get; } = new("Json file")
        {
            // Windows file pattern for file dialogs
            Patterns = ["*.json"],
            // macOS Uniform Type Identifier for JSON files
            AppleUniformTypeIdentifiers = ["public.json"],
            // Web and Linux MIME type for JSON files
            MimeTypes = ["application/json"]
        };

        internal static FilePickerFileType CsvFileType { get; } = new("CSV file")
        {
            Patterns = ["*.csv"],
            MimeTypes = ["text/csv"]
        };

        /// <summary>
        ///     File type filter shared by the firearm and range-session image pickers.
        /// </summary>
        internal static FilePickerFileType ImageFileType { get; } = new("Images")
        {
            Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.gif", "*.webp"],
            AppleUniformTypeIdentifiers =
            [
                "public.png", "public.jpeg", "com.microsoft.bmp", "com.compuserve.gif",
                "org.webmproject.webp"
            ],
            MimeTypes = ["image/png", "image/jpeg", "image/bmp", "image/gif", "image/webp"]
        };
    }
}
