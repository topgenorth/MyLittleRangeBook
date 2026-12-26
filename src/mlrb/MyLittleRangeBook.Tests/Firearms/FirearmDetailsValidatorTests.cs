using FluentResults;
using MyLittleRangeBook.Firearms;
using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Tests.Firearms
{
    public sealed class FirearmDetailsValidatorTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Validate_FailsWhenFirearmNameIsMissing(string? firearmName)
        {
            Result result = FirearmDetailsValidator.Validate(
                firearmName, new MlrbId(Guid.CreateVersion7()), FirearmType.Rifle);

            Assert.True(result.IsFailed);
            Assert.Equal("A firearm name is required.", result.Errors[0].Message);
        }
    }
}