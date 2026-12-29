using MyLittleRangeBook.RangeSessions;

namespace MyLittleRangeBook.Tests.RangeSessions
{
    public sealed class NewImageTests
    {
        [Theory]
        [InlineData("target.jpg")]
        [InlineData("photos/target.jpg")]
        [InlineData(@"C:\photos\target.jpg")]
        public void Create_KeepsOnlyTheFileName(string originalFileName)
        {
            NewImage image = NewImage.Create(originalFileName, "image/jpeg", [1, 2]).Value;

            image.FileName.ShouldBe("target.jpg");
            image.MediaType.ShouldBe("image/jpeg");
            image.Bytes.ShouldBe([1, 2]);
        }

        [Theory]
        [InlineData(null, "image/jpeg", new byte[] { 1 }, "An original file name is required.")]
        [InlineData(" ", "image/jpeg", new byte[] { 1 }, "An original file name is required.")]
        [InlineData("target.jpg", null, new byte[] { 1 }, "An image media type is required.")]
        [InlineData("target.jpg", " ", new byte[] { 1 }, "An image media type is required.")]
        [InlineData("target.jpg", "image/jpeg", null, "The image file is empty.")]
        [InlineData("target.jpg", "image/jpeg", new byte[0], "The image file is empty.")]
        public void Create_RejectsAnIncompleteImage(string? originalFileName,
                                                    string? mediaType,
                                                    byte[]? imageBytes,
                                                    string expectedError)
        {
            var result = NewImage.Create(originalFileName, mediaType, imageBytes);

            result.IsFailed.ShouldBeTrue();
            result.Errors.ShouldHaveSingleItem().Message.ShouldBe(expectedError);
        }
    }
}
