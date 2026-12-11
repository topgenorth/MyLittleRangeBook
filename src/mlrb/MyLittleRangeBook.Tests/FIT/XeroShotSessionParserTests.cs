using Dynastream.Fit;
using FluentResults;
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

        [Fact]
        public async Task Decode_HandlesConcurrentInputsIndependently()
        {
            XeroShotSessionParser parser = new(Substitute.For<ILogger>());
            using ManualResetEventSlim start = new(false);
            Task<Result<ShotSession>>[] tasks = Enumerable.Range(1, 8)
                .Select(serialNumber =>
                {
                    MemoryStream input = CreateFitFile((uint)serialNumber, 512);

                    return Task.Run(() =>
                    {
                        start.Wait();
                        using (input)
                        {
                            return parser.Decode(input);
                        }
                    });
                })
                .ToArray();

            start.Set();
            Result<ShotSession>[] results = await Task.WhenAll(tasks);

            for (int i = 0; i < results.Length; i++)
            {
                results[i].IsSuccess.ShouldBeTrue();
                results[i].Value.SerialNumber.ShouldBe((uint)(i + 1));
            }
        }

        static MemoryStream CreateFitFile(uint serialNumber, int fileIdCount = 1)
        {
            MemoryStream stream = new();
            Encode encoder = new(stream, ProtocolVersion.V20);
            for (int i = 0; i < fileIdCount; i++)
            {
                FileIdMesg fileId = new();
                fileId.SetType((Dynastream.Fit.File)54);
                fileId.SetSerialNumber(serialNumber);
                fileId.SetTimeCreated(new Dynastream.Fit.DateTime(0));
                encoder.Write(fileId);
            }

            encoder.Close();
            stream.Position = 0;

            return stream;
        }
    }
}
