namespace MyLittleRangeBook.Firearms
{
    public sealed record FirearmImage(Guid ImageId,
                                      string OriginalFileName,
                                      string MediaType,
                                      long ByteLength,
                                      string ContentHash);
}