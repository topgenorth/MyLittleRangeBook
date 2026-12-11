using Dynastream.Fit;
using MyLittleRangeBook.FIT;
using MyLittleRangeBook.FIT.Model;

namespace MyLittleRangeBook.Tests.FIT
{
    public class XeroShotSessionParserTests
    {
        [Fact]
        public void Decode_CreatesIndependentSessionForEachInput()
        {
            XeroShotSessionParser parser = new(Substitute.For<ILogger>());

            using MemoryStream firstInput = CreateFitFile(123);
            var firstResult = parser.Decode(firstInput);
            firstResult.IsSuccess.ShouldBeTrue();

            using MemoryStream secondInput = CreateFitFile(456);
            var secondResult = parser.Decode(secondInput);
            secondResult.IsSuccess.ShouldBeTrue();

            secondResult.Value.ShouldNotBeSameAs(firstResult.Value);
            firstResult.Value.SerialNumber.ShouldBe(123u);
            secondResult.Value.SerialNumber.ShouldBe(456u);
        }

        static MemoryStream CreateFitFile(uint serialNumber)
        {
            MemoryStream stream = new();
            Encode encoder = new(stream, ProtocolVersion.V20);
            FileIdMesg fileId = new();
            fileId.SetType((Dynastream.Fit.File)54);
            fileId.SetSerialNumber(serialNumber);
            fileId.SetTimeCreated(new Dynastream.Fit.DateTime(0));
            encoder.Write(fileId);
            encoder.Close();
            stream.Position = 0;

            return stream;
        }
    }
}
