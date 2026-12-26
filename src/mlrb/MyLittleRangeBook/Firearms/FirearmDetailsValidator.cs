using MyLittleRangeBook.Models;

namespace MyLittleRangeBook.Firearms
{
    internal static class FirearmDetailsValidator
    {
        public static Result Validate(string? firearmName, MlrbId cartridgeId, FirearmType type)
        {
            if (string.IsNullOrWhiteSpace(firearmName))
            {
                return Result.Fail("A firearm name is required.");
            }

            return ValidateDetails(cartridgeId, type);
        }

        public static Result ValidateDetails(MlrbId cartridgeId, FirearmType type)
        {
            if (cartridgeId == MlrbId.Empty)
            {
                return Result.Fail("A cartridge is required.");
            }

            if (!Enum.IsDefined(type) || type == FirearmType.Unknown)
            {
                return Result.Fail("A firearm type of Rifle, Pistol, or Shotgun is required.");
            }

            return Result.Ok();
        }
    }
}