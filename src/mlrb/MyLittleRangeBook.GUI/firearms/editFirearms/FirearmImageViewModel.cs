using Avalonia.Media.Imaging;

namespace MyLittleRangeBook.GUI
{
    public sealed class FirearmImageViewModel(Guid imageId,
                                              string originalFileName,
                                              string mediaType,
                                              long byteLength,
                                              Bitmap thumbnail)
    {
        public Guid ImageId { get; } = imageId;
        public string OriginalFileName { get; } = originalFileName;
        public string MediaType { get; } = mediaType;
        public long ByteLength { get; } = byteLength;
        public string FormattedSize { get; } = FormatSize(byteLength);
        public Bitmap Thumbnail { get; } = thumbnail;

        static string FormatSize(long byteLength)
        {
            string[] units = ["B", "KB", "MB", "GB"];
            double size = byteLength;
            int unitIndex = 0;
            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return unitIndex == 0 ? $"{byteLength} {units[unitIndex]}" : $"{size:0.#} {units[unitIndex]}";
        }
    }
}