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
            Guid.Parse(firstResult.Value.Id).ToString("D")[14].ShouldBe('7');

            using MemoryStream secondInput = CreateFitFile(456);
            var secondResult = parser.Decode(secondInput);
            secondResult.IsSuccess.ShouldBeTrue();
            Guid.Parse(secondResult.Value.Id).ToString("D")[14].ShouldBe('7');

            secondResult.Value.ShouldNotBeSameAs(firstResult.Value);
            firstResult.Value.SerialNumber.ShouldBe(123u);
            secondResult.Value.SerialNumber.ShouldBe(456u);
        }

        [Fact]
        public void Decode_MapsDeviceInfoMetadataIntoShotSession()
        {
            XeroShotSessionParser parser = new(Substitute.For<ILogger>());
            using MemoryStream input = CreateDeviceInfoFitFile();

            Result<ShotSession> result = parser.Decode(input);

            result.IsSuccess.ShouldBeTrue();
            result.Value.SerialNumber.ShouldBe(789u);
            result.Value.Manufacturer.ShouldBe((ushort)1);
            result.Value.Product.ShouldBe((ushort)42);
            result.Value.SoftwareVersion.ShouldBe("1.5");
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

        [Fact]
        public async Task ExploreFitFileAsync_PreservesExistingSiblingTextFile()
        {
            ILogger logger = Substitute.For<ILogger>();
            logger.ForContext(typeof(XeroShotSessionParser)).Returns(logger);
            XeroShotSessionParser parser = new(logger);
            string fitFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.fit");
            string textFile = Path.ChangeExtension(fitFile, ".txt");
            const string existingText = "Existing user content";

            using (MemoryStream fitContents = CreateFitFile(123))
            {
                await System.IO.File.WriteAllBytesAsync(fitFile, fitContents.ToArray());
            }

            await System.IO.File.WriteAllTextAsync(textFile, existingText);

            try
            {
                Result<ShotSession> result = await parser.ExploreFitFileAsync(fitFile, CancellationToken.None);

                result.IsSuccess.ShouldBeTrue();
                (await System.IO.File.ReadAllTextAsync(textFile)).ShouldBe(existingText);
            }
            finally
            {
                System.IO.File.Delete(fitFile);
                System.IO.File.Delete(textFile);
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

        static MemoryStream CreateDeviceInfoFitFile()
        {
            MemoryStream stream = new();
            Encode encoder = new(stream, ProtocolVersion.V20);
            DeviceInfoMesg deviceInfo = new();
            deviceInfo.SetTimestamp(new Dynastream.Fit.DateTime(123));
            deviceInfo.SetSerialNumber(789);
            deviceInfo.SetManufacturer(1);
            deviceInfo.SetProduct(42);
            deviceInfo.SetSoftwareVersion(1.5f);
            encoder.Write(deviceInfo);
            encoder.Close();
            stream.Position = 0;

            return stream;
        }
    }
}
