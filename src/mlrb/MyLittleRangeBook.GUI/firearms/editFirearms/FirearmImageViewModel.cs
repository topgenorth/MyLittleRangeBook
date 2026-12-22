using Avalonia.Media.Imaging;

namespace MyLittleRangeBook.GUI
{
    public sealed class FirearmImageViewModel(Guid imageId, string originalFileName, Bitmap thumbnail)
    {
        public Guid ImageId { get; } = imageId;
        public string OriginalFileName { get; } = originalFileName;
        public Bitmap Thumbnail { get; } = thumbnail;
    }
}