using Avalonia.Media.Imaging;

namespace MyLittleRangeBook.GUI
{
    public sealed class SimpleRangeSessionImageViewModel(Guid imageId,
                                                         string originalFileName,
                                                         Bitmap thumbnail,
                                                         string? mediaType = null,
                                                         byte[]? imageBytes = null)
    {
        public Guid ImageId { get; private set; } = imageId;
        public string OriginalFileName { get; } = originalFileName;
        public Bitmap Thumbnail { get; } = thumbnail;
        public string? MediaType { get; } = mediaType;
        public byte[]? ImageBytes { get; private set; } = imageBytes;

        public void MarkStored(Guid imageId)
        {
            ImageId    = imageId;
            ImageBytes = null;
        }
    }
}