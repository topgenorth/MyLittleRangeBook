using System.Text.Json.Serialization;

namespace MyLittleRangeBook.Firearms
{
    [JsonConverter(typeof(JsonStringEnumConverter<FirearmType>))]
    public enum FirearmType
    {
        Unknown = 0,
        Rifle = 1,
        Pistol = 2,
        Shotgun = 3
    }
}